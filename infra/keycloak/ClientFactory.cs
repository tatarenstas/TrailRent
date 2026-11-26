using Pulumi;
using Pulumi.Keycloak.OpenId;

namespace TrailRent.Keycloak;

/// <summary>Factory for the application clients of the realm: one method per OAuth 2.0 flow.</summary>
public sealed class ClientFactory(Output<string> realmId, CustomResourceOptions options)
{
    /// <summary>Authorization Code Flow, confidential client (has a secret) — e.g. Postman. PKCE S256 on top.</summary>
    public Client AuthorizationCode(string clientId, string name, params string[] redirectUris) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = true,
            DirectAccessGrantsEnabled = false,
            ImplicitFlowEnabled = false,
            ServiceAccountsEnabled = false,
            PkceCodeChallengeMethod = "S256",
            ValidRedirectUris = redirectUris,
            AccessTokenLifespan = "900",
        }, options);

    /// <summary>Authorization Code Flow, PUBLIC client (no secret, e.g. Swagger UI in the browser): PKCE is mandatory.</summary>
    public Client PublicAuthorizationCode(string clientId, string name, string[] redirectUris, string[] webOrigins) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            AccessType = "PUBLIC",
            StandardFlowEnabled = true,
            DirectAccessGrantsEnabled = false,
            ImplicitFlowEnabled = false,
            PkceCodeChallengeMethod = "S256",
            ValidRedirectUris = redirectUris,
            WebOrigins = webOrigins,
            AccessTokenLifespan = "900",
        }, options);

    /// <summary>Client Credentials Flow (service-to-service): only a service account, no browser login.</summary>
    public Client ClientCredentials(string clientId, string name) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = false,
            DirectAccessGrantsEnabled = false,
            ImplicitFlowEnabled = false,
            ServiceAccountsEnabled = true,
            AccessTokenLifespan = "900",
        }, options);

    /// <summary>
    /// Resource server of a microservice: Authorization Services enabled, so it owns resources, scopes, policies
    /// and permissions. It never logs anyone in itself; the service account is required by Keycloak for authorization.
    /// </summary>
    public Client ResourceServer(string clientId) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = $"{clientId} (resource server)",
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = false,
            DirectAccessGrantsEnabled = false,
            ServiceAccountsEnabled = true,
            Authorization = new Pulumi.Keycloak.OpenId.Inputs.ClientAuthorizationArgs
            {
                PolicyEnforcementMode = "ENFORCING",
                DecisionStrategy = "AFFIRMATIVE", // a scope is granted if any of its permissions allows it
                KeepDefaults = false,             // drop the "Default Resource / Default Policy" Keycloak creates
                AllowRemoteResourceManagement = false,
            },
        }, options);
}
