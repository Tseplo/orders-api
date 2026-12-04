namespace OrdersApi.Domain;

public sealed class DiscountCoupon
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Code { get; set; }

    // A coupon has either a percentage (0–100) or a fixed amount in its currency.
    public decimal? Percentage { get; set; }
    public decimal? FixedAmount { get; set; }
    public string? Currency { get; set; }
    public decimal MinimumSubtotal { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? StartsAtUtc { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
}
