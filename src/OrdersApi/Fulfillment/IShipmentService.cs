using OrdersApi.Contracts;
using OrdersApi.Domain;

namespace OrdersApi.Fulfillment;

public interface IShipmentService
{
    Task<(ShipmentResponse? Shipment, string? Error)> CreateAsync(
        Guid orderId, CreateShipmentRequest request, CancellationToken ct);
    Task<ShipmentResponse?> GetByOrderAsync(Guid orderId, CancellationToken ct);
    Task<ShipmentResponse?> TrackAsync(string trackingNumber, CancellationToken ct);
    Task<(ShipmentResponse? Shipment, string? Error)> UpdateStatusAsync(
        Guid orderId, ShipmentStatus status, CancellationToken ct);
}
