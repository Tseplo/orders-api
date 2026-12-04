using Microsoft.EntityFrameworkCore;
using OrdersApi.Checkout;
using OrdersApi.Data;
using OrdersApi.Endpoints;
using OrdersApi.Fulfillment;
using OrdersApi.Reporting;
using OrdersApi.Services;
using OrdersApi.Webhooks;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("OrdersDb") ?? "Data Source=orders.db";
builder.Services.AddDbContext<OrdersDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddHttpClient(OrderWebhookNotifier.HttpClientName, client =>
        client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(OrderWebhookNotifier.CreateHttpHandler);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new TaxCalculator(builder.Configuration.GetValue("Checkout:TaxRate", 0m)));
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<IOrderService>(services => services.GetRequiredService<OrderService>());
builder.Services.AddScoped<ICheckoutService, CheckoutService>();
builder.Services.AddScoped<IDiscountCalculator, DiscountCalculator>();
builder.Services.AddScoped<IOrderWebhookNotifier, OrderWebhookNotifier>();
builder.Services.AddScoped<IShipmentService, ShipmentService>();
builder.Services.AddScoped<IOrderSummaryService, OrderSummaryService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
    await DbSeeder.SeedAsync(db);
}

app.MapHealthEndpoints();
app.MapProductEndpoints();
app.MapOrderEndpoints();
app.MapCheckoutEndpoints();
app.MapWebhookEndpoints();
app.MapShipmentEndpoints();
app.MapReportingEndpoints();

app.Run();

public partial class Program;
