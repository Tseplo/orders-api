using OrdersApi.Domain;

namespace OrdersApi.Webhooks;

public interface IOrderWebhookNotifier
{
    Task NotifyAsync(string eventType, Order order, CancellationToken ct);
    Task<int> RetryFailedDeliveriesAsync(Guid subscriptionId, CancellationToken ct);
}
