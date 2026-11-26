using TrailRent.ServiceDefaults;
using TrailRent.ServiceDefaults.Security;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// The Gateway is the single entry point. It validates the JWT (any of the three issuers) BEFORE proxying,
// so anonymous traffic never reaches the services. Services still validate the token themselves (defence in depth).
builder.AddTrailRentJwtAuthentication(
    identityServerAudiences: ["orders_api", "products_api", "payments_api"],
    keycloakAudiences: ["orders-api", "products-api", "payments-api"]);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(context =>
    {
        // The Authorization header is forwarded unchanged (YARP default), so every service can check permissions.
        // Variant A on top of it: the Gateway adds the validated user id; a client-supplied value is never trusted.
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
