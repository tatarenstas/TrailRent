namespace TrailRent.ServiceDefaults.Security;

/// <summary>
/// Three token issuers protect the platform. Each microservice registers a JWT bearer handler per issuer
/// and a policy scheme that forwards the request to the right handler by the token's <c>iss</c> claim.
/// </summary>
public static class AuthSchemes
{
    /// <summary>Policy scheme that selects one of the issuer-specific schemes below.</summary>
    public const string Bearer = "TrailRentBearer";

    /// <summary>Part 1 — own Auth Service (ASP.NET Identity, HMAC-SHA256 tokens).</summary>
    public const string AuthService = "AuthService";

    /// <summary><c>iss</c> of tokens created by Services/Auth/Auth.Api.</summary>
    public const string AuthServiceIssuer = "trailrent-auth";

    /// <summary>Part 2 — Duende IdentityServer (OAuth 2.0 / OIDC, keys from the discovery document).</summary>
    public const string IdentityServer = "IdentityServer";

    /// <summary>Part 3 — Keycloak realm DevRealmDrivers provisioned by Pulumi.</summary>
    public const string Keycloak = "Keycloak";

    public const string KeycloakRealm = "DevRealmDrivers";
}
