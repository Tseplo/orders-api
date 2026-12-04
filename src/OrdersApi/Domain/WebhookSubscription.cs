namespace OrdersApi.Domain;

public sealed class WebhookSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Url { get; set; }
    public required string Secret { get; set; }
    public string? EventType { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
