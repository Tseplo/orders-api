using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Webhooks;

namespace OrdersApi.Fulfillment;

public sealed class ShipmentService(
    OrdersDbContext db, TimeProvider clock, IOrderWebhookNotifier webhooks) : IShipmentService
{
    public async Task<(ShipmentResponse? Shipment, string? Error)> CreateAsync(
        Guid orderId, CreateShipmentRequest request, CancellationToken ct)
    {
        var carrier = request.Carrier?.Trim();
        if (string.IsNullOrEmpty(carrier) || carrier.Length > 100)
        {
            return (null, "Carrier must contain between 1 and 100 characters.");
        }

        var trackingNumber = string.IsNullOrWhiteSpace(request.TrackingNumber)
            ? TrackingNumberGenerator.Generate()
            : request.TrackingNumber.Trim().ToUpperInvariant();
        if (trackingNumber.Length > 64 || trackingNumber.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
        {
            return (null, "Tracking number must contain at most 64 letters, digits, hyphens, or underscores.");
        }

        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null)
        {
            return (null, "Order not found.");
        }

        if (order.Status is not (OrderStatus.Confirmed or OrderStatus.Pending))
        {
            return (null, "Only pending or confirmed orders can be prepared for shipment.");
        }

        var alreadyExists = await db.Shipments.AnyAsync(s => s.OrderId == orderId || s.TrackingNumber == trackingNumber, ct);
        if (alreadyExists)
        {
            return (null, "The order already has a shipment or the tracking number is in use.");
        }

        var now = clock.GetUtcNow();
        var shipment = new Shipment
        {
            OrderId = orderId,
            Carrier = carrier,
            TrackingNumber = trackingNumber,
            Status = ShipmentStatus.Pending,
            CreatedAtUtc = now
        };

        // Update the order with the shipment so a concurrent cancellation is detected.
        order.UpdatedAtUtc = now;
        db.Entry(order).Property(o => o.UpdatedAtUtc).IsModified = true;
        db.Shipments.Add(shipment);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return (null, "The order changed. Please retry.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            db.ChangeTracker.Clear();
            return (null, "The order already has a shipment or the tracking number is in use.");
        }

        return (Map(shipment), null);
    }

    public async Task<ShipmentResponse?> GetByOrderAsync(Guid orderId, CancellationToken ct)
    {
        var shipment = await db.Shipments.AsNoTracking().SingleOrDefaultAsync(s => s.OrderId == orderId, ct);
        return shipment is null ? null : Map(shipment);
    }

    public async Task<ShipmentResponse?> TrackAsync(string trackingNumber, CancellationToken ct)
    {
        var normalizedNumber = trackingNumber.Trim().ToUpperInvariant();
        var shipment = await db.Shipments.AsNoTracking()
            .SingleOrDefaultAsync(s => s.TrackingNumber == normalizedNumber, ct);
        return shipment is null ? null : Map(shipment);
    }

    public async Task<(ShipmentResponse? Shipment, string? Error)> UpdateStatusAsync(
        Guid orderId, ShipmentStatus status, CancellationToken ct)
    {
        var shipment = await db.Shipments.Include(s => s.Order).SingleOrDefaultAsync(s => s.OrderId == orderId, ct);
        if (shipment is null)
        {
            return (null, "Shipment not found.");
        }

        if (shipment.Order.Status == OrderStatus.Cancelled)
        {
            return (null, "A cancelled order cannot be shipped.");
        }

        if (shipment.Status == status)
        {
            return (Map(shipment), null);
        }

        var now = clock.GetUtcNow();
        string eventType;
        switch (shipment.Status, status)
        {
            case (ShipmentStatus.Pending, ShipmentStatus.InTransit):
                shipment.Order.Status = OrderStatus.Shipped;
                shipment.ShippedAtUtc = now;
                eventType = OrderWebhookNotifier.OrderShipped;
                break;
            case (ShipmentStatus.InTransit, ShipmentStatus.Delivered):
                shipment.Order.Status = OrderStatus.Delivered;
                shipment.DeliveredAtUtc = now;
                eventType = OrderWebhookNotifier.OrderDelivered;
                break;
            default:
                return (null, "The requested shipment status transition is invalid.");
        }

        shipment.Status = status;
        shipment.Order.UpdatedAtUtc = now;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return (null, "The shipment or order changed. Please retry.");
        }

        await webhooks.NotifyAsync(eventType, shipment.Order, ct);
        return (Map(shipment), null);
    }

    private static ShipmentResponse Map(Shipment shipment) => new(
        shipment.Id, shipment.OrderId, shipment.Carrier, shipment.TrackingNumber, shipment.Status,
        shipment.CreatedAtUtc, shipment.ShippedAtUtc, shipment.DeliveredAtUtc);
}
