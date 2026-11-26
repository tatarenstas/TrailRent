using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace TrailRent.ServiceDefaults.Security;

/// <summary>
/// JWT validation for the edge components (Gateway, Aggregator) that accept a token meant for ANY TrailRent API.
/// The microservices register the same three schemes explicitly in their Program.cs with their own audience.
/// </summary>
public static class JwtValidationExtensions
{
    public static AuthenticationBuilder AddTrailRentJwtAuthentication(this IHostApplicationBuilder builder,
        string[] identityServerAudiences, string[] keycloakAudiences)
    {
        var configuration = builder.Configuration;
        var development = builder.Environment.IsDevelopment();

        var authentication = builder.Services.AddAuthentication(AuthSchemes.Bearer)
            .AddPolicyScheme(AuthSchemes.Bearer, "Auth Service / IdentityServer / Keycloak",
                options => options.ForwardDefaultSelector = TokenIssuerSelector.Select)
            .AddJwtBearer(AuthSchemes.AuthService, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = configuration["Jwt:Issuer"],
                    ValidAudience = configuration["Jwt:Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:SecretKey"] ?? "")),
                    NameClaimType = "unique_name",
                    RoleClaimType = "role",
                };
            })
            .AddJwtBearer(AuthSchemes.IdentityServer, options =>
            {
                options.Authority = configuration["IdentityServer:Authority"];
                options.RequireHttpsMetadata = !development;
                options.MapInboundClaims = false;
                options.TokenValidationParameters.ValidAudiences = identityServerAudiences;
                options.TokenValidationParameters.ValidTypes = ["at+jwt"];
            })
            .AddKeycloakJwtBearer("keycloak", AuthSchemes.KeycloakRealm, AuthSchemes.Keycloak, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters.ValidAudiences = keycloakAudiences;
                options.TokenValidationParameters.NameClaimType = "preferred_username";
                if (development) options.RequireHttpsMetadata = false;
            });

        builder.Services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new AuthorizationPolicyBuilder(AuthSchemes.Bearer).RequireAuthenticatedUser().Build());
        return authentication;
    }
}
