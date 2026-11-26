var builder = DistributedApplication.CreateBuilder(args);

// ── Secrets (Parameters:* in appsettings.Development.json or user secrets) ──
var jwtSecret = builder.AddParameter("jwt-secret", secret: true);
var seedPassword = builder.AddParameter("seed-password", secret: true);
var aggregatorSecret = builder.AddParameter("aggregator-secret", secret: true);
var keycloakAdmin = builder.AddParameter("keycloak-admin");
var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", secret: true);

// ── Part 1: Auth Service with its own SQL Server database "IdentityDb" ──
var identityDb = builder.AddSqlServer("identity-sql")
    .WithDataVolume()
    .AddDatabase("IdentityDb");

var authApi = builder.AddProject<Projects.Auth_Api>("auth-api")
    .WithReference(identityDb)
    .WaitFor(identityDb)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("SeedAdmin__Password", seedPassword);

// ── Part 2: Duende IdentityServer with a SEPARATE SQL Server and database "IdentityServerDb" ──
var identityServerDb = builder.AddSqlServer("identityserver-sql")
    .WithDataVolume()
    .AddDatabase("IdentityServerDb");

var identityServer = builder.AddProject<Projects.Platform_IdentityServer>("identityserver")
    .WithReference(identityServerDb)
    .WaitFor(identityServerDb)
    .WithEndpoint("http", endpoint => endpoint.Port = 5000) // http://localhost:5000 — the Authority
    .WithEnvironment("SeedUsers__Password", seedPassword)
    .WithEnvironment("Clients__Aggregator__Secret", aggregatorSecret);
var identityServerUrl = identityServer.GetEndpoint("http");

// ── Part 3: Keycloak (trajectory B — Aspire integration). Realm, clients, roles and users: infra/keycloak (pulumi up) ──
var keycloak = builder.AddKeycloak("keycloak", 8080, keycloakAdmin, keycloakAdminPassword)
    .WithDataVolume(); // realm and users survive restarts

// ── Business microservices: validate tokens of all three providers locally ──
var orders = builder.AddProject<Projects.Orders_Api>("orders-api")          // https://localhost:5001
    .WithReference(keycloak).WaitFor(keycloak)
    .WaitFor(identityServer)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("IdentityServer__Authority", identityServerUrl);

var catalog = builder.AddProject<Projects.Catalog_Api>("catalog-api")       // products-api, https://localhost:5002
    .WithReference(keycloak).WaitFor(keycloak)
    .WaitFor(identityServer)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("IdentityServer__Authority", identityServerUrl);

var payments = builder.AddProject<Projects.Payments_Api>("payments-api")    // https://localhost:5003
    .WithReference(keycloak).WaitFor(keycloak)
    .WaitFor(identityServer)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("IdentityServer__Authority", identityServerUrl);

// Aggregator calls Orders and Products with a Client Credentials token from IdentityServer.
var aggregator = builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(orders).WithReference(catalog)
    .WithReference(keycloak).WaitFor(keycloak)
    .WaitFor(identityServer)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("IdentityServer__Authority", identityServerUrl)
    .WithEnvironment("IdentityServer__ClientSecret", aggregatorSecret);

// ── API Gateway: the only externally exposed HTTP endpoint ──
builder.AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithReference(authApi).WithReference(orders).WithReference(catalog).WithReference(payments).WithReference(aggregator)
    .WithReference(keycloak).WaitFor(keycloak)
    .WaitFor(identityServer)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("IdentityServer__Authority", identityServerUrl)
    .WithExternalHttpEndpoints();

builder.Build().Run();
