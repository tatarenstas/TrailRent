namespace TrailRent.EventBus;

/// <summary>Base of every integration event: immutable id and time, used for idempotency and tracing.</summary>
public abstract record IntegrationEvent(Guid EventId, DateTimeOffset OccurredAt);

/// <summary>Catalog → Orders/Reviews: a product's name or price changed.</summary>
public sealed record ProductUpdatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, int ProductId, string Name, decimal DailyPrice)
    : IntegrationEvent(EventId, OccurredAt)
{
    public const string RoutingKey = "catalog.product.updated";
}
