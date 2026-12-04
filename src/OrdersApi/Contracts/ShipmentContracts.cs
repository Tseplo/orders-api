using OrdersApi.Domain;

namespace OrdersApi.Contracts;

public sealed record CreateShipmentRequest(string Carrier, string? TrackingNumber = null);

public sealed record UpdateShipmentStatusRequest(ShipmentStatus Status);

public sealed record ShipmentResponse(
    Guid Id,
    Guid OrderId,
    string Carrier,
    string TrackingNumber,
    ShipmentStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ShippedAtUtc,
    DateTimeOffset? DeliveredAtUtc);
