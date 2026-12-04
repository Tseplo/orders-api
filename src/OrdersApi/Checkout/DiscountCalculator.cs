using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;

namespace OrdersApi.Checkout;

public sealed class DiscountCalculator(OrdersDbContext db, TimeProvider clock) : IDiscountCalculator
{
    public async Task<(CouponResponse? Coupon, string? Error)> CalculateAsync(
        string? code, decimal subtotal, string currency, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return (null, null);
        }

        var normalizedCode = code.Trim().ToUpperInvariant();
        if (normalizedCode.Length > 64)
        {
            return (null, "Coupon code must be at most 64 characters.");
        }

        var coupon = await db.DiscountCoupons.AsNoTracking().SingleOrDefaultAsync(c => c.Code == normalizedCode, ct);
        var now = clock.GetUtcNow();
        if (coupon is null || !coupon.IsActive || coupon.StartsAtUtc > now || coupon.ExpiresAtUtc <= now)
        {
            return (null, "The coupon is invalid or inactive.");
        }

        if (coupon.Currency is not null && !string.Equals(coupon.Currency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return (null, "The coupon is unavailable in this currency.");
        }

        if (subtotal < coupon.MinimumSubtotal)
        {
            return (null, "The order subtotal is below the coupon minimum.");
        }

        var amount = (coupon.Percentage, coupon.FixedAmount) switch
        {
            (> 0 and <= 100, null) => subtotal * coupon.Percentage.Value / 100,
            (null, > 0) when coupon.Currency is not null => coupon.FixedAmount.Value,
            _ => 0
        };

        if (amount <= 0)
        {
            return (null, "The coupon does not apply to this subtotal.");
        }

        return (new CouponResponse(coupon.Code, TaxCalculator.Round(Math.Min(subtotal, amount))), null);
    }
}
