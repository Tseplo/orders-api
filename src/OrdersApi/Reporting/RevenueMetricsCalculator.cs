using OrdersApi.Contracts;
using OrdersApi.Domain;

namespace OrdersApi.Reporting;

internal static class RevenueMetricsCalculator
{
    internal sealed record OrderMetrics(
        DateTimeOffset CreatedAtUtc, OrderStatus Status, string Currency,
        decimal TotalAmount, decimal TaxAmount, decimal DiscountAmount);

    public static IReadOnlyList<CurrencyRevenue> Calculate(IEnumerable<OrderMetrics> orders) =>
        orders.Where(order => order.Status is OrderStatus.Confirmed or OrderStatus.Shipped or OrderStatus.Delivered)
            .GroupBy(order => order.Currency, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var gross = group.Sum(order => order.TotalAmount);
                var tax = group.Sum(order => order.TaxAmount);
                return new CurrencyRevenue(group.Key.ToUpperInvariant(), group.Count(), gross,
                    tax, group.Sum(order => order.DiscountAmount), gross - tax);
            })
            .ToList();
}
