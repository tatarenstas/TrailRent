using Microsoft.AspNetCore.Mvc;
using TrailRent.Orders.Api.Data;

namespace TrailRent.Orders.Api.Controllers;

public sealed record CreateOrderRequest(int ProductId, string Customer, int Days);
public sealed record CatalogProduct(int Id, string Name, decimal DailyPrice, int Stock);

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(OrderRepository orders, CatalogClient catalog) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<Order>> List([FromQuery] int? productId, CancellationToken ct) => orders.ListAsync(productId, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<Order>> Get(Guid id, CancellationToken ct) =>
        await orders.GetAsync(id, ct) is { } order ? order : NotFound();

    [HttpPost]
    public async Task<ActionResult<Order>> Create(CreateOrderRequest request, CancellationToken ct)
    {
        if (request.Days is < 1 or > 60) return ValidationProblem("Days must be between 1 and 60.");
        if (string.IsNullOrWhiteSpace(request.Customer)) return ValidationProblem("Customer is required.");

        // Service-to-service call by name: http://catalog-api (Aspire service discovery / Kubernetes DNS).
        var product = await catalog.GetProductAsync(request.ProductId, ct);
        if (product is null) return NotFound(new { error = $"Product {request.ProductId} not found in catalog-api" });

        var order = new Order(Guid.NewGuid(), product.Id, product.Name, request.Customer.Trim(), request.Days,
            product.DailyPrice * request.Days, DateTime.UtcNow);
        await orders.AddAsync(order, ct);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
    }
}

public sealed class CatalogClient(HttpClient http)
{
    public async Task<CatalogProduct?> GetProductAsync(int id, CancellationToken ct)
    {
        var response = await http.GetAsync($"/api/products/{id}", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CatalogProduct>(ct);
    }
}
