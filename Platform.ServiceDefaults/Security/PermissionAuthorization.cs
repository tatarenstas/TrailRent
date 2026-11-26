using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;

namespace TrailRent.ServiceDefaults.Security;

/// <summary>Requirement "the caller's token grants <see cref="Permission"/>".</summary>
public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

/// <summary>
/// Marks an endpoint with the permission it needs. The policy with the same name is registered in Program.cs,
/// so the decision is made LOCALLY by the microservice, without calling the identity provider.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public RequirePermissionAttribute(string permission) : base(permission) => Permission = permission;

    public string Permission { get; }
}

/// <summary>
/// Reads the permissions granted by the validated token. The source depends on the issuer:
/// • Keycloak — <c>authorization.permissions[].scopes</c> (RPT issued by Authorization Services for the uma-ticket grant),
///   <c>permissions.&lt;resource-server&gt;</c> (protocol mapper from infra/keycloak) and
///   <c>resource_access.&lt;resource-server&gt;.roles</c> (client roles named after scopes, granted via composite realm roles);
/// • Auth Service — <c>role</c> claims mapped through <see cref="Permissions.RoleMatrix"/>;
/// • IdentityServer — <c>scope</c> claims mapped through <see cref="Permissions.IdentityServerScopes"/>. For a user token
///   (has <c>sub</c>) the result is intersected with the user's roles: scopes limit the client, roles limit the user.
///   A Client Credentials token has no <c>sub</c>, so only its scopes count.
/// A missing permission leaves the requirement unmet, so ASP.NET Core answers 403, never 500.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && GrantedPermissions(context.User).Contains(requirement.Permission))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }

    public static HashSet<string> GrantedPermissions(ClaimsPrincipal user)
    {
        var issuer = user.FindFirst("iss")?.Value ?? "";

        if (issuer.Contains("/realms/", StringComparison.Ordinal))
        {
            var keycloak = new HashSet<string>(StringComparer.Ordinal);
            foreach (var claim in user.FindAll("authorization")) AddKeycloakAuthorization(claim.Value, keycloak);
            foreach (var claim in user.FindAll("resource_access")) AddKeycloakResourceAccess(claim.Value, keycloak);
            foreach (var claim in user.FindAll("permissions")) AddKeycloakPermissionsClaim(claim.Value, keycloak);
            return keycloak;
        }

        var byRoles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in user.FindAll("role").Select(c => c.Value))
            if (Permissions.RoleMatrix.TryGetValue(role, out var permissions))
                byRoles.UnionWith(permissions);

        if (issuer == AuthSchemes.AuthServiceIssuer) return byRoles;

        var scopes = user.FindAll("scope").SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet();
        var byScopes = Permissions.IdentityServerScopes.Where(p => scopes.Contains(p.Value)).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        if (user.FindFirst("sub") is not null) byScopes.IntersectWith(byRoles);
        return byScopes;
    }

    private static void AddKeycloakAuthorization(string json, HashSet<string> granted)
    {
        if (!TryParse(json, out var root) || !root.TryGetProperty("permissions", out var permissions)) return;
        foreach (var permission in permissions.EnumerateArray())
            if (permission.TryGetProperty("scopes", out var scopes))
                foreach (var scope in scopes.EnumerateArray())
                    if (scope.GetString() is { } value) granted.Add(value);
    }

    private static void AddKeycloakResourceAccess(string json, HashSet<string> granted)
    {
        if (!TryParse(json, out var root)) return;
        foreach (var client in root.EnumerateObject())
            if (client.Value.TryGetProperty("roles", out var roles))
                foreach (var role in roles.EnumerateArray())
                    if (role.GetString() is { } value && value.Contains(':')) granted.Add(value);
    }

    private static void AddKeycloakPermissionsClaim(string json, HashSet<string> granted)
    {
        if (!TryParse(json, out var root)) return;
        foreach (var resourceServer in root.EnumerateObject())
            if (resourceServer.Value.ValueKind == JsonValueKind.Array)
                foreach (var scope in resourceServer.Value.EnumerateArray())
                    if (scope.GetString() is { } value) granted.Add(value);
    }

    private static bool TryParse(string json, out JsonElement root)
    {
        try
        {
            root = JsonDocument.Parse(json).RootElement.Clone();
            return root.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            root = default;
            return false;
        }
    }
}

public static class PermissionAuthorizationExtensions
{
    /// <summary>One policy per permission (tables 3.3.1–3.3.3), each evaluated by <see cref="PermissionAuthorizationHandler"/>.</summary>
    public static AuthorizationOptions AddPermissionPolicies(this AuthorizationOptions options, IEnumerable<string> permissions)
    {
        foreach (var permission in permissions)
            options.AddPolicy(permission, policy => policy
                .AddAuthenticationSchemes(AuthSchemes.Bearer)
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permission)));
        return options;
    }

    /// <summary>Scope-based policy for IdentityServer access tokens (Part 2), e.g. "orders.read".</summary>
    public static AuthorizationOptions AddScopePolicy(this AuthorizationOptions options, string scope)
    {
        options.AddPolicy(scope, policy => policy
            .AddAuthenticationSchemes(AuthSchemes.IdentityServer)
            .RequireAuthenticatedUser()
            .RequireAssertion(ctx => ctx.User.FindAll("scope")
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Contains(scope)));
        return options;
    }
}
