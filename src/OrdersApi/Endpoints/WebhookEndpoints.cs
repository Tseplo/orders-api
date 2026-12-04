using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Webhooks;

namespace OrdersApi.Endpoints;

public static class WebhookEndpoints
{
    public static RouteGroupBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/webhooks");

        group.MapPost("/", async (CreateWebhookSubscriptionRequest request, OrdersDbContext db, CancellationToken ct) =>
        {
            var url = request.Url?.Trim();
            if (url is null || !OrderWebhookNotifier.IsValidUrl(url))
            {
                return Results.BadRequest(new { error = "A public HTTPS webhook URL is required." });
            }

            var eventType = request.EventType?.Trim().ToLowerInvariant();
            if (eventType is not null && !OrderWebhookNotifier.IsSupportedEvent(eventType))
            {
                return Results.BadRequest(new { error = "Unsupported order event type." });
            }

            var subscription = new WebhookSubscription
            {
                Url = url,
                EventType = eventType,
                Secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))
            };
            db.WebhookSubscriptions.Add(subscription);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/webhooks/{subscription.Id}",
                new CreateWebhookSubscriptionResponse(Map(subscription), subscription.Secret));
        });

        group.MapGet("/", async (OrdersDbContext db, CancellationToken ct) =>
        {
            var subscriptions = await db.WebhookSubscriptions.AsNoTracking()
                .Select(s => new WebhookSubscriptionResponse(s.Id, s.Url, s.EventType, s.CreatedAtUtc))
                .ToListAsync(ct);
            return Results.Ok(subscriptions.OrderByDescending(s => s.CreatedAtUtc));
        });

        group.MapGet("/{id:guid}", async (Guid id, OrdersDbContext db, CancellationToken ct) =>
        {
            var subscription = await db.WebhookSubscriptions.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
            return subscription is null ? Results.NotFound() : Results.Ok(Map(subscription));
        });

        group.MapDelete("/{id:guid}", async (Guid id, OrdersDbContext db, CancellationToken ct) =>
        {
            var deleted = await db.WebhookSubscriptions.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        group.MapGet("/{id:guid}/deliveries", async (Guid id, OrdersDbContext db, CancellationToken ct) =>
        {
            if (!await db.WebhookSubscriptions.AnyAsync(s => s.Id == id, ct))
            {
                return Results.NotFound();
            }

            var deliveries = await db.WebhookDeliveryLogs.AsNoTracking()
                .Where(d => d.SubscriptionId == id)
                .OrderByDescending(d => d.AttemptedAtUtc)
                .Take(100)
                .Select(d => new WebhookDeliveryResponse(
                    d.Id, d.EventId, d.OrderId, d.EventType, d.AttemptedAtUtc, d.StatusCode, d.Succeeded, d.Error))
                .ToListAsync(ct);
            return Results.Ok(deliveries);
        });

        group.MapPost("/{id:guid}/retry", async (Guid id, IOrderWebhookNotifier notifier, CancellationToken ct) =>
        {
            var retried = await notifier.RetryFailedDeliveriesAsync(id, ct);
            return Results.Ok(new { retried });
        });

        return group;
    }

    private static WebhookSubscriptionResponse Map(WebhookSubscription subscription) =>
        new(subscription.Id, subscription.Url, subscription.EventType, subscription.CreatedAtUtc);
}
