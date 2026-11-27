using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace TrailRent.Reviews.WebApi.Infrastructure;

public sealed class Review
{
    [BsonId, BsonRepresentation(BsonType.String)]
    public Guid Id { get; set; } = Guid.NewGuid();
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string Author { get; set; } = "";
    public int Rating { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>MongoDB "reviews" collection in the database from ConnectionStrings__ReviewsDb.</summary>
public sealed class ReviewsMongoContext
{
    public ReviewsMongoContext(string connectionString)
    {
        var url = new MongoUrl(connectionString);
        var settings = MongoClientSettings.FromUrl(url);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        Database = new MongoClient(settings).GetDatabase(url.DatabaseName ?? "ReviewsDb");
        Reviews = Database.GetCollection<Review>("reviews");
    }

    public IMongoDatabase Database { get; }
    public IMongoCollection<Review> Reviews { get; }
}

public sealed class MongoHealthCheck(ReviewsMongoContext mongo) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            await mongo.Database.RunCommandAsync((Command<BsonDocument>)"{ ping: 1 }", cancellationToken: ct);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("MongoDB unavailable", ex);
        }
    }
}
