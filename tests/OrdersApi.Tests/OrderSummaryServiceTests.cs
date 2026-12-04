using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Reporting;

namespace OrdersApi.Tests;

public sealed class OrderSummaryServiceTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Fact]
    public async Task Summary_CountsStatusesAndGroupsRevenueByCurrencyWithinHalfOpenRange()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IOrderSummaryService>();
        var customer = await db.Customers.FirstAsync();
        var start = DateTimeOffset.Parse("2026-06-01T00:00:00Z");
        var end = start.AddDays(1);
        var checkoutOrder = AddOrder(db, customer.Id, start.ToOffset(TimeSpan.FromHours(4)), OrderStatus.Confirmed, 99);
        AddOrder(db, customer.Id, start, OrderStatus.Delivered, 75, "EUR");
        AddOrder(db, customer.Id, start, OrderStatus.Pending, 100);
        AddOrder(db, customer.Id, start, OrderStatus.Cancelled, 200);
        AddOrder(db, customer.Id, start.AddTicks(-1), OrderStatus.Confirmed, 300);
        AddOrder(db, customer.Id, end, OrderStatus.Shipped, 400);
        db.Invoices.Add(new Invoice
        {
            OrderId = checkoutOrder.Id, InvoiceNumber = "INV-REPORT", Currency = "USD",
            Subtotal = 100, DiscountAmount = 10, TaxAmount = 9, TotalAmount = 99
        });
        await db.SaveChangesAsync();

        var summary = await service.GetSummaryAsync(start, end, CancellationToken.None);

        Assert.Equal(4, summary.TotalOrders);
        Assert.Equal(1, summary.OrdersByStatus[OrderStatus.Confirmed]);
        Assert.Equal(1, summary.OrdersByStatus[OrderStatus.Cancelled]);
        Assert.Equal(0, summary.OrdersByStatus[OrderStatus.Shipped]);
        Assert.Collection(summary.RevenueByCurrency,
            eur => Assert.Equal(new CurrencyRevenue("EUR", 1, 75, 0, 0, 75), eur),
            usd => Assert.Equal(new CurrencyRevenue("USD", 1, 99, 9, 10, 90), usd));
    }

    [Fact]
    public async Task SummaryEndpoint_ValidatesDateRangeAndReturnsJson()
    {
        using var client = factory.CreateClient();
        var summary = await client.GetFromJsonAsync<OrderSummaryResponse>("/api/reports/order-summary");
        Assert.NotNull(summary);
        using var response = await client.GetAsync("/api/reports/order-summary?fromUtc=2026-07-01&toUtc=2026-06-01");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static Order AddOrder(OrdersDbContext db, Guid customerId, DateTimeOffset created, OrderStatus status,
        decimal total, string currency = "USD")
    {
        var order = new Order
        {
            OrderNumber = Guid.NewGuid().ToString("N"), CustomerId = customerId,
            CreatedAtUtc = created, Status = status, TotalAmount = total, Currency = currency
        };
        db.Orders.Add(order);
        return order;
    }
}
