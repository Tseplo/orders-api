using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Webhooks;

namespace OrdersApi.Tests;

public sealed class WebhookSignatureHelperTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Fact]
    public void Signature_MatchesKnownHmacAndRejectsTampering()
    {
        var payload = "The quick brown fox jumps over the lazy dog"u8;
        var signature = WebhookSignatureHelper.Sign(payload, "key");

        Assert.Equal("sha256=f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8", signature);
        Assert.True(WebhookSignatureHelper.Verify(payload, "key", signature));
        Assert.False(WebhookSignatureHelper.Verify("modified"u8, "key", signature));
        Assert.False(WebhookSignatureHelper.Verify(payload, "other key", signature));
        Assert.False(WebhookSignatureHelper.Verify(payload, "key", "sha256=" + new string('z', 64)));
        Assert.False(WebhookSignatureHelper.Verify(payload, "key", null));
    }

    [Theory]
    [InlineData("http://example.com/webhook")]
    [InlineData("https://127.1/webhook")]
    [InlineData("https://[::ffff:127.0.0.1]/webhook")]
    [InlineData("https://169.254.169.254/webhook")]
    public async Task WebhookEndpoint_RejectsUnsafeUrls(string url)
    {
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/webhooks", new CreateWebhookSubscriptionRequest(url));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WebhookDelivery_SignsExactBodyAndLogsReceiverFailure()
    {
        var handler = new CaptureHandler();
        using var configuredFactory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient(OrderWebhookNotifier.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler)));
        using var client = configuredFactory.CreateClient();
        using var scope = configuredFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();

        using var registered = await client.PostAsJsonAsync("/api/webhooks",
            new CreateWebhookSubscriptionRequest("https://example.com/orders", OrderWebhookNotifier.OrderCreated));
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<CreateWebhookSubscriptionResponse>();
        Assert.NotNull(registration);
        using var getSubscription = await client.GetAsync(registered.Headers.Location);
        Assert.DoesNotContain(registration.Secret, await getSubscription.Content.ReadAsStringAsync());

        try
        {
            var customer = await db.Customers.FirstAsync();
            var product = await db.Products.FirstAsync();
            using var created = await client.PostAsJsonAsync("/api/orders",
                new CreateOrderRequest(customer.Id, "USD", [new CreateOrderItemRequest(product.Id, 1)]));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var order = await created.Content.ReadFromJsonAsync<OrderResponse>();
            Assert.NotNull(order);

            var outbound = Assert.Single(handler.Deliveries);
            Assert.True(WebhookSignatureHelper.Verify(outbound.Payload, registration.Secret, outbound.Signature));
            var webhook = JsonSerializer.Deserialize<OrderWebhookEvent>(outbound.Payload,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.Equal(order.Id, webhook?.OrderId);

            var deliveries = await client.GetFromJsonAsync<List<WebhookDeliveryResponse>>(
                $"/api/webhooks/{registration.Subscription.Id}/deliveries");
            Assert.NotNull(deliveries);
            var delivery = Assert.Single(deliveries);
            Assert.Equal(webhook?.EventId, delivery.EventId);
            Assert.Equal(503, delivery.StatusCode);
            Assert.False(delivery.Succeeded);

            using var cancelled = await client.PostAsync($"/api/orders/{order.Id}/cancel", null);
            Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
            Assert.Single(handler.Deliveries);
        }
        finally
        {
            using var deleted = await client.DeleteAsync($"/api/webhooks/{registration.Subscription.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public List<(byte[] Payload, string Signature)> Deliveries { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Deliveries.Add((await request.Content!.ReadAsByteArrayAsync(ct),
                request.Headers.GetValues(WebhookSignatureHelper.HeaderName).Single()));
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }
}
