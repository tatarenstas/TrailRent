using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace TrailRent.Catalog.Api.Data;

/// <summary>
/// Creates the database and seeds products in the background, retrying every 5 s.
/// In Kubernetes SQL Server may start after the pod: the pod stays alive (liveness OK)
/// but NotReady until this finishes, so the Service sends it no traffic.
/// </summary>
public sealed class CatalogDbInitializer(IServiceProvider services, ILogger<CatalogDbInitializer> logger) : BackgroundService
{
    public bool Completed { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                await db.Database.EnsureCreatedAsync(stoppingToken);
                if (!await db.Products.AnyAsync(stoppingToken))
                {
                    db.Products.AddRange(
                        new Product { Name = "Tent Hubba 2", Category = "Tents", DailyPrice = 12.50m, Stock = 8 },
                        new Product { Name = "Backpack Osprey 65L", Category = "Backpacks", DailyPrice = 6.00m, Stock = 15 },
                        new Product { Name = "Sleeping bag -10°C", Category = "Sleeping", DailyPrice = 5.50m, Stock = 20 },
                        new Product { Name = "Trekking poles", Category = "Accessories", DailyPrice = 2.00m, Stock = 30 },
                        new Product { Name = "Gas stove Jetboil", Category = "Cooking", DailyPrice = 4.00m, Stock = 10 });
                    await db.SaveChangesAsync(stoppingToken);
                }
                Completed = true;
                logger.LogInformation("Catalog database is ready");
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Catalog database is not available yet: {Error}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

public sealed class CatalogDbInitializedCheck(CatalogDbInitializer initializer) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(initializer.Completed ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("schema/seed not applied yet"));
}
