using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Driver;
using TrailRent.EventBus;
using TrailRent.Reviews.WebApi.Infrastructure;
using TrailRent.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

var reviewsDb = builder.Configuration.GetConnectionString("ReviewsDb")
    ?? throw new InvalidOperationException("ConnectionStrings:ReviewsDb is not configured.");
builder.Services.AddSingleton(new ReviewsMongoContext(reviewsDb));
builder.Services.AddHealthChecks().AddCheck<MongoHealthCheck>("reviews-mongo", HealthStatus.Unhealthy, [Extensions.ReadyTag]);

if (builder.AddEventBus("messaging"))
    builder.Services.AddHostedService<ProductUpdatedConsumer>();

builder.Services.AddControllers();

var app = builder.Build();
app.MapControllers();
app.MapDefaultEndpoints();
app.Run();

/// <summary>Updates the denormalised product name in reviews when the catalog renames a product.</summary>
internal sealed class ProductUpdatedConsumer(RabbitMqConnection connection, ReviewsMongoContext mongo, ILogger<ProductUpdatedConsumer> logger)
    : RabbitMqConsumer<ProductUpdatedIntegrationEvent>(connection, logger, "reviews.product-updated", ProductUpdatedIntegrationEvent.RoutingKey)
{
    protected override async Task HandleAsync(ProductUpdatedIntegrationEvent @event, CancellationToken ct)
    {
        var result = await mongo.Reviews.UpdateManyAsync(r => r.ProductId == @event.ProductId,
            Builders<Review>.Update.Set(r => r.ProductName, @event.Name), cancellationToken: ct);
        logger.LogInformation("Product {ProductId} renamed: {Count} reviews updated", @event.ProductId, result.ModifiedCount);
    }
}
