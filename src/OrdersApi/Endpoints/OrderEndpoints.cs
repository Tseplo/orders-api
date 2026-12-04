using OrdersApi.Contracts;
using OrdersApi.Services;

namespace OrdersApi.Endpoints;

public static class OrderEndpoints
{
    public static RouteGroupBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders");

        group.MapGet("/", async (IOrderService orderService, int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        {
            var orders = await orderService.GetOrdersAsync(page, pageSize, ct);
            return Results.Ok(orders);
        });

        group.MapGet("/{id:guid}", async (Guid id, IOrderService orderService, CancellationToken ct) =>
        {
            var order = await orderService.GetByIdAsync(id, ct);
            return order is null ? Results.NotFound() : Results.Ok(order);
        });

        group.MapPost("/", async (CreateOrderRequest request, IOrderService orderService, CancellationToken ct) =>
        {
            var (order, error) = await orderService.CreateAsync(request, ct);
            if (error is not null || order is null)
            {
                return Results.BadRequest(new { error });
            }

            return Results.Created($"/api/orders/{order.Id}", order);
        });

        group.MapPost("/{id:guid}/cancel", async (Guid id, IOrderService orderService, CancellationToken ct) =>
        {
            var (success, error) = await orderService.CancelAsync(id, ct);
            if (!success)
            {
                return error == "Order not found."
                    ? Results.NotFound(new { error })
                    : Results.BadRequest(new { error });
            }

            return Results.NoContent();
        });

        return group;
    }
}
