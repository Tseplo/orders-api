using OrdersApi.Contracts;

namespace OrdersApi.Checkout;

public interface IDiscountCalculator
{
    Task<(CouponResponse? Coupon, string? Error)> CalculateAsync(
        string? code, decimal subtotal, string currency, CancellationToken ct);
}
