using System.Net.Http.Json;
using System.Text.Json;
using Duende.AccessTokenManagement;
using TrailRent.ServiceDefaults;
using TrailRent.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// Incoming requests: the user (any of the three issuers) must be authenticated; the Gateway already checked it.
builder.AddTrailRentJwtAuthentication(
    identityServerAudiences: ["orders_api", "products_api"],
    keycloakAudiences: ["orders-api", "products-api"]);

// Outgoing requests: OAuth 2.0 Client Credentials Flow. The Aggregator calls Orders and Products as ITSELF,
// so the token carries client_id = aggregator_service and scopes, but no "sub" (no user context).
// Duende.AccessTokenManagement caches the token and renews it shortly before expiry.
builder.Services.AddDistributedMemoryCache();
builder.Services.AddClientCredentialsTokenManagement()
    .AddClient("identityserver", client =>
    {
        client.TokenEndpoint = $"{builder.Configuration["IdentityServer:Authority"]}/connect/token";
        client.ClientId = "aggregator_service";
        client.ClientSecret = builder.Configuration["IdentityServer:ClientSecret"];
        client.Scope = "orders.read products.read";
    });

builder.Services.AddHttpClient("orders", c => c.BaseAddress = new Uri("https+http://orders-api"))
    .AddClientCredentialsTokenHandler("identityserver");
builder.Services.AddHttpClient("products", c => c.BaseAddress = new Uri("https+http://catalog-api"))
    .AddClientCredentialsTokenHandler("identityserver");

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/aggregate/dashboard", async (IHttpClientFactory http, HttpContext context, CancellationToken ct) =>
{
    var ordersTask = http.CreateClient("orders").GetFromJsonAsync<JsonElement>("/orders/summary", ct);
    var productsTask = http.CreateClient("products").GetFromJsonAsync<JsonElement>("/products/summary", ct);
    await Task.WhenAll(ordersTask, productsTask);

    return Results.Ok(new
    {
        requestedBy = context.User.FindFirst("preferred_username")?.Value ?? context.User.FindFirst("unique_name")?.Value ?? context.User.FindFirst("name")?.Value,
        orders = ordersTask.Result,
        products = productsTask.Result,
    });
}).RequireAuthorization();

// Diagnostics for the report: shows the claims of the Client Credentials token (no "sub"). Development only.
if (app.Environment.IsDevelopment())
{
    app.MapGet("/aggregate/dev/service-token", async (IClientCredentialsTokenManagementService tokens, CancellationToken ct) =>
    {
        var token = await tokens.GetAccessTokenAsync("identityserver", cancellationToken: ct);
        if (token.IsError) return Results.Problem(token.Error);
        var payload = token.AccessToken!.Split('.')[1];
        var json = System.Text.Encoding.UTF8.GetString(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.DecodeBytes(payload));
        return Results.Ok(new { token.AccessToken, claims = JsonSerializer.Deserialize<JsonElement>(json) });
    }).RequireAuthorization();
}

app.MapDefaultEndpoints();
app.Run();
