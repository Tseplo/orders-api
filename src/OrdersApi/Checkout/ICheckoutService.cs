using OrdersApi.Contracts;

namespace OrdersApi.Checkout;

public interface ICheckoutService
{
    Task<(CheckoutQuote? Quote, string? Error)> QuoteAsync(CheckoutRequest request, CancellationToken ct);
    Task<(CheckoutResponse? Checkout, string? Error)> CheckoutAsync(CheckoutRequest request, CancellationToken ct);
}
