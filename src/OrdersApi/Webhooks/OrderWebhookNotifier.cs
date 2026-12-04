using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;

namespace OrdersApi.Webhooks;

public sealed class OrderWebhookNotifier(
    OrdersDbContext db,
    IHttpClientFactory clients,
    TimeProvider clock,
    ILogger<OrderWebhookNotifier> logger) : IOrderWebhookNotifier
{
    public const string HttpClientName = "OrderWebhooks";
    public const string OrderCreated = "order.created";
    public const string OrderCancelled = "order.cancelled";
    public const string OrderShipped = "order.shipped";
    public const string OrderDelivered = "order.delivered";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool IsSupportedEvent(string eventType) =>
        eventType is OrderCreated or OrderCancelled or OrderShipped or OrderDelivered;

    public async Task NotifyAsync(string eventType, Order order, CancellationToken ct)
    {
        var subscriptions = await db.WebhookSubscriptions.AsNoTracking()
            .Where(s => s.EventType == null || s.EventType == eventType)
            .ToListAsync(ct);
        if (subscriptions.Count == 0)
        {
            return;
        }

        var webhookEvent = new OrderWebhookEvent(Guid.NewGuid(), eventType, clock.GetUtcNow(),
            order.Id, order.OrderNumber, order.Status, order.TotalAmount, order.Currency);
        var payload = JsonSerializer.SerializeToUtf8Bytes(webhookEvent, JsonOptions);
        using var client = clients.CreateClient(HttpClientName);
        var deliveries = new List<WebhookDeliveryLog>();

        foreach (var subscription in subscriptions)
        {
            var delivery = new WebhookDeliveryLog
            {
                SubscriptionId = subscription.Id,
                OrderId = order.Id,
                EventId = webhookEvent.EventId,
                EventType = eventType,
                AttemptedAtUtc = clock.GetUtcNow()
            };

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Url)
                {
                    Content = new ByteArrayContent(payload)
                };
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                request.Headers.Add(WebhookSignatureHelper.HeaderName, WebhookSignatureHelper.Sign(payload, subscription.Secret));
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                delivery.StatusCode = (int)response.StatusCode;
                delivery.Succeeded = response.IsSuccessStatusCode;
                delivery.Error = delivery.Succeeded ? null : "The receiver returned an unsuccessful status.";
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                delivery.Error = "The delivery timed out.";
            }
            catch (HttpRequestException)
            {
                delivery.Error = "The receiver could not be reached.";
            }

            deliveries.Add(delivery);
        }

        db.WebhookDeliveryLogs.AddRange(deliveries);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception)
        {
            logger.LogWarning(exception, "Could not log webhook event {EventId}.", webhookEvent.EventId);
            foreach (var delivery in deliveries)
            {
                db.Entry(delivery).State = EntityState.Detached;
            }
        }
    }

    public async Task<int> RetryFailedDeliveriesAsync(Guid subscriptionId, CancellationToken ct)
    {
        var subscription = await db.WebhookSubscriptions.AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == subscriptionId, ct);
        if (subscription is null)
        {
            return 0;
        }

        var failedDeliveries = await db.WebhookDeliveryLogs
            .Where(d => d.SubscriptionId == subscriptionId && !d.Succeeded)
            .Take(50)
            .ToListAsync(ct);

        using var client = clients.CreateClient(HttpClientName);
        var retried = 0;
        foreach (var failed in failedDeliveries)
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(
                new { failed.EventId, failed.EventType, failed.OrderId, AttemptedAtUtc = clock.GetUtcNow() },
                JsonOptions);

            using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Url)
            {
                Content = new ByteArrayContent(payload)
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.Add(WebhookSignatureHelper.HeaderName, WebhookSignatureHelper.Sign(payload, subscription.Secret));

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            failed.StatusCode = (int)response.StatusCode;
            failed.Succeeded = response.IsSuccessStatusCode;
            failed.Error = failed.Succeeded ? null : "The receiver returned an unsuccessful status.";
            failed.AttemptedAtUtc = clock.GetUtcNow();
            if (failed.Succeeded)
            {
                retried++;
            }
        }

        await db.SaveChangesAsync(ct);
        return retried;
    }

    internal static SocketsHttpHandler CreateHttpHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = ConnectToPublicAddressAsync
    };

    internal static bool IsValidUrl(string? url) =>
        url is { Length: <= 2048 } &&
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        (IPAddress.TryParse(uri.IdnHost.Trim('[', ']'), out var address)
            ? IsPublicAddress(address)
            : uri.HostNameType == UriHostNameType.Dns);

    private static async ValueTask<Stream> ConnectToPublicAddressAsync(
        SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
        foreach (var address in addresses.Where(IsPublicAddress))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException)
            {
                socket.Dispose();
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw new HttpRequestException("No public webhook address could be reached.");
    }

    private static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return (bytes[0] & 0xE0) == 0x20 &&
                !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] < 2) &&
                !(bytes[0] == 0x20 && bytes[1] == 0x02) &&
                !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8) &&
                !(bytes[0] == 0x3F && bytes[1] == 0xFF && (bytes[2] & 0xF0) == 0);
        }

        return bytes[0] is not (0 or 10 or 127 or >= 224) &&
            !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
            !(bytes[0] == 169 && bytes[1] == 254) &&
            !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
            !(bytes[0] == 192 && (bytes[1] == 168 || (bytes[1] == 0 && bytes[2] is 0 or 2) || (bytes[1] == 88 && bytes[2] == 99))) &&
            !(bytes[0] == 198 && (bytes[1] is 18 or 19 || (bytes[1] == 51 && bytes[2] == 100))) &&
            !(bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113);
    }
}
