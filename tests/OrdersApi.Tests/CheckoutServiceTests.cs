using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdersApi.Checkout;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Services;

namespace OrdersApi.Tests;

public sealed class CheckoutServiceTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Fact]
    public async Task CheckoutEndpoint_QuotesThenPersistsOrderInvoiceAndInventory()
    {
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var ct = CancellationToken.None;
        var customer = await db.Customers.FirstAsync(ct);
        var product = await db.Products.AsNoTracking().FirstAsync(p => p.Sku == "KB-MECH-01", ct);
        var request = new CheckoutRequest(customer.Id, "usd",
            [new CreateOrderItemRequest(product.Id, 2)], " welcome10 ");

        var invoiceCount = await db.Invoices.CountAsync(ct);
        using var quoteResponse = await client.PostAsJsonAsync("/api/checkout/quote", request, ct);
        var quote = await quoteResponse.Content.ReadFromJsonAsync<CheckoutQuote>(ct);
        Assert.Equal(HttpStatusCode.OK, quoteResponse.StatusCode);
        Assert.NotNull(quote);
        Assert.Equal(product.UnitPrice * 2, quote.Subtotal);
        Assert.Equal(quote.Subtotal * 0.1m, quote.DiscountAmount);
        Assert.Equal(product.StockQuantity, await StockAsync(db, product.Id));
        Assert.Equal(invoiceCount, await db.Invoices.CountAsync(ct));

        using var response = await client.PostAsJsonAsync("/api/checkout", request, ct);
        var checkout = await response.Content.ReadFromJsonAsync<CheckoutResponse>(ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(checkout);
        Assert.Equal(OrderStatus.Confirmed, checkout.Order.Status);
        Assert.Equal(quote.TotalAmount, checkout.Order.TotalAmount);
        Assert.Equal($"/api/orders/{checkout.Order.Id}", response.Headers.Location?.OriginalString);
        var invoice = await db.Invoices.SingleAsync(i => i.Id == checkout.InvoiceId, ct);
        Assert.Equal(checkout.Order.Id, invoice.OrderId);
        Assert.Equal("WELCOME10", invoice.CouponCode);
        Assert.Equal(quote.TotalAmount, invoice.TotalAmount);
        Assert.Equal(product.StockQuantity - 2, await StockAsync(db, product.Id));

        var orders = await client.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/orders", ct);
        Assert.NotNull(orders);
        Assert.Contains(orders.Items, order => order.Id == checkout.Order.Id);
    }

    [Fact]
    public async Task Checkout_RejectsCombinedQuantitiesAndInvalidCouponWithoutChangingInventory()
    {
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var ct = CancellationToken.None;
        var customer = await db.Customers.FirstAsync(ct);
        var product = await db.Products.AsNoTracking().FirstAsync(p => p.Sku == "KB-MECH-01", ct);
        var orderCount = await db.Orders.CountAsync(ct);
        var service = scope.ServiceProvider.GetRequiredService<ICheckoutService>();

        var (overStock, stockError) = await service.CheckoutAsync(new CheckoutRequest(customer.Id, "USD",
            [new CreateOrderItemRequest(product.Id, product.StockQuantity), new CreateOrderItemRequest(product.Id, 1)]), ct);
        var (invalidCoupon, couponError) = await service.CheckoutAsync(new CheckoutRequest(customer.Id, "USD",
            [new CreateOrderItemRequest(product.Id, 1)], "unknown"), ct);
        await db.SaveChangesAsync(ct);

        Assert.Null(overStock);
        Assert.Contains("Insufficient stock", stockError);
        Assert.Null(invalidCoupon);
        Assert.Contains("invalid", couponError);
        Assert.Equal(orderCount, await db.Orders.CountAsync(ct));
        Assert.Equal(product.StockQuantity, await StockAsync(db, product.Id));
    }

    [Fact]
    public void TaxCalculator_RoundsAfterApplyingRate()
    {
        Assert.Equal(0.01m, new TaxCalculator(0.1m).Calculate(0.05m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TaxCalculator(1.01m));
    }

    [Fact]
    public async Task Seeder_AddsFeatureTablesToExistingDatabaseAndPreservesOrders()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var ct = CancellationToken.None;
        await connection.OpenAsync(ct);
        await using var db = new OrdersDbContext(new DbContextOptionsBuilder<OrdersDbContext>()
            .UseSqlite(connection).Options);
        await DbSeeder.SeedAsync(db, ct);
        var customer = await db.Customers.FirstAsync(ct);
        var product = await db.Products.FirstAsync(ct);
        var (order, _) = await new OrderService(db).CreateAsync(
            new CreateOrderRequest(customer.Id, "USD", [new CreateOrderItemRequest(product.Id, 1)]), ct);
        Assert.NotNull(order);

        await db.Database.ExecuteSqlRawAsync("""
            DROP TABLE WebhookDeliveryLogs;
            DROP TABLE WebhookSubscriptions;
            DROP TABLE Shipments;
            DROP TABLE Invoices;
            DROP TABLE DiscountCoupons;
            """, ct);

        await DbSeeder.SeedAsync(db, ct);
        await DbSeeder.SeedAsync(db, ct);
        Assert.True(await db.Orders.AnyAsync(o => o.Id == order.Id, ct));
        Assert.Equal(2, await db.DiscountCoupons.CountAsync(ct));
        Assert.Empty(await db.Invoices.ToListAsync(ct));
        Assert.Empty(await db.Shipments.ToListAsync(ct));
        Assert.Empty(await db.WebhookSubscriptions.ToListAsync(ct));
        Assert.Empty(await db.WebhookDeliveryLogs.ToListAsync(ct));
    }

    [Fact]
    public async Task CompetingCheckouts_OnlyCommitOneInvoiceWhenStockChanges()
    {
        using var client = factory.CreateClient();
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();
        var db = first.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var staleDb = second.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var ct = CancellationToken.None;
        var customer = await db.Customers.FirstAsync(ct);
        var product = new Product { Name = "Limited inventory", Sku = "LIMITED", UnitPrice = 10, StockQuantity = 1 };
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        await staleDb.Products.SingleAsync(p => p.Id == product.Id, ct);
        var firstService = first.ServiceProvider.GetRequiredService<ICheckoutService>();
        var staleService = second.ServiceProvider.GetRequiredService<ICheckoutService>();
        var request = new CheckoutRequest(customer.Id, "USD",
            [new CreateOrderItemRequest(product.Id, product.StockQuantity)]);
        var invoiceCount = await db.Invoices.CountAsync(ct);

        var (checkout, _) = await firstService.CheckoutAsync(request, ct);
        var (competingCheckout, error) = await staleService.CheckoutAsync(request, ct);

        Assert.NotNull(checkout);
        Assert.Null(competingCheckout);
        Assert.Contains("Inventory changed", error);
        Assert.Equal(invoiceCount + 1, await db.Invoices.CountAsync(ct));
        Assert.Equal(0, await StockAsync(db, product.Id));
    }

    private static Task<int> StockAsync(OrdersDbContext db, Guid id) =>
        db.Products.Where(p => p.Id == id).Select(p => p.StockQuantity).SingleAsync();
}
