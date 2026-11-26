using System.Collections.Immutable;
using Pulumi;
using Pulumi.Keycloak;
using Pulumi.Keycloak.Inputs;
using Pulumi.Keycloak.OpenId;
using Pulumi.Keycloak.OpenId.Inputs;
using KeycloakProvider = Pulumi.Keycloak.Provider;

namespace TrailRent.Keycloak;

/// <summary>
/// pulumi up → realm DevRealmDrivers with:
/// resource servers (orders-api, products-api, payments-api) + their scopes, client roles and permission policies;
/// realm roles admin / manager / user / guest (composite over client roles);
/// clients for Authorization Code (Postman, Swagger) and Client Credentials (Aggregator);
/// a "permissions" protocol mapper; one test user per role.
/// </summary>
public sealed class KeycloakStack : Stack
{
    public KeycloakStack()
    {
        var config = new Pulumi.Config();
        var keycloakUrl = config.Get("keycloakUrl") ?? "http://localhost:8080";

        var provider = new KeycloakProvider("keycloak", new ProviderArgs
        {
            Url = keycloakUrl,
            Realm = "master",
            ClientId = "admin-cli",
            Username = config.Get("adminUsername") ?? "admin",
            Password = config.RequireSecret("adminPassword"),
            InitialLogin = false,
        });
        var opts = new CustomResourceOptions { Provider = provider };

        // ── Realm ──
        var realm = new Realm("dev-realm", new RealmArgs
        {
            RealmName = PermissionMatrix.RealmName,
            DisplayName = "TrailRent (development)",
            Enabled = true,
            RegistrationAllowed = true,
            ResetPasswordAllowed = true,
            RememberMe = true,
            LoginWithEmailAllowed = true,
            VerifyEmail = false,
            LoginTheme = "keycloak",
            AccountTheme = "keycloak.v3",
            SslRequired = "external",
            AccessTokenLifespan = "15m",
            PasswordPolicy = "length(8) and digits(1) and upperCase(1) and notUsername",
        }, opts);
        var realmId = realm.Id;
        var clients = new ClientFactory(realmId, opts);

        // ── Resource servers: scopes, client roles (one per scope) and the resource that carries the scopes ──
        var resourceServers = new Dictionary<string, Client>();
        var clientRoles = new Dictionary<(string Rs, string Scope), Role>();
        var authScopes = new Dictionary<(string Rs, string Scope), ClientAuthorizationScope>();
        var resources = new Dictionary<string, ClientAuthorizationResource>();

        foreach (var rs in PermissionMatrix.ResourceServers)
        {
            var server = clients.ResourceServer(rs.ClientId);
            resourceServers[rs.ClientId] = server;

            foreach (var scope in rs.Scopes)
            {
                var key = $"{rs.ClientId}-{scope.Replace(':', '-')}";
                authScopes[(rs.ClientId, scope)] = new ClientAuthorizationScope($"{key}-scope", new ClientAuthorizationScopeArgs
                {
                    RealmId = realmId,
                    ResourceServerId = server.ResourceServerId,
                    Name = scope,
                }, opts);
                // Client-level role with the same name: lands in resource_access.<rs>.roles and in the "permissions" claim.
                clientRoles[(rs.ClientId, scope)] = new Role($"{key}-role", new RoleArgs
                {
                    RealmId = realmId,
                    ClientId = server.Id,
                    Name = scope,
                    Description = $"Permission {scope} on {rs.ClientId}",
                }, opts);
            }

            resources[rs.ClientId] = new ClientAuthorizationResource($"{rs.ClientId}-resource", new ClientAuthorizationResourceArgs
            {
                RealmId = realmId,
                ResourceServerId = server.ResourceServerId,
                Name = rs.ResourceName,
                DisplayName = $"{rs.ResourceName} API",
                Uris = [$"/{rs.ResourceName}/*"],
                Scopes = rs.Scopes,
            }, new CustomResourceOptions
            {
                Provider = provider,
                // Scopes are referenced by name, so the dependency on the scope resources is declared explicitly.
                DependsOn = authScopes.Where(s => s.Key.Rs == rs.ClientId).Select(s => (Resource)s.Value).ToList(),
            });
        }

        // ── Realm roles: composite over the client roles they are granted (table 7) ──
        var realmRoles = new Dictionary<string, Role>();
        foreach (var roleName in PermissionMatrix.RealmRoles)
        {
            var grants = PermissionMatrix.Grants[roleName];
            realmRoles[roleName] = new Role($"realm-role-{roleName}", new RoleArgs
            {
                RealmId = realmId,
                Name = roleName,
                Description = $"TrailRent {roleName}",
                CompositeRoles = grants.SelectMany(g => g.Value.Select(scope => clientRoles[(g.Key, scope)].Id)).ToArray(),
            }, opts);
        }

        // ── Permission policies: role policy per realm role, scope permission per scope ──
        foreach (var rs in PermissionMatrix.ResourceServers)
        {
            var server = resourceServers[rs.ClientId];
            var rolePolicies = new Dictionary<string, ClientRolePolicy>();
            foreach (var roleName in PermissionMatrix.RealmRoles.Where(r => PermissionMatrix.Grants[r].ContainsKey(rs.ClientId)))
            {
                rolePolicies[roleName] = new ClientRolePolicy($"{rs.ClientId}-{roleName}-policy", new ClientRolePolicyArgs
                {
                    RealmId = realmId,
                    ResourceServerId = server.ResourceServerId,
                    Name = $"role-{roleName}",
                    Type = "role",
                    Logic = "POSITIVE",
                    DecisionStrategy = "UNANIMOUS",
                    Roles = [new ClientRolePolicyRoleArgs { Id = realmRoles[roleName].Id, Required = true }],
                }, opts);
            }

            foreach (var scope in rs.Scopes)
            {
                var policies = PermissionMatrix.RolesWith(rs.ClientId, scope).Select(r => rolePolicies[r].Id).ToArray();
                _ = new ClientAuthorizationPermission($"{rs.ClientId}-{scope.Replace(':', '-')}-permission", new ClientAuthorizationPermissionArgs
                {
                    RealmId = realmId,
                    ResourceServerId = server.ResourceServerId,
                    Name = $"{scope} permission",
                    Description = $"{scope}: {string.Join(", ", PermissionMatrix.RolesWith(rs.ClientId, scope))}",
                    Type = "scope",
                    Resources = [resources[rs.ClientId].Id],
                    Scopes = [authScopes[(rs.ClientId, scope)].Id],
                    Policies = policies,
                    DecisionStrategy = "AFFIRMATIVE", // any listed role is enough
                }, opts);
            }
        }

        // ── "permissions" claim: protocol mappers in a shared client scope ──
        var permissionsScope = new ClientScope("permissions-scope", new ClientScopeArgs
        {
            RealmId = realmId,
            Name = "trailrent-permissions",
            Description = "permissions.<resource-server> = granted scopes (client roles)",
            IncludeInTokenScope = false,
        }, opts);
        foreach (var rs in PermissionMatrix.ResourceServers)
            _ = new UserClientRoleProtocolMapper($"permissions-mapper-{rs.ClientId}", new UserClientRoleProtocolMapperArgs
            {
                RealmId = realmId,
                ClientScopeId = permissionsScope.Id,
                Name = $"permissions {rs.ClientId}",
                ClientIdForRoleMappings = rs.ClientId,
                ClaimName = $"permissions.{rs.ClientId}",
                ClaimValueType = "String",
                Multivalued = true,
                AddToAccessToken = true,
                AddToIdToken = false,
                AddToUserinfo = false,
            }, new CustomResourceOptions { Provider = provider, DependsOn = { resourceServers[rs.ClientId] } });

        // ── Application clients (factory) + default scopes and audiences (extension methods) ──
        var audiences = PermissionMatrix.ResourceServers.Select(rs => rs.ClientId).ToArray();

        var postman = clients.AuthorizationCode("orders.postman", "Postman", "https://oauth.pstmn.io/v1/callback")
            .WithDefaultScopes(realmId, permissionsScope, opts)
            .WithAudiences(realmId, audiences, opts);

        var swagger = clients.PublicAuthorizationCode("orders.swagger", "Swagger UI",
                ["https://localhost:5001/swagger/oauth2-redirect.html", "https://localhost:5002/swagger/oauth2-redirect.html", "https://localhost:5003/swagger/oauth2-redirect.html"],
                ["https://localhost:5001", "https://localhost:5002", "https://localhost:5003"])
            .WithDefaultScopes(realmId, permissionsScope, opts)
            .WithAudiences(realmId, audiences, opts);

        var aggregator = clients.ClientCredentials("orders.aggregator", "Platform.Aggregator")
            .WithDefaultScopes(realmId, permissionsScope, opts)
            .WithAudiences(realmId, ["orders-api", "products-api"], opts);

        // Client-level roles for the service account (no user: Client Credentials).
        foreach (var (rs, scopes) in PermissionMatrix.AggregatorServiceAccount)
            foreach (var scope in scopes)
                _ = new ClientServiceAccountRole($"aggregator-sa-{rs}-{scope.Replace(':', '-')}", new ClientServiceAccountRoleArgs
                {
                    RealmId = realmId,
                    ServiceAccountUserId = aggregator.ServiceAccountUserId,
                    ClientId = resourceServers[rs].Id,
                    Role = scope,
                }, new CustomResourceOptions { Provider = provider, DependsOn = { clientRoles[(rs, scope)] } });

        // ── Test users: verified email, TEMPORARY password, one realm role each ──
        var testPassword = config.RequireSecret("testUserPassword");
        foreach (var (username, roleName, firstName, lastName) in PermissionMatrix.TestUsers)
        {
            var user = new User($"user-{username}", new UserArgs
            {
                RealmId = realmId,
                Username = username,
                Email = $"{username}@trailrent.local",
                EmailVerified = true,
                Enabled = true,
                FirstName = firstName,
                LastName = lastName,
                InitialPassword = new UserInitialPasswordArgs { Value = testPassword, Temporary = true },
            }, opts);
            _ = new UserRoles($"user-{username}-roles", new UserRolesArgs
            {
                RealmId = realmId,
                UserId = user.Id,
                RoleIds = [realmRoles[roleName].Id],
                Exhaustive = false, // keep default-roles-devrealmdrivers
            }, opts);
        }

        // ── Outputs ──
        RealmUrl = Output.Format($"{keycloakUrl}/realms/{realm.RealmName}");
        AdminConsoleUrl = Output.Format($"{keycloakUrl}/admin/master/console/#/{realm.RealmName}");
        ClientIds = Output.All(postman.ClientId, swagger.ClientId, aggregator.ClientId)
            .Apply(ids => ids.ToImmutableArray());
        ClientSecrets = Output.All(postman.ClientSecret, aggregator.ClientSecret)
            .Apply(s => ImmutableDictionary<string, string>.Empty.Add("orders.postman", s[0]).Add("orders.aggregator", s[1]));
        ClientSecrets = Output.CreateSecret(ClientSecrets);
        ResourceServerIds = Output.All(resourceServers.Values.Select(c => c.ClientId)).Apply(ids => ids.ToImmutableArray());
    }

    [Output] public Output<string> RealmUrl { get; private set; } = null!;
    [Output] public Output<string> AdminConsoleUrl { get; private set; } = null!;
    [Output] public Output<ImmutableArray<string>> ClientIds { get; private set; } = null!;
    [Output] public Output<ImmutableDictionary<string, string>> ClientSecrets { get; private set; } = null!;
    [Output] public Output<ImmutableArray<string>> ResourceServerIds { get; private set; } = null!;
}
