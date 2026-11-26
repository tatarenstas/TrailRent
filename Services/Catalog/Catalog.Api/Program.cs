using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using TrailRent.Catalog.Api.Domain;
using TrailRent.ServiceDefaults;
using TrailRent.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// ── Authentication: every token is validated LOCALLY, the identity providers are never called per request ──
builder.Services.AddAuthentication(AuthSchemes.Bearer)
    // Picks the handler by the token's issuer: Auth Service, IdentityServer or Keycloak.
    .AddPolicyScheme(AuthSchemes.Bearer, "Auth Service / IdentityServer / Keycloak",
        options => options.ForwardDefaultSelector = TokenIssuerSelector.Select)
    // Part 1 — own Auth Service: same issuer, audience and secret as Services/Auth/Auth.Api.
    .AddJwtBearer(AuthSchemes.AuthService, options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:SecretKey"] ?? "")),
            NameClaimType = "unique_name",
            RoleClaimType = "role",
        };
    })
    // Part 2 — Duende IdentityServer: signing keys come from /.well-known/openid-configuration.
    .AddJwtBearer(AuthSchemes.IdentityServer, options =>
    {
        options.Authority = builder.Configuration["IdentityServer:Authority"]; // http://localhost:5000
        options.Audience = "products_api";                                     // ApiResource name
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.MapInboundClaims = false;
        options.TokenValidationParameters.ValidTypes = ["at+jwt"];
    })
    // Part 3 — Keycloak realm DevRealmDrivers, found through Aspire service discovery ("keycloak").
    .AddKeycloakJwtBearer(serviceName: "keycloak", realm: AuthSchemes.KeycloakRealm, authenticationScheme: AuthSchemes.Keycloak, options =>
    {
        options.Audience = "products-api";
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "preferred_username";
        if (builder.Environment.IsDevelopment())
            options.RequireHttpsMetadata = false; // Keycloak runs on plain HTTP in development
    });

// ── Authorization: one policy per permission (table 3.3.2) + scope policies for IdentityServer ──
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = new AuthorizationPolicyBuilder(AuthSchemes.Bearer).RequireAuthenticatedUser().Build();
    options.AddPermissionPolicies(Permissions.Products.All);
    options.AddScopePolicy("products.read");
    options.AddScopePolicy("products.write");
});
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddSingleton<ProductStore>();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "TrailRent Products API (Catalog)", Version = "v1" });
    var authority = builder.Configuration["IdentityServer:Authority"] ?? "http://localhost:5000";
    // Swagger UI is the public "swagger" client of IdentityServer: Authorization Code + PKCE, no secret.
    c.AddSecurityDefinition("oauth2", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.OAuth2,
        Flows = new OpenApiOAuthFlows
        {
            AuthorizationCode = new OpenApiOAuthFlow
            {
                AuthorizationUrl = new Uri($"{authority}/connect/authorize"),
                TokenUrl = new Uri($"{authority}/connect/token"),
                Scopes = new Dictionary<string, string>
                {
                    ["openid"] = "OpenID", ["profile"] = "Profile",
                    ["products.read"] = "Read products", ["products.write"] = "Change products",
                },
            },
        },
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "oauth2" } }] = []
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.OAuthClientId("swagger");
        c.OAuthUsePkce();
        c.OAuthScopes("openid", "profile", "products.read", "products.write");
    });
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapDefaultEndpoints();
app.Run();

/// <summary>Exposed for WebApplicationFactory-based tests.</summary>
public partial class Program;
