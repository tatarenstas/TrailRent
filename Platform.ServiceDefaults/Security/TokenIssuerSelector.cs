using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;

namespace TrailRent.ServiceDefaults.Security;

/// <summary>
/// ForwardDefaultSelector of the <see cref="AuthSchemes.Bearer"/> policy scheme. It only peeks at the
/// unvalidated <c>iss</c> to choose a handler; the chosen handler then validates signature, issuer,
/// audience and lifetime as usual. A token that cannot be read falls back to the Auth Service handler,
/// which rejects it with 401.
/// </summary>
public static class TokenIssuerSelector
{
    public static string Select(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthSchemes.AuthService;

        var handler = new JsonWebTokenHandler();
        var token = header["Bearer ".Length..].Trim();
        if (!handler.CanReadToken(token)) return AuthSchemes.AuthService;

        string issuer;
        try
        {
            issuer = handler.ReadJsonWebToken(token).Issuer;
        }
        catch (ArgumentException)
        {
            // Three dot-separated parts that are not a JWT: let the handler reject it with 401 instead of a 500.
            return AuthSchemes.AuthService;
        }
        if (issuer == AuthSchemes.AuthServiceIssuer) return AuthSchemes.AuthService;
        if (issuer.Contains($"/realms/{AuthSchemes.KeycloakRealm}", StringComparison.Ordinal)) return AuthSchemes.Keycloak;
        return AuthSchemes.IdentityServer;
    }
}
