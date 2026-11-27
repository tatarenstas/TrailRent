using TrailRent.AppHost;

// TrailRent platform model. The same model drives:
//   dotnet run                  -> local containers + Aspire dashboard;
//   aspirate generate / apply   -> Kubernetes manifests in ./aspirate-output (Lab 10, part 1).
var builder = DistributedApplication.CreateBuilder(args);

// ── Secrets are parameters, never literals. Passwords of SQL Server, MongoDB, Redis and RabbitMQ are generated;
// the JWT signing key must equal the Lab 09 Auth Service key, so it is asked for
// (user-secrets "Parameters:jwt-secret" locally, aspirate prompt + encrypted secret store for Kubernetes).
var jwtSecret = builder.AddParameter("jwt-secret", secret: true);

// ── Infrastructure
var sql = builder.AddSqlServer("sql");
var catalogDb = sql.AddDatabase("CatalogDb");
var ordersDb = sql.AddDatabase("OrdersDb");

var mongo = builder.AddMongoDB("mongo");
var reviewsDb = mongo.AddDatabase("ReviewsDb");

var cache = builder.AddRedis("cache");
var messaging = builder.AddRabbitMQ("messaging");

// ── Services. Resource names become Kubernetes Service (DNS) names: catalog-api, orders-api, ...
// Readiness (/health/ready) checks the service's own dependencies — the same endpoint Kubernetes probes.
var catalog = builder.AddProject<Projects.Catalog_Api>("catalog-api")
    .WithReference(catalogDb).WithReference(cache).WithReference(messaging)
    .WaitFor(sql).WaitFor(cache).WaitFor(messaging)
    .WithHttpHealthCheck("/health/ready")
    .WithConnectionStringsOnly();

var orders = builder.AddProject<Projects.Orders_Api>("orders-api")
    .WithReference(ordersDb).WithReference(messaging).WithReference(catalog)
    .WaitFor(sql).WaitFor(messaging)
    .WithHttpHealthCheck("/health/ready")
    .WithConnectionStringsOnly();

var reviews = builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
    .WithReference(reviewsDb).WithReference(messaging)
    .WaitFor(mongo).WaitFor(messaging)
    .WithHttpHealthCheck("/health/ready")
    .WithConnectionStringsOnly();

var aggregator = builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(catalog).WithReference(orders).WithReference(reviews)
    .WithHttpHealthCheck("/health/ready");

builder.AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithReference(catalog).WithReference(orders).WithReference(reviews).WithReference(aggregator)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health/ready");

builder.Build().Run();
