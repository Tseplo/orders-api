using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrdersApi.Contracts;
using OrdersApi.Data;

namespace OrdersApi.Tests;

public sealed class OrderEndpointsTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Fact]
    public async Task HealthEndpoint_ReturnsOk()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ProductsEndpoint_ReturnsSeededProducts()
    {
        using var client = factory.CreateClient();
        var products = await client.GetFromJsonAsync<List<ProductResponse>>("/api/products");

        Assert.NotNull(products);
        Assert.True(products.Count >= 4);
    }

    [Fact]
    public async Task CreateAndGetOrder_RoundTripsSuccessfully()
    {
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();

        var customer = await db.Customers.FirstAsync();
        var product = await db.Products.FirstAsync();

        var createResponse = await client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(
            customer.Id,
            "USD",
            [new CreateOrderItemRequest(product.Id, 1)]));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.NotNull(created);

        var fetched = await client.GetFromJsonAsync<OrderResponse>($"/api/orders/{created.Id}");
        Assert.NotNull(fetched);
        Assert.Equal(created.OrderNumber, fetched.OrderNumber);
        Assert.Single(fetched.Items);
    }
}
