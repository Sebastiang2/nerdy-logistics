using System.Data;
using System.Diagnostics;
using System.Text;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using NerdyLogistics.BuildingBlocks.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace NerdyLogistics.BuildingBlocks.Messaging;

public interface IEventHandler<T> where T : IEventPayload
{
    /// <summary>Makes the business change inside the given transaction. The consumer commits it.</summary>
    Task HandleAsync(EventEnvelope<T> message, MySqlTransaction transaction, CancellationToken ct);
}

public sealed record Subscription<T>(string Queue) where T : IEventPayload;

/// <summary>
/// Commits the inbox record and the business change together, then acknowledges.
/// Contract violations are dead-lettered at once. Other failures are retried a bounded number of times first.
/// </summary>
public sealed class EventConsumer<T>(
    RabbitConnection rabbit,
    MySqlDataSource dataSource,
    IEventHandler<T> handler,
    Subscription<T> subscription,
    IOptions<MessagingOptions> options,
    ServiceInfo service,
    ILogger<EventConsumer<T>> logger) : BackgroundService where T : IEventPayload
{
    public const string AttemptHeader = "x-attempt";
    public const string ErrorHeader = "x-error";
    private const ushort Prefetch = 10;
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeUntilClosedAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Consumer {Queue} interrupted, retrying: {Error}", subscription.Queue, ex.Message);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    private async Task ConsumeUntilClosedAsync(CancellationToken ct)
    {
        await using var channel = await rabbit.CreateChannelAsync(ct);
        await Topology.DeclareConsumerAsync(channel, subscription.Queue, T.EventType, options.Value.RetryDelayMs, ct);
        await channel.BasicQosAsync(0, Prefetch, global: false, ct);

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, args) =>
        {
            closed.TrySetException(new InvalidOperationException($"Channel closed: {args.ReplyText}"));
            return Task.CompletedTask;
        };

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, ct);
        // The broker cancels consumers when a queue is deleted. Reconnecting declares it again.
        consumer.UnregisteredAsync += (_, _) =>
        {
            closed.TrySetException(new InvalidOperationException("Consumer was cancelled by the broker"));
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(subscription.Queue, autoAck: false, consumer, ct);
        logger.LogInformation("Consuming {Queue}", subscription.Queue);
        await closed.Task.WaitAsync(ct);
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        var headers = delivery.BasicProperties.Headers;
        var attempt = headers?.TryGetValue(AttemptHeader, out var value) == true && value is int count ? count : 1;
        var traceParent = headers?.TryGetValue(Telemetry.TraceParentHeader, out var raw) == true && raw is byte[] bytes
            ? Encoding.UTF8.GetString(bytes) : null;

        using var activity = Telemetry.Start($"process {subscription.Queue}", ActivityKind.Consumer, traceParent);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.message.id", delivery.BasicProperties.MessageId);
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["Service"] = service.Name,
            ["Queue"] = subscription.Queue,
            ["EventId"] = delivery.BasicProperties.MessageId,
            ["CorrelationId"] = delivery.BasicProperties.CorrelationId,
            ["Attempt"] = attempt,
        });

        string target, error;
        try
        {
            var message = EventSerializer.Deserialize<T>(delivery.Body.Span);
            var outcome = await ProcessAsync(message, ct) ? "processed" : "duplicate";
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
            logger.LogInformation("{EventType} {Outcome}", T.EventType, outcome);
            return;
        }
        catch (Exception) when (ct.IsCancellationRequested || !channel.IsOpen)
        {
            return; // Not acknowledged, so the broker delivers it again. The inbox absorbs any repeat.
        }
        catch (InvalidEventException ex)
        {
            (target, error) = (Topology.DeadQueue(subscription.Queue), ex.Message);
            logger.LogError(ex, "{EventType} dead-lettered: contract violation", T.EventType);
        }
        catch (Exception ex) when (attempt >= options.Value.MaxAttempts)
        {
            (target, error) = (Topology.DeadQueue(subscription.Queue), ex.GetType().Name);
            logger.LogError(ex, "{EventType} dead-lettered after {Attempt} attempts", T.EventType, attempt);
        }
        catch (Exception ex)
        {
            (target, error) = (Topology.RetryQueue(subscription.Queue), ex.GetType().Name);
            attempt++;
            logger.LogWarning(ex, "{EventType} failed, will retry", T.EventType);
        }

        activity?.SetStatus(ActivityStatusCode.Error, error);
        await MoveAsync(channel, delivery, target, attempt, error, traceParent, ct);
    }

    /// <returns>False when this event was already processed.</returns>
    private async Task<bool> ProcessAsync(EventEnvelope<T> message, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var isNew = await connection.ExecuteAsync(
            "INSERT IGNORE INTO inbox (consumer, event_id, event_type) VALUES (@Queue, @EventId, @EventType)",
            new { subscription.Queue, message.EventId, message.EventType }, transaction) == 1;
        if (!isNew) return false;

        await handler.HandleAsync(message, transaction, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>Copies the message to another queue and waits for the confirm before removing the original.</summary>
    private async Task MoveAsync(
        IChannel channel, BasicDeliverEventArgs delivery, string target, int attempt, string error, string? traceParent, CancellationToken ct)
    {
        var properties = new BasicProperties
        {
            ContentType = delivery.BasicProperties.ContentType,
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = delivery.BasicProperties.MessageId,
            CorrelationId = delivery.BasicProperties.CorrelationId,
            Type = delivery.BasicProperties.Type,
            Headers = new Dictionary<string, object?>
            {
                [AttemptHeader] = attempt,
                [ErrorHeader] = error,
                [Telemetry.TraceParentHeader] = traceParent,
            },
        };
        try
        {
            await channel.BasicPublishAsync("", target, mandatory: true, properties, delivery.Body, ct);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
        }
        catch (Exception ex) when (channel.IsOpen && !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Could not move message to {Target}, returning it to the queue", target);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, ct);
        }
    }
}
