using Dapper;
using Microsoft.Data.SqlClient;

namespace TrailRent.Orders.Api.Data;

public sealed record Order(Guid Id, int ProductId, string ProductName, string Customer, int Days, decimal Total, DateTime CreatedAt);

/// <summary>ADO.NET + Dapper access to the Orders table in OrdersDb.</summary>
public sealed class OrderRepository(SqlConnectionFactory connections)
{
    public async Task<IReadOnlyList<Order>> ListAsync(int? productId, CancellationToken ct)
    {
        await using var connection = connections.Create();
        var sql = "SELECT Id, ProductId, ProductName, Customer, Days, Total, CreatedAt FROM dbo.Orders"
                  + (productId is null ? "" : " WHERE ProductId = @productId")
                  + " ORDER BY CreatedAt DESC";
        var rows = await connection.QueryAsync<Order>(new CommandDefinition(sql, new { productId }, cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<Order?> GetAsync(Guid id, CancellationToken ct)
    {
        await using var connection = connections.Create();
        return await connection.QuerySingleOrDefaultAsync<Order>(new CommandDefinition(
            "SELECT Id, ProductId, ProductName, Customer, Days, Total, CreatedAt FROM dbo.Orders WHERE Id = @id", new { id }, cancellationToken: ct));
    }

    public async Task AddAsync(Order order, CancellationToken ct)
    {
        await using var connection = connections.Create();
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO dbo.Orders (Id, ProductId, ProductName, Customer, Days, Total, CreatedAt) VALUES (@Id, @ProductId, @ProductName, @Customer, @Days, @Total, @CreatedAt)",
            order, cancellationToken: ct));
    }

    public async Task<int> RenameProductAsync(int productId, string name, CancellationToken ct)
    {
        await using var connection = connections.Create();
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.Orders SET ProductName = @name WHERE ProductId = @productId", new { productId, name }, cancellationToken: ct));
    }
}

public sealed class SqlConnectionFactory(string connectionString)
{
    public string ConnectionString => connectionString;
    public SqlConnection Create() => new(connectionString);
}

/// <summary>
/// Creates OrdersDb and the Orders table if missing (Aspire creates databases only in local runs,
/// not in Kubernetes), retrying every 5 s until SQL Server is reachable.
/// </summary>
public sealed class OrdersDbInitializer(SqlConnectionFactory connections, ILogger<OrdersDbInitializer> logger) : BackgroundService
{
    public bool Completed { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var target = new SqlConnectionStringBuilder(connections.ConnectionString);
        var database = string.IsNullOrEmpty(target.InitialCatalog) ? "OrdersDb" : target.InitialCatalog;
        var master = new SqlConnectionStringBuilder(connections.ConnectionString) { InitialCatalog = "master" }.ConnectionString;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var connection = new SqlConnection(master))
                    await connection.ExecuteAsync($"IF DB_ID(N'{database.Replace("'", "''")}') IS NULL CREATE DATABASE [{database.Replace("]", "]]")}]");

                await using (var connection = connections.Create())
                    await connection.ExecuteAsync("""
                        IF OBJECT_ID(N'dbo.Orders', N'U') IS NULL
                        CREATE TABLE dbo.Orders (
                            Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                            ProductId INT NOT NULL,
                            ProductName NVARCHAR(200) NOT NULL,
                            Customer NVARCHAR(200) NOT NULL,
                            Days INT NOT NULL,
                            Total DECIMAL(10,2) NOT NULL,
                            CreatedAt DATETIME2 NOT NULL);
                        """);
                Completed = true;
                logger.LogInformation("Orders database is ready");
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Orders database is not available yet: {Error}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
