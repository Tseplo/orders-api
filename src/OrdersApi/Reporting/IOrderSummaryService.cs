using OrdersApi.Contracts;

namespace OrdersApi.Reporting;

public interface IOrderSummaryService
{
    Task<OrderSummaryResponse> GetSummaryAsync(DateTimeOffset? fromUtc, DateTimeOffset? toUtc, CancellationToken ct);
    Task<IReadOnlyList<OrderSnapshotResponse>> GetRecentOrderSnapshotsAsync(int limit, CancellationToken ct);
}
