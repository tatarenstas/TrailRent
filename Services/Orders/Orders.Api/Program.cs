using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrailRent.EventBus;
using TrailRent.Orders.Api.Controllers;
using TrailRent.Orders.Api.Data;
using TrailRent.Orders.Api.HealthChecks;
using TrailRent.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

var ordersDb = builder.Configuration.GetConnectionString("OrdersDb")
    ?? throw new InvalidOperationException("ConnectionStrings:OrdersDb is not configured.");
builder.Services.AddSingleton(new SqlConnectionFactory(ordersDb));
builder.Services.AddSingleton<OrderRepository>();
builder.Services.AddSingleton<OrdersDbInitializer>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<OrdersDbInitializer>());
builder.Services.AddHealthChecks().AddCheck<SqlServerHealthCheck>("orders-db", HealthStatus.Unhealthy, [Extensions.ReadyTag]);

// "http://catalog-api" is a logical name: services:catalog-api:http:0 locally, the Service DNS name in Kubernetes.
builder.Services.AddHttpClient<CatalogClient>(c => c.BaseAddress = new Uri("http://catalog-api"));

// Keeps the denormalised ProductName in orders in sync with the catalog.
if (builder.AddEventBus("messaging"))
    builder.Services.AddHostedService<ProductUpdatedConsumer>();

builder.Services.AddControllers();

var app = builder.Build();
app.MapControllers();
app.MapDefaultEndpoints();
app.Run();

internal sealed class ProductUpdatedConsumer(RabbitMqConnection connection, OrderRepository orders, ILogger<ProductUpdatedConsumer> logger)
    : RabbitMqConsumer<ProductUpdatedIntegrationEvent>(connection, logger, "orders.product-updated", ProductUpdatedIntegrationEvent.RoutingKey)
{
    protected override async Task HandleAsync(ProductUpdatedIntegrationEvent @event, CancellationToken ct)
    {
        var updated = await orders.RenameProductAsync(@event.ProductId, @event.Name, ct);
        logger.LogInformation("Product {ProductId} renamed to {Name}: {Count} orders updated", @event.ProductId, @event.Name, updated);
    }
}
