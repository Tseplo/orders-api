namespace OrdersApi.Checkout;

public sealed class TaxCalculator(decimal rate)
{
    private readonly decimal _rate = rate is >= 0 and <= 1
        ? rate
        : throw new ArgumentOutOfRangeException(nameof(rate), "Tax rate must be between zero and one.");

    public decimal Calculate(decimal taxableAmount) => Round(taxableAmount * _rate);

    internal static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
