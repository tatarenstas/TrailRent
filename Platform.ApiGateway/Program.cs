using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using TrailRent.ServiceDefaults;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// JWT from Lab 09 (Auth Service, HS256). The signing key comes from configuration Jwt:SecretKey:
// an Aspire secret parameter locally, the Kubernetes Secret "gateway-secrets" (env Jwt__SecretKey) in the cluster.
var jwt = builder.Configuration.GetSection("Jwt");
var secretKey = jwt["SecretKey"];
if (string.IsNullOrWhiteSpace(secretKey) || Encoding.UTF8.GetByteCount(secretKey) < 32)
    throw new InvalidOperationException("Jwt:SecretKey must be set (at least 32 bytes) — see deploy/k8s/README.md.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt["Issuer"],
            ValidAudience = jwt["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
            NameClaimType = "unique_name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization();

// Cluster addresses are logical names (http://catalog-api, ...). The service-discovery resolver turns them into
// real endpoints from services:<name>:http:0 — Aspire env vars locally, the "gateway-config" ConfigMap in Kubernetes.
// The Gateway code is the same in both environments.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(context =>
    {
        // Never trust a client-supplied user id; add the validated one.
        context.AddRequestHeaderRemove("X-User-Id");
        context.AddRequestTransform(transform =>
        {
            var userId = transform.HttpContext.User.FindFirst("sub")?.Value;
            if (!string.IsNullOrEmpty(userId)) transform.ProxyRequest.Headers.TryAddWithoutValidation("X-User-Id", userId);
            return ValueTask.CompletedTask;
        });
    });

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapReverseProxy();
app.MapDefaultEndpoints();
app.Run();
