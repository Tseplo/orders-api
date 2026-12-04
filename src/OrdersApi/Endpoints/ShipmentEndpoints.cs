using OrdersApi.Contracts;
using OrdersApi.Fulfillment;

namespace OrdersApi.Endpoints;

public static class ShipmentEndpoints
{
    public static RouteGroupBuilder MapShipmentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/shipments/track/{trackingNumber}", async (
            string trackingNumber, IShipmentService service, CancellationToken ct) =>
        {
            var shipment = await service.TrackAsync(trackingNumber, ct);
            return shipment is null ? Results.NotFound() : Results.Ok(shipment);
        });

        var group = app.MapGroup("/api/orders/{orderId:guid}/shipment");

        group.MapPost("/", async (Guid orderId, CreateShipmentRequest request, IShipmentService service, CancellationToken ct) =>
        {
            var (shipment, error) = await service.CreateAsync(orderId, request, ct);
            return shipment is null
                ? ShipmentError(error)
                : Results.Created($"/api/orders/{orderId}/shipment", shipment);
        });

        group.MapGet("/", async (Guid orderId, IShipmentService service, CancellationToken ct) =>
        {
            var shipment = await service.GetByOrderAsync(orderId, ct);
            return shipment is null ? Results.NotFound() : Results.Ok(shipment);
        });

        group.MapPatch("/status", async (
            Guid orderId, UpdateShipmentStatusRequest request, IShipmentService service, CancellationToken ct) =>
        {
            var (shipment, error) = await service.UpdateStatusAsync(orderId, request.Status, ct);
            return shipment is null ? ShipmentError(error) : Results.Ok(shipment);
        });

        return group;
    }

    private static IResult ShipmentError(string? error) => error is "Order not found." or "Shipment not found."
        ? Results.NotFound(new { error })
        : Results.BadRequest(new { error });
}
