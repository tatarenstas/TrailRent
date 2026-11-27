using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TrailRent.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// Logical names: resolved by service discovery (Aspire) or Kubernetes DNS (Service name = host name).
builder.Services.AddHttpClient("catalog-api", c => c.BaseAddress = new Uri("http://catalog-api"));
builder.Services.AddHttpClient("orders-api", c => c.BaseAddress = new Uri("http://orders-api"));
builder.Services.AddHttpClient("reviews-api", c => c.BaseAddress = new Uri("http://reviews-api"));

var app = builder.Build();

// GET /api/aggregate/products/{id}: product (critical) + reviews and orders (optional, degrade to empty).
app.MapGet("/api/aggregate/products/{id:int}", async (int id, IHttpClientFactory clients, ILogger<Program> logger, CancellationToken ct) =>
{
    var productResponse = await clients.CreateClient("catalog-api").GetAsync($"/api/products/{id}", ct);
    if (productResponse.StatusCode == System.Net.HttpStatusCode.NotFound) return Results.NotFound();
    productResponse.EnsureSuccessStatusCode();
    var product = await productResponse.Content.ReadFromJsonAsync<JsonObject>(ct);

    var reviewsTask = TryGetArrayAsync(clients.CreateClient("reviews-api"), $"/api/reviews?productId={id}", logger, ct);
    var ordersTask = TryGetArrayAsync(clients.CreateClient("orders-api"), $"/api/orders?productId={id}", logger, ct);
    var reviews = await reviewsTask;
    var orders = await ordersTask;

    var ratings = reviews?.Select(r => r?["rating"]?.GetValue<int>() ?? 0).Where(r => r > 0).ToList() ?? [];
    return Results.Ok(new
    {
        product,
        averageRating = ratings.Count == 0 ? (double?)null : Math.Round(ratings.Average(), 2),
        reviews = reviews ?? [],
        ordersCount = orders?.Count,
        degraded = reviews is null || orders is null,
    });
});

app.MapDefaultEndpoints();
app.Run();

static async Task<JsonArray?> TryGetArrayAsync(HttpClient client, string path, ILogger logger, CancellationToken ct)
{
    try
    {
        return await client.GetFromJsonAsync<JsonArray>(path, ct);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Polly.Timeout.TimeoutRejectedException)
    {
        logger.LogWarning("{Path} unavailable, returning partial result: {Error}", path, ex.Message);
        return null;
    }
}
