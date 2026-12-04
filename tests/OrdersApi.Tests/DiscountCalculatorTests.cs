using Microsoft.Extensions.DependencyInjection;
using OrdersApi.Checkout;
using OrdersApi.Data;
using OrdersApi.Domain;

namespace OrdersApi.Tests;

public sealed class DiscountCalculatorTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Theory]
    [InlineData(" welcome10 ", 10, "USD", 1)]
    [InlineData("WELCOME10", 123.45, "EUR", 12.35)]
    [InlineData("save5", 25, "USD", 5)]
    public async Task CalculateAsync_AppliesSeededCoupon(string code, decimal subtotal, string currency, decimal expected)
    {
        using var scope = factory.Services.CreateScope();
        var calculator = scope.ServiceProvider.GetRequiredService<IDiscountCalculator>();
        var (coupon, error) = await calculator.CalculateAsync(code, subtotal, currency, CancellationToken.None);

        Assert.Null(error);
        Assert.NotNull(coupon);
        Assert.Equal(expected, coupon.DiscountAmount);
    }

    [Theory]
    [InlineData("SAVE5", 24.99, "USD", "minimum")]
    [InlineData("SAVE5", 100, "EUR", "currency")]
    [InlineData("MISSING", 100, "USD", "invalid")]
    public async Task CalculateAsync_RejectsIneligibleCoupon(string code, decimal subtotal, string currency, string reason)
    {
        using var scope = factory.Services.CreateScope();
        var calculator = scope.ServiceProvider.GetRequiredService<IDiscountCalculator>();
        var (coupon, error) = await calculator.CalculateAsync(code, subtotal, currency, CancellationToken.None);

        Assert.Null(coupon);
        Assert.Contains(reason, error);
    }

    [Fact]
    public async Task CalculateAsync_CapsDiscountAndTreatsExpiryAsExclusive()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        db.DiscountCoupons.AddRange(
            new DiscountCoupon { Code = "LARGE", FixedAmount = 100, Currency = "USD", StartsAtUtc = now },
            new DiscountCoupon { Code = "EXPIRED", Percentage = 10, ExpiresAtUtc = now });
        await db.SaveChangesAsync();
        var calculator = new DiscountCalculator(db, new FixedClock(now));

        var (capped, capError) = await calculator.CalculateAsync("LARGE", 10, "USD", CancellationToken.None);
        var (expired, expiryError) = await calculator.CalculateAsync("EXPIRED", 10, "USD", CancellationToken.None);

        Assert.Null(capError);
        Assert.Equal(10, capped?.DiscountAmount);
        Assert.Null(expired);
        Assert.Contains("inactive", expiryError);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
