using OrdersApi.Checkout;
using OrdersApi.Contracts;

namespace OrdersApi.Endpoints;

public static class CheckoutEndpoints
{
    public static RouteGroupBuilder MapCheckoutEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/checkout");

        group.MapPost("/quote", async (CheckoutRequest request, ICheckoutService service, CancellationToken ct) =>
        {
            var (quote, error) = await service.QuoteAsync(request, ct);
            return quote is null ? Results.BadRequest(new { error }) : Results.Ok(quote);
        });

        group.MapPost("/", async (CheckoutRequest request, ICheckoutService service, CancellationToken ct) =>
        {
            var (checkout, error) = await service.CheckoutAsync(request, ct);
            return checkout is null
                ? Results.BadRequest(new { error })
                : Results.Created($"/api/orders/{checkout.Order.Id}", checkout);
        });

        return group;
    }
}
