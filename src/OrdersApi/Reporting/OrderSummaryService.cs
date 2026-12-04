using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using static OrdersApi.Reporting.RevenueMetricsCalculator;

namespace OrdersApi.Reporting;

public sealed class OrderSummaryService(OrdersDbContext db) : IOrderSummaryService
{
    public async Task<OrderSummaryResponse> GetSummaryAsync(
        DateTimeOffset? fromUtc, DateTimeOffset? toUtc, CancellationToken ct)
    {
        fromUtc = fromUtc?.ToUniversalTime();
        toUtc = toUtc?.ToUniversalTime();
        if (fromUtc >= toUtc)
        {
            throw new ArgumentException("The start of the report must precede the end.");
        }

        var orders = from order in db.Orders.AsNoTracking()
                     join invoice in db.Invoices on order.Id equals invoice.OrderId into invoices
                     from invoice in invoices.DefaultIfEmpty()
                     select new OrderMetrics(order.CreatedAtUtc, order.Status, order.Currency, order.TotalAmount,
                         invoice == null ? 0 : invoice.TaxAmount,
                         invoice == null ? 0 : invoice.DiscountAmount);

        // SQLite cannot compare DateTimeOffset values through EF. Stream the projection and compare UTC instants.
        var included = new List<OrderMetrics>();
        var statusCounts = Enum.GetValues<OrderStatus>().ToDictionary(status => status, _ => 0);
        await foreach (var order in orders.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (order.CreatedAtUtc < fromUtc || order.CreatedAtUtc >= toUtc)
            {
                continue;
            }

            statusCounts[order.Status] = statusCounts.GetValueOrDefault(order.Status) + 1;
            included.Add(order);
        }

        return new OrderSummaryResponse(fromUtc, toUtc, included.Count, statusCounts, Calculate(included));
    }

    public async Task<IReadOnlyList<OrderSnapshotResponse>> GetRecentOrderSnapshotsAsync(int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 200);
        var orders = await db.Orders
            .AsNoTracking()
            .OrderByDescending(o => o.OrderNumber)
            .Take(limit)
            .ToListAsync(ct);

        var snapshots = new List<OrderSnapshotResponse>(orders.Count);
        foreach (var order in orders)
        {
            var customer = await db.Customers.FindAsync([order.CustomerId], ct);
            var itemCount = await db.OrderItems.CountAsync(i => i.OrderId == order.Id, ct);
            snapshots.Add(new OrderSnapshotResponse(
                order.Id,
                order.OrderNumber,
                customer?.FullName ?? "Unknown",
                order.Status,
                order.TotalAmount,
                order.Currency,
                itemCount,
                order.CreatedAtUtc));
        }

        return snapshots;
    }
}
