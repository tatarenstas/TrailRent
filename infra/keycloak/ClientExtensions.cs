using Pulumi;
using Pulumi.Keycloak.OpenId;

namespace TrailRent.Keycloak;

/// <summary>Extension methods for the repeated client wiring: default scopes and audience mappers.</summary>
public static class ClientExtensions
{
    /// <summary>
    /// Standard default scopes plus the realm's "trailrent-permissions" scope.
    /// "basic" carries "sub" in Keycloak 25+, so it must stay in the list.
    /// </summary>
    public static Client WithDefaultScopes(this Client client, Output<string> realmId, ClientScope permissionsScope, CustomResourceOptions options)
    {
        _ = new ClientDefaultScopes($"{client.GetResourceName()}-default-scopes", new ClientDefaultScopesArgs
        {
            RealmId = realmId,
            ClientId = client.Id,
            DefaultScopes =
            [
                Output.Create("basic"), Output.Create("profile"), Output.Create("email"),
                Output.Create("roles"), Output.Create("web-origins"), Output.Create("acr"),
                permissionsScope.Name,
            ],
        }, options);
        return client;
    }

    /// <summary>Adds "aud" = each resource server, so orders-api / products-api / payments-api accept the token.</summary>
    public static Client WithAudiences(this Client client, Output<string> realmId, IEnumerable<string> audiences, CustomResourceOptions options)
    {
        foreach (var audience in audiences)
            _ = new AudienceProtocolMapper($"{client.GetResourceName()}-aud-{audience}", new AudienceProtocolMapperArgs
            {
                RealmId = realmId,
                ClientId = client.Id,
                Name = $"audience {audience}",
                IncludedClientAudience = audience,
                AddToAccessToken = true,
                AddToIdToken = false,
            }, options);
        return client;
    }
}
