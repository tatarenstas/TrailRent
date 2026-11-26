namespace TrailRent.Keycloak;

/// <summary>Resource server (one per microservice) and the full set of its scopes — table 6.</summary>
public sealed record ResourceServerSpec(string ClientId, string ResourceName, string[] Scopes);

/// <summary>
/// Single source of truth for the Keycloak authorization model: tables 6 and 7 of the lab.
/// The microservices check the same scope strings with [RequirePermission("...")].
/// </summary>
public static class PermissionMatrix
{
    public const string RealmName = "DevRealmDrivers";

    public static readonly ResourceServerSpec[] ResourceServers =
    [
        new("orders-api", "orders", ["orders:read", "orders:create", "orders:update", "orders:delete", "orders:approve"]),
        new("products-api", "products", ["products:read", "products:create", "products:update", "products:delete", "products:publish"]),
        new("payments-api", "payments", ["payments:read", "payments:process", "payments:refund"]),
    ];

    public static readonly string[] RealmRoles = ["admin", "manager", "user", "guest"];

    /// <summary>
    /// Role → scopes per resource server (table 7). payments-api grants NOTHING to manager / user / guest:
    /// payments are the most sensitive resource, so only admin reaches them. This is deliberate.
    /// </summary>
    public static readonly Dictionary<string, Dictionary<string, string[]>> Grants = new()
    {
        ["admin"] = ResourceServers.ToDictionary(rs => rs.ClientId, rs => rs.Scopes), // ALL permissions
        ["manager"] = new()
        {
            ["orders-api"] = ["orders:read", "orders:update", "orders:approve"],
            ["products-api"] = ["products:read", "products:update", "products:publish"],
        },
        ["user"] = new()
        {
            ["orders-api"] = ["orders:read", "orders:create"],
            ["products-api"] = ["products:read"],
        },
        ["guest"] = new()
        {
            ["products-api"] = ["products:read"],
        },
    };

    /// <summary>Roles that hold <paramref name="scope"/> on <paramref name="resourceServer"/>.</summary>
    public static IEnumerable<string> RolesWith(string resourceServer, string scope) =>
        Grants.Where(g => g.Value.TryGetValue(resourceServer, out var scopes) && scopes.Contains(scope)).Select(g => g.Key);

    /// <summary>One test user per role; initial passwords are temporary and must be changed on first login.</summary>
    public static readonly (string Username, string Role, string FirstName, string LastName)[] TestUsers =
    [
        ("alice", "admin", "Alice", "Admin"),
        ("john.manager", "manager", "John", "Manager"),
        ("bob", "user", "Bob", "User"),
        ("gina.guest", "guest", "Gina", "Guest"),
    ];

    /// <summary>Client-level roles given to the Aggregator's service account (Client Credentials).</summary>
    public static readonly Dictionary<string, string[]> AggregatorServiceAccount = new()
    {
        ["orders-api"] = ["orders:read"],
        ["products-api"] = ["products:read"],
    };
}
