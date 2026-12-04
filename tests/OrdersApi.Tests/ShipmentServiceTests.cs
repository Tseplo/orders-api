using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Fulfillment;
using OrdersApi.Services;

namespace OrdersApi.Tests;

public sealed class ShipmentServiceTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Fact]
    public async Task ShipmentEndpoints_CreateTrackAndAdvanceOrderTogether()
    {
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var order = await CreateOrderAsync(scope.ServiceProvider);
        var path = $"/api/orders/{order.Id}/shipment";

        using var created = await client.PostAsJsonAsync(path, new CreateShipmentRequest("Parcel Carrier"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var shipment = await created.Content.ReadFromJsonAsync<ShipmentResponse>();
        Assert.NotNull(shipment);
        Assert.StartsWith("TRK-", shipment.TrackingNumber);
        Assert.Equal(ShipmentStatus.Pending, shipment.Status);

        using var skipped = await client.PatchAsJsonAsync($"{path}/status",
            new UpdateShipmentStatusRequest(ShipmentStatus.Delivered));
        Assert.Equal(HttpStatusCode.BadRequest, skipped.StatusCode);

        using var shipped = await client.PatchAsJsonAsync($"{path}/status",
            new UpdateShipmentStatusRequest(ShipmentStatus.InTransit));
        Assert.Equal(HttpStatusCode.OK, shipped.StatusCode);
        var shippedOrder = await client.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.Id}");
        Assert.Equal(OrderStatus.Shipped, shippedOrder?.Status);

        using var delivered = await client.PatchAsJsonAsync($"{path}/status",
            new UpdateShipmentStatusRequest(ShipmentStatus.Delivered));
        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        var tracked = await client.GetFromJsonAsync<ShipmentResponse>($"/api/shipments/track/{shipment.TrackingNumber.ToLowerInvariant()}");
        Assert.NotNull(tracked);
        Assert.Equal(ShipmentStatus.Delivered, tracked.Status);
        Assert.NotNull(tracked.ShippedAtUtc);
        Assert.NotNull(tracked.DeliveredAtUtc);
        var deliveredOrder = await client.GetFromJsonAsync<OrderResponse>($"/api/orders/{order.Id}");
        Assert.Equal(OrderStatus.Delivered, deliveredOrder?.Status);
    }

    [Fact]
    public async Task ShipmentService_RejectsDuplicateAndRecordsOrderCancellation()
    {
        using var scope = factory.Services.CreateScope();
        var order = await CreateOrderAsync(scope.ServiceProvider);
        var service = scope.ServiceProvider.GetRequiredService<IShipmentService>();
        var ct = CancellationToken.None;
        var (shipment, _) = await service.CreateAsync(order.Id, new CreateShipmentRequest("Carrier", "custom-01"), ct);
        var (duplicate, error) = await service.CreateAsync(order.Id, new CreateShipmentRequest("Carrier"), ct);
        Assert.NotNull(shipment);
        Assert.Null(duplicate);
        Assert.Contains("already has a shipment", error);

        var orderService = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var (cancelled, _) = await orderService.CancelAsync(order.Id, ct);
        Assert.True(cancelled);
        var tracked = await service.TrackAsync("CUSTOM-01", ct);
        Assert.Equal(ShipmentStatus.Cancelled, tracked?.Status);
        var (advance, advanceError) = await service.UpdateStatusAsync(order.Id, ShipmentStatus.InTransit, ct);
        Assert.Null(advance);
        Assert.Contains("cancelled", advanceError);
    }

    private static async Task<OrderResponse> CreateOrderAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<OrdersDbContext>();
        var customer = await db.Customers.FirstAsync();
        var product = await db.Products.FirstAsync();
        var orders = services.GetRequiredService<IOrderService>();
        var (order, _) = await orders.CreateAsync(new CreateOrderRequest(customer.Id, "USD",
            [new CreateOrderItemRequest(product.Id, 1)]), CancellationToken.None);
        return Assert.IsType<OrderResponse>(order);
    }
}
