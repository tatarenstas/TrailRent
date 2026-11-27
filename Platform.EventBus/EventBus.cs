using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TrailRent.EventBus;

public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent @event, string routingKey, CancellationToken ct = default) where TEvent : IntegrationEvent;
}

/// <summary>
/// One lazily created RabbitMQ connection per process. It is opened on first use and re-opened after a failure,
/// so a pod can start (liveness OK) while the broker is still coming up; readiness reports the broker state.
/// </summary>
public sealed class RabbitMqConnection(string connectionString, ILogger<RabbitMqConnection> logger) : IDisposable
{
    public const string Exchange = "trailrent.events";
    private readonly object _gate = new();
    private IConnection? _connection;

    public IConnection Get()
    {
        lock (_gate)
        {
            if (_connection is { IsOpen: true }) return _connection;
            _connection?.Dispose();
            var factory = new ConnectionFactory { Uri = new Uri(connectionString), DispatchConsumersAsync = true, AutomaticRecoveryEnabled = true };
            _connection = factory.CreateConnection("trailrent");
            using var channel = _connection.CreateModel();
            channel.ExchangeDeclare(Exchange, ExchangeType.Topic, durable: true);
            logger.LogInformation("Connected to RabbitMQ {Host}", factory.HostName);
            return _connection;
        }
    }

    public void Dispose() => _connection?.Dispose();
}

internal sealed class RabbitMqEventPublisher(RabbitMqConnection connection, ILogger<RabbitMqEventPublisher> logger) : IEventPublisher
{
    private static readonly ActivitySource Source = new("TrailRent.EventBus");

    public Task PublishAsync<TEvent>(TEvent @event, string routingKey, CancellationToken ct = default) where TEvent : IntegrationEvent
    {
        using var activity = Source.StartActivity($"publish {routingKey}", ActivityKind.Producer);
        using var channel = connection.Get().CreateModel();
        var props = channel.CreateBasicProperties();
        props.Persistent = true;
        props.MessageId = @event.EventId.ToString();
        props.Type = typeof(TEvent).Name;
        props.ContentType = "application/json";
        var body = JsonSerializer.SerializeToUtf8Bytes(@event);
        channel.BasicPublish(RabbitMqConnection.Exchange, routingKey, props, body);
        logger.LogInformation("Published {EventType} {EventId}", props.Type, @event.EventId);
        return Task.CompletedTask;
    }
}

/// <summary>Used when no "messaging" connection string is configured (e.g. the manual Kubernetes deployment).</summary>
internal sealed class NoOpEventPublisher(ILogger<NoOpEventPublisher> logger) : IEventPublisher
{
    public Task PublishAsync<TEvent>(TEvent @event, string routingKey, CancellationToken ct = default) where TEvent : IntegrationEvent
    {
        logger.LogInformation("RabbitMQ is not configured, {EventType} {EventId} is not published", typeof(TEvent).Name, @event.EventId);
        return Task.CompletedTask;
    }
}

internal sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            return Task.FromResult(connection.Get().IsOpen ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("connection closed"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("RabbitMQ unavailable", ex));
        }
    }
}

/// <summary>
/// Durable queue bound to <see cref="RabbitMqConnection.Exchange"/>; manual ack after the handler succeeds,
/// nack without requeue for messages that cannot be deserialized. Reconnects every 5 s while the broker is down.
/// </summary>
public abstract class RabbitMqConsumer<TEvent>(RabbitMqConnection connection, ILogger logger, string queue, string routingKey)
    : BackgroundService where TEvent : IntegrationEvent
{
    protected abstract Task HandleAsync(TEvent @event, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var channel = connection.Get().CreateModel();
                channel.QueueDeclare(queue, durable: true, exclusive: false, autoDelete: false);
                channel.QueueBind(queue, RabbitMqConnection.Exchange, routingKey);
                channel.BasicQos(0, 10, false);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.Received += async (_, delivery) =>
                {
                    TEvent? @event;
                    try { @event = JsonSerializer.Deserialize<TEvent>(Encoding.UTF8.GetString(delivery.Body.Span)); }
                    catch (JsonException) { @event = null; }
                    if (@event is null)
                    {
                        channel.BasicNack(delivery.DeliveryTag, false, requeue: false);
                        return;
                    }
                    try
                    {
                        await HandleAsync(@event, stoppingToken);
                        channel.BasicAck(delivery.DeliveryTag, false);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Handling {EventId} failed", @event.EventId);
                        channel.BasicNack(delivery.DeliveryTag, false, requeue: true);
                    }
                };
                channel.BasicConsume(queue, autoAck: false, consumer);
                logger.LogInformation("Consuming {Queue} ({RoutingKey})", queue, routingKey);
                while (channel.IsOpen && !stoppingToken.IsCancellationRequested)
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogWarning("RabbitMQ consumer for {Queue} is waiting for the broker: {Error}", queue, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

public static class EventBusExtensions
{
    /// <summary>
    /// Registers RabbitMQ when ConnectionStrings:{name} exists (Aspire / aspirate), otherwise a no-op publisher.
    /// Returns true when RabbitMQ is configured, so the caller can register consumers.
    /// </summary>
    public static bool AddEventBus(this IHostApplicationBuilder builder, string connectionName = "messaging")
    {
        var connectionString = builder.Configuration.GetConnectionString(connectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            builder.Services.AddSingleton<IEventPublisher, NoOpEventPublisher>();
            return false;
        }

        builder.Services.AddSingleton(sp => new RabbitMqConnection(connectionString, sp.GetRequiredService<ILogger<RabbitMqConnection>>()));
        builder.Services.AddSingleton<IEventPublisher, RabbitMqEventPublisher>();
        builder.Services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq", HealthStatus.Unhealthy, ["ready"]);
        return true;
    }
}
