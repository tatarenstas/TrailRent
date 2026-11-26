using Duende.IdentityServer;
using Duende.IdentityServer.Models;
using IdentityModel;

namespace TrailRent.IdentityServer;

/// <summary>
/// Resources, scopes and clients of the TrailRent IdentityServer. Seeded into ConfigurationDbContext
/// (tables Clients, ClientSecrets, ApiResources, ApiScopes, IdentityResources) on first start.
/// </summary>
public static class Config
{
    public static IEnumerable<IdentityResource> IdentityResources =>
    [
        new IdentityResources.OpenId(),
        new IdentityResources.Profile(),
        new IdentityResource("roles", "User roles", [JwtClaimTypes.Role]),
    ];

    /// <summary>Fine-grained permissions: one scope per kind of action instead of "all or nothing".</summary>
    public static IEnumerable<ApiScope> ApiScopes =>
    [
        new("orders.read", "Read rental orders"),
        new("orders.write", "Create, change, approve and delete rental orders"),
        new("products.read", "Read the equipment catalog"),
        new("products.write", "Manage the equipment catalog"),
        new("payments.manage", "Manage payments (admin users only)"),
    ];

    /// <summary>One ApiResource per microservice; its name is the "aud" the service validates.</summary>
    public static IEnumerable<ApiResource> ApiResources =>
    [
        new("orders_api", "Orders Service") { Scopes = { "orders.read", "orders.write" }, UserClaims = { JwtClaimTypes.Role, JwtClaimTypes.Name } },
        new("products_api", "Products (Catalog) Service") { Scopes = { "products.read", "products.write" }, UserClaims = { JwtClaimTypes.Role, JwtClaimTypes.Name } },
        new("payments_api", "Payments Service") { Scopes = { "payments.manage" }, UserClaims = { JwtClaimTypes.Role, JwtClaimTypes.Name } },
    ];

    public static IEnumerable<Client> Clients(IConfiguration configuration) =>
    [
        // Postman — Authorization Code (confidential client) for a user behind a browser.
        new Client
        {
            ClientId = "postman",
            ClientName = "Postman",
            AllowedGrantTypes = GrantTypes.Code,
            RequirePkce = true,
            ClientSecrets = { new Secret((configuration["Clients:Postman:Secret"] ?? "secret").Sha256()) },
            RedirectUris = { "https://oauth.pstmn.io/v1/callback" },
            AllowedScopes =
            {
                IdentityServerConstants.StandardScopes.OpenId, IdentityServerConstants.StandardScopes.Profile, "roles",
                "orders.read", "orders.write", "products.read", "products.write", "payments.manage",
            },
            AllowOfflineAccess = true, // refresh tokens
            AccessTokenLifetime = 900,
        },
        // Aggregator — Client Credentials (service-to-service). The token has no "sub": no user context.
        new Client
        {
            ClientId = "aggregator_service",
            ClientName = "Platform.Aggregator",
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            ClientSecrets = { new Secret((configuration["Clients:Aggregator:Secret"] ?? "aggregator_secret").Sha256()) },
            AllowedScopes = { "orders.read", "products.read" },
            AccessTokenLifetime = 900,
        },
        // Swagger UI — public client: no secret, so PKCE is mandatory.
        new Client
        {
            ClientId = "swagger",
            ClientName = "Swagger UI",
            AllowedGrantTypes = GrantTypes.Code,
            RequirePkce = true,
            RequireClientSecret = false,
            RedirectUris =
            {
                "https://localhost:5001/swagger/oauth2-redirect.html",
                "https://localhost:5002/swagger/oauth2-redirect.html",
                "https://localhost:5003/swagger/oauth2-redirect.html",
            },
            AllowedCorsOrigins = { "https://localhost:5001", "https://localhost:5002", "https://localhost:5003" },
            AllowedScopes =
            {
                IdentityServerConstants.StandardScopes.OpenId, IdentityServerConstants.StandardScopes.Profile, "roles",
                "orders.read", "orders.write", "products.read", "products.write", "payments.manage",
            },
            AccessTokenLifetime = 900,
        },
    ];
}
