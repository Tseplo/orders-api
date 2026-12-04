using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Services;

namespace OrdersApi.Tests;

public sealed class OrderServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private OrdersDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<OrdersDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new OrdersDbContext(options);
        await DbSeeder.SeedAsync(_db);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_CreatesOrderAndDecrementsStock()
    {
        var customer = await _db.Customers.FirstAsync();
        var product = await _db.Products.FirstAsync();
        var initialStock = product.StockQuantity;

        var service = new OrderService(_db);
        var (order, error) = await service.CreateAsync(
            new CreateOrderRequest(customer.Id, "USD", [new CreateOrderItemRequest(product.Id, 2)]),
            CancellationToken.None);

        Assert.Null(error);
        Assert.NotNull(order);
        Assert.Equal(product.UnitPrice * 2, order.TotalAmount);
        Assert.Equal(OrderStatus.Pending, order.Status);

        var updatedProduct = await _db.Products.FirstAsync(p => p.Id == product.Id);
        Assert.Equal(initialStock - 2, updatedProduct.StockQuantity);
    }

    [Fact]
    public async Task CreateAsync_InsufficientStock_ReturnsError()
    {
        var customer = await _db.Customers.FirstAsync();
        var product = await _db.Products.FirstAsync();

        var service = new OrderService(_db);
        var (order, error) = await service.CreateAsync(
            new CreateOrderRequest(customer.Id, "USD", [new CreateOrderItemRequest(product.Id, product.StockQuantity + 10)]),
            CancellationToken.None);

        Assert.Null(order);
        Assert.NotNull(error);
        Assert.Contains("Insufficient stock", error);
    }

    [Fact]
    public async Task CancelAsync_PendingOrder_RestoresStockAndMarksCancelled()
    {
        var customer = await _db.Customers.FirstAsync();
        var product = await _db.Products.FirstAsync();
        var initialStock = product.StockQuantity;

        var service = new OrderService(_db);
        var (created, _) = await service.CreateAsync(
            new CreateOrderRequest(customer.Id, "USD", [new CreateOrderItemRequest(product.Id, 3)]),
            CancellationToken.None);

        var (success, error) = await service.CancelAsync(created!.Id, CancellationToken.None);

        Assert.True(success);
        Assert.Null(error);

        var reloaded = await service.GetByIdAsync(created.Id, CancellationToken.None);
        Assert.Equal(OrderStatus.Cancelled, reloaded!.Status);

        var updatedProduct = await _db.Products.FirstAsync(p => p.Id == product.Id);
        Assert.Equal(initialStock, updatedProduct.StockQuantity);
    }
}
