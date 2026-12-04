using OrdersApi.Reporting;

namespace OrdersApi.Endpoints;

public static class ReportingEndpoints
{
    public static RouteGroupBuilder MapReportingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports");

        group.MapGet("/order-summary", async (
            DateTimeOffset? fromUtc, DateTimeOffset? toUtc, IOrderSummaryService service, CancellationToken ct) =>
        {
            if (fromUtc >= toUtc)
            {
                return Results.BadRequest(new { error = "The start of the report must precede the end." });
            }

            return Results.Ok(await service.GetSummaryAsync(fromUtc, toUtc, ct));
        });

        group.MapGet("/recent-orders", async (int limit, IOrderSummaryService service, CancellationToken ct) =>
            Results.Ok(await service.GetRecentOrderSnapshotsAsync(limit <= 0 ? 25 : limit, ct)));

        return group;
    }
}
