using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrailRent.Catalog.Api.Data;
using TrailRent.EventBus;
using TrailRent.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// ConnectionStrings__CatalogDb: Aspire reference locally, Kubernetes Secret "catalog-secrets" in the cluster.
var catalogDb = builder.Configuration.GetConnectionString("CatalogDb")
    ?? throw new InvalidOperationException("ConnectionStrings:CatalogDb is not configured (Aspire reference or Kubernetes Secret).");
builder.Services.AddDbContext<CatalogDbContext>(o => o.UseSqlServer(catalogDb, sql => sql.EnableRetryOnFailure(3)));
builder.Services.AddSingleton<CatalogDbInitializer>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<CatalogDbInitializer>());

var health = builder.Services.AddHealthChecks()
    .AddDbContextCheck<CatalogDbContext>("catalog-db", HealthStatus.Unhealthy, [Extensions.ReadyTag])
    .AddCheck<CatalogDbInitializedCheck>("catalog-db-schema", HealthStatus.Unhealthy, [Extensions.ReadyTag]);

// Redis (ConnectionStrings__cache) is optional: without it the service uses an in-process cache.
var redis = builder.Configuration.GetConnectionString("cache");
if (!string.IsNullOrWhiteSpace(redis))
{
    builder.Services.AddStackExchangeRedisCache(o => { o.Configuration = redis; o.InstanceName = "trailrent:"; });
    // Degraded, not Unhealthy: the catalog still answers from SQL Server when Redis is down.
    health.AddCheck<RedisCacheHealthCheck>("redis-cache", HealthStatus.Degraded, [Extensions.ReadyTag]);
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

builder.AddEventBus("messaging");
builder.Services.AddControllers();

var app = builder.Build();
app.MapControllers();
app.MapDefaultEndpoints();
app.Run();

internal sealed class RedisCacheHealthCheck(IDistributedCache cache) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            await cache.GetStringAsync("health", ct);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "Redis unavailable", ex);
        }
    }
}
