using OrdersApi.Domain;

namespace OrdersApi.Contracts;

public sealed record CreateWebhookSubscriptionRequest(string Url, string? EventType = null);

public sealed record WebhookSubscriptionResponse(
    Guid Id, string Url, string? EventType, DateTimeOffset CreatedAtUtc);

public sealed record CreateWebhookSubscriptionResponse(WebhookSubscriptionResponse Subscription, string Secret);

public sealed record OrderWebhookEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAtUtc,
    Guid OrderId,
    string OrderNumber,
    OrderStatus Status,
    decimal TotalAmount,
    string Currency);

public sealed record WebhookDeliveryResponse(
    Guid Id,
    Guid EventId,
    Guid OrderId,
    string EventType,
    DateTimeOffset AttemptedAtUtc,
    int? StatusCode,
    bool Succeeded,
    string? Error);
