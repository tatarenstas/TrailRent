using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using TrailRent.Catalog.Api.Data;
using TrailRent.EventBus;

namespace TrailRent.Catalog.Api.Controllers;

public sealed record ProductDto(int Id, string Name, string Category, decimal DailyPrice, int Stock);
public sealed record SaveProductRequest(string Name, string Category, decimal DailyPrice, int Stock);

[ApiController]
[Route("api/products")]
public sealed class ProductsController(
    CatalogDbContext db, IDistributedCache cache, IEventPublisher events, ILogger<ProductsController> logger) : ControllerBase
{
    private const string ListCacheKey = "catalog:products:all";
    private static readonly DistributedCacheEntryOptions CacheOptions = new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) };

    [HttpGet]
    public async Task<IReadOnlyList<ProductDto>> GetAll(CancellationToken ct)
    {
        var cached = await TryGetCachedAsync(ct);
        if (cached is not null) return cached;

        var products = await db.Products.AsNoTracking().OrderBy(p => p.Id)
            .Select(p => new ProductDto(p.Id, p.Name, p.Category, p.DailyPrice, p.Stock)).ToListAsync(ct);
        await TrySetCachedAsync(products, ct);
        logger.LogInformation("Returned {Count} products from SQL Server (host {Host})", products.Count, Environment.MachineName);
        return products;
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductDto>> GetById(int id, CancellationToken ct)
    {
        var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return p is null ? NotFound() : new ProductDto(p.Id, p.Name, p.Category, p.DailyPrice, p.Stock);
    }

    [HttpPost]
    public async Task<ActionResult<ProductDto>> Create(SaveProductRequest request, CancellationToken ct)
    {
        var product = new Product { Name = request.Name, Category = request.Category, DailyPrice = request.DailyPrice, Stock = request.Stock };
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync(ListCacheKey, ct);
        return CreatedAtAction(nameof(GetById), new { id = product.Id },
            new ProductDto(product.Id, product.Name, product.Category, product.DailyPrice, product.Stock));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SaveProductRequest request, CancellationToken ct)
    {
        var product = await db.Products.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (product is null) return NotFound();
        product.Name = request.Name;
        product.Category = request.Category;
        product.DailyPrice = request.DailyPrice;
        product.Stock = request.Stock;
        await db.SaveChangesAsync(ct); // the event leaves the service only after the change is committed
        await cache.RemoveAsync(ListCacheKey, ct);
        await events.PublishAsync(new ProductUpdatedIntegrationEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, product.Id, product.Name, product.DailyPrice),
            ProductUpdatedIntegrationEvent.RoutingKey, ct);
        return NoContent();
    }

    // The cache is an optimisation: if Redis is down the request still goes to SQL Server.
    private async Task<IReadOnlyList<ProductDto>?> TryGetCachedAsync(CancellationToken ct)
    {
        try
        {
            var json = await cache.GetStringAsync(ListCacheKey, ct);
            return json is null ? null : JsonSerializer.Deserialize<List<ProductDto>>(json);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Cache read failed: {Error}", ex.Message);
            return null;
        }
    }

    private async Task TrySetCachedAsync(IReadOnlyList<ProductDto> products, CancellationToken ct)
    {
        try { await cache.SetStringAsync(ListCacheKey, JsonSerializer.Serialize(products), CacheOptions, ct); }
        catch (Exception ex) { logger.LogWarning("Cache write failed: {Error}", ex.Message); }
    }
}
