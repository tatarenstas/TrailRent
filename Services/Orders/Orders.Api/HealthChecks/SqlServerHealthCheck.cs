using Dapper;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrailRent.Orders.Api.Data;

namespace TrailRent.Orders.Api.HealthChecks;

/// <summary>Readiness: SQL Server answers SELECT 1 and the schema initializer has finished.</summary>
public sealed class SqlServerHealthCheck(SqlConnectionFactory connections, OrdersDbInitializer initializer) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (!initializer.Completed) return HealthCheckResult.Unhealthy("schema not applied yet");
        try
        {
            await using var connection = connections.Create();
            await connection.ExecuteScalarAsync<int>(new CommandDefinition("SELECT 1", commandTimeout: 3, cancellationToken: ct));
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("SQL Server unavailable", ex);
        }
    }
}
