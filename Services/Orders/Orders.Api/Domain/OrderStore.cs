using System.Collections.Concurrent;

namespace TrailRent.Orders.Api.Domain;

public enum OrderStatus { Pending, Approved, Cancelled }

public sealed record Order(Guid Id, string CustomerId, string CustomerName, Guid EquipmentId, DateOnly From, DateOnly To, decimal Total, OrderStatus Status, string? ApprovedBy);

/// <summary>In-memory rental orders. Lab 09 is about access control, so persistence stays out of scope.</summary>
public sealed class OrderStore
{
    private readonly ConcurrentDictionary<Guid, Order> _orders = new();

    public OrderStore()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Add(new Order(Guid.Parse("11111111-1111-1111-1111-111111111111"), "seed-user", "alice", Guid.NewGuid(), today, today.AddDays(2), 900m, OrderStatus.Pending, null));
        Add(new Order(Guid.Parse("22222222-2222-2222-2222-222222222222"), "seed-user-2", "bob", Guid.NewGuid(), today.AddDays(5), today.AddDays(7), 1200m, OrderStatus.Pending, null));
    }

    public IEnumerable<Order> All() => _orders.Values.OrderBy(o => o.From);

    public Order? Find(Guid id) => _orders.GetValueOrDefault(id);

    public Order Add(Order order) => _orders[order.Id] = order;

    public bool Remove(Guid id) => _orders.TryRemove(id, out _);
}
