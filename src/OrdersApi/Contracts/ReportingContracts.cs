using OrdersApi.Domain;

namespace OrdersApi.Contracts;

public sealed record CurrencyRevenue(
    string Currency,
    int RevenueOrderCount,
    decimal GrossRevenue,
    decimal TaxAmount,
    decimal DiscountAmount,
    decimal NetRevenue);

public sealed record OrderSummaryResponse(
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    int TotalOrders,
    IReadOnlyDictionary<OrderStatus, int> OrdersByStatus,
    IReadOnlyList<CurrencyRevenue> RevenueByCurrency);

public sealed record OrderSnapshotResponse(
    Guid OrderId,
    string OrderNumber,
    string CustomerName,
    OrderStatus Status,
    decimal TotalAmount,
    string Currency,
    int ItemCount,
    DateTimeOffset CreatedAtUtc);
