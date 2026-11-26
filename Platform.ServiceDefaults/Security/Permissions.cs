namespace TrailRent.ServiceDefaults.Security;

/// <summary>
/// Permission names (Keycloak authorization scopes) of every resource server. Table 6 of the lab.
/// The same strings are provisioned by infra/keycloak and used by [RequirePermission] on endpoints.
/// </summary>
public static class Permissions
{
    public static class Orders
    {
        public const string Read = "orders:read";
        public const string Create = "orders:create";
        public const string Update = "orders:update";
        public const string Delete = "orders:delete";
        public const string Approve = "orders:approve";
        public static readonly string[] All = [Read, Create, Update, Delete, Approve];
    }

    public static class Products
    {
        public const string Read = "products:read";
        public const string Create = "products:create";
        public const string Update = "products:update";
        public const string Delete = "products:delete";
        public const string Publish = "products:publish";
        public static readonly string[] All = [Read, Create, Update, Delete, Publish];
    }

    public static class Payments
    {
        public const string Read = "payments:read";
        public const string Process = "payments:process";
        public const string Refund = "payments:refund";
        public static readonly string[] All = [Read, Process, Refund];
    }

    /// <summary>
    /// Role → permission matrix (Table 7). Keycloak is the source of truth for Keycloak tokens; this copy
    /// is only used to translate the roles of the own Auth Service (Admin / User) into the same permissions.
    /// payments-api grants nothing to manager / user / guest on purpose.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> RoleMatrix =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["admin"] = [.. Orders.All, .. Products.All, .. Payments.All],
            ["manager"] = [Orders.Read, Orders.Update, Orders.Approve, Products.Read, Products.Update, Products.Publish],
            ["user"] = [Orders.Read, Orders.Create, Products.Read],
            ["guest"] = [Products.Read],
        };

    /// <summary>
    /// IdentityServer API scopes are coarser (read / write). A permission is satisfied by its scope.
    /// payments.manage is granted only to the Postman client; for user tokens it is further limited to the admin role.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> IdentityServerScopes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Orders.Read] = "orders.read",
            [Orders.Create] = "orders.write",
            [Orders.Update] = "orders.write",
            [Orders.Delete] = "orders.write",
            [Orders.Approve] = "orders.write",
            [Products.Read] = "products.read",
            [Products.Create] = "products.write",
            [Products.Update] = "products.write",
            [Products.Delete] = "products.write",
            [Products.Publish] = "products.write",
            [Payments.Read] = "payments.manage",
            [Payments.Process] = "payments.manage",
            [Payments.Refund] = "payments.manage",
        };
}
