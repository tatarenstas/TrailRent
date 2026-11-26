using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TrailRent.Catalog.Api.Domain;
using TrailRent.ServiceDefaults.Security;

namespace TrailRent.Catalog.Api.Controllers;

public sealed record ProductRequest(string Name, string Category, decimal DailyPrice);

/// <summary>Endpoints and permissions from table 3.3.2.</summary>
[ApiController]
[Route("products")]
public sealed class ProductsController(ProductStore store) : ControllerBase
{
    /// <summary>admin ✓ manager ✓ user ✓ guest ✓. Only staff (products:update) see unpublished items.</summary>
    [HttpGet]
    [RequirePermission(Permissions.Products.Read)]
    public IEnumerable<Product> List()
    {
        var staff = PermissionAuthorizationHandler.GrantedPermissions(User).Contains(Permissions.Products.Update);
        return staff ? store.All() : store.All().Where(p => p.IsPublished);
    }

    /// <summary>admin ✓ only.</summary>
    [HttpPost]
    [RequirePermission(Permissions.Products.Create)]
    public ActionResult<Product> Create(ProductRequest request)
    {
        if (request.DailyPrice <= 0) return ValidationProblem("Daily price must be positive.");
        var product = store.Add(new Product(Guid.NewGuid(), request.Name, request.Category, request.DailyPrice, IsPublished: false));
        return Created($"/products/{product.Id}", product);
    }

    /// <summary>admin ✓ manager ✓.</summary>
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Products.Update)]
    public ActionResult<Product> Update(Guid id, ProductRequest request)
    {
        var product = store.Find(id);
        if (product is null) return NotFound();
        if (request.DailyPrice <= 0) return ValidationProblem("Daily price must be positive.");
        return store.Add(product with { Name = request.Name, Category = request.Category, DailyPrice = request.DailyPrice });
    }

    /// <summary>admin ✓ only.</summary>
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.Products.Delete)]
    public IActionResult Delete(Guid id) => store.Remove(id) ? NoContent() : NotFound();

    /// <summary>admin ✓ manager ✓.</summary>
    [HttpPost("{id:guid}/publish")]
    [RequirePermission(Permissions.Products.Publish)]
    public ActionResult<Product> Publish(Guid id)
    {
        var product = store.Find(id);
        return product is null ? NotFound() : store.Add(product with { IsPublished = true });
    }

    /// <summary>Part 2 — scope-based policy for the Aggregator's Client Credentials token.</summary>
    [HttpGet("summary")]
    [Authorize(Policy = "products.read")]
    public object Summary()
    {
        var all = store.All().ToList();
        return new { total = all.Count, published = all.Count(p => p.IsPublished), categories = all.Select(p => p.Category).Distinct().Count() };
    }
}
