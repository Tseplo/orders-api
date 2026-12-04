namespace OrdersApi.Endpoints;

public static class HealthEndpoints
{
    public static RouteGroupBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/health");

        group.MapGet("/", () => Results.Ok(new
        {
            status = "healthy",
            timestampUtc = DateTimeOffset.UtcNow
        }));

        return group;
    }
}
