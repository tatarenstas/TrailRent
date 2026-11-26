using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TrailRent.Orders.Api.Domain;
using TrailRent.ServiceDefaults.Security;

namespace TrailRent.Orders.Api.Controllers;

public sealed record CreateOrderRequest(Guid EquipmentId, DateOnly From, DateOnly To, decimal Total);
public sealed record UpdateOrderRequest(DateOnly From, DateOnly To, decimal Total);

/// <summary>Endpoints and permissions from table 3.3.1. Each permission is checked locally from the JWT.</summary>
[ApiController]
[Route("orders")]
public sealed class OrdersController(OrderStore store) : ControllerBase
{
    /// <summary>admin ✓ manager ✓ user ✓ guest ✗. A user sees only own orders (sub claim).</summary>
    [HttpGet]
    [RequirePermission(Permissions.Orders.Read)]
    public IEnumerable<Order> List()
    {
        var all = store.All();
        return SeesAllOrders() ? all : all.Where(o => o.CustomerId == UserId);
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.Orders.Read)]
    public ActionResult<Order> Get(Guid id)
    {
        var order = store.Find(id);
        if (order is null) return NotFound();
        return SeesAllOrders() || order.CustomerId == UserId ? order : Forbid();
    }

    /// <summary>admin ✓ manager ✗ user ✓ guest ✗. The customer is always taken from the token.</summary>
    [HttpPost]
    [RequirePermission(Permissions.Orders.Create)]
    public ActionResult<Order> Create(CreateOrderRequest request)
    {
        if (UserId is null) return BadRequest(new ProblemDetails { Detail = "Orders are created on behalf of a user; service tokens have no sub." });
        if (request.To < request.From) return ValidationProblem("Rental end must not be before its start.");

        var order = store.Add(new Order(Guid.NewGuid(), UserId, UserName, request.EquipmentId, request.From, request.To, request.Total, OrderStatus.Pending, null));
        return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
    }

    /// <summary>admin ✓ manager ✓ user ✗ guest ✗.</summary>
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Orders.Update)]
    public ActionResult<Order> Update(Guid id, UpdateOrderRequest request)
    {
        var order = store.Find(id);
        if (order is null) return NotFound();
        if (request.To < request.From) return ValidationProblem("Rental end must not be before its start.");
        return store.Add(order with { From = request.From, To = request.To, Total = request.Total });
    }

    /// <summary>admin ✓ only.</summary>
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.Orders.Delete)]
    public IActionResult Delete(Guid id) => store.Remove(id) ? NoContent() : NotFound();

    /// <summary>admin ✓ manager ✓ user ✗ guest ✗.</summary>
    [HttpPost("{id:guid}/approve")]
    [RequirePermission(Permissions.Orders.Approve)]
    public ActionResult<Order> Approve(Guid id)
    {
        var order = store.Find(id);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Pending) return Conflict(new ProblemDetails { Detail = $"Order is already {order.Status}." });
        return store.Add(order with { Status = OrderStatus.Approved, ApprovedBy = UserName });
    }

    /// <summary>
    /// Part 2 — scope-based policy: only IdentityServer tokens with scope "orders.read" (e.g. the Aggregator's
    /// Client Credentials token). Returns aggregated numbers, no personal data, so no user context is required.
    /// </summary>
    [HttpGet("summary")]
    [Authorize(Policy = "orders.read")]
    public object Summary()
    {
        var all = store.All().ToList();
        return new
        {
            total = all.Count,
            pending = all.Count(o => o.Status == OrderStatus.Pending),
            approved = all.Count(o => o.Status == OrderStatus.Approved),
            revenue = all.Where(o => o.Status == OrderStatus.Approved).Sum(o => o.Total),
            caller = User.FindFirst("client_id")?.Value,
        };
    }

    private string? UserId => User.FindFirst("sub")?.Value;

    private string UserName => User.FindFirst("preferred_username")?.Value ?? User.FindFirst("unique_name")?.Value ?? User.FindFirst("name")?.Value ?? UserId ?? "unknown";

    /// <summary>Staff (update permission) and service tokens without a user see every order.</summary>
    private bool SeesAllOrders() =>
        UserId is null || PermissionAuthorizationHandler.GrantedPermissions(User).Contains(Permissions.Orders.Update);
}
