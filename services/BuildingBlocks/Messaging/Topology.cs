using RabbitMQ.Client;

namespace NerdyLogistics.BuildingBlocks.Messaging;

/// <summary>
/// One topic exchange, routed by event type. Each consumer owns three durable quorum queues:
///   NAME        live messages
///   NAME.retry  holds a failed message for the retry delay, then returns it to NAME
///   NAME.dead   messages that need a person to look at them
/// </summary>
public static class Topology
{
    public const string Exchange = "logistics.events";

    public static string RetryQueue(string queue) => $"{queue}.retry";
    public static string DeadQueue(string queue) => $"{queue}.dead";

    public static Task DeclareExchangeAsync(IChannel channel, CancellationToken ct) =>
        channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);

    public static async Task DeclareConsumerAsync(IChannel channel, string queue, string eventType, int retryDelayMs, CancellationToken ct)
    {
        await DeclareExchangeAsync(channel, ct);
        await DeclareQueueAsync(channel, DeadQueue(queue), [], ct);

        var retry = DeadLetterTo(queue);
        retry["x-message-ttl"] = retryDelayMs;
        await DeclareQueueAsync(channel, RetryQueue(queue), retry, ct);

        // Normal failures go through the retry queue. The delivery limit catches messages that
        // crash the consumer before it can decide what to do with them.
        var main = DeadLetterTo(DeadQueue(queue));
        main["x-delivery-limit"] = 20;
        await DeclareQueueAsync(channel, queue, main, ct);
        await channel.QueueBindAsync(queue, Exchange, eventType, cancellationToken: ct);
    }

    private static Dictionary<string, object?> DeadLetterTo(string queue) => new()
    {
        ["x-dead-letter-exchange"] = "",
        ["x-dead-letter-routing-key"] = queue,
        // At-least-once needs reject-publish. The default strategy can lose messages between queues.
        ["x-dead-letter-strategy"] = "at-least-once",
        ["x-overflow"] = "reject-publish",
    };

    private static Task DeclareQueueAsync(IChannel channel, string queue, Dictionary<string, object?> arguments, CancellationToken ct)
    {
        arguments["x-queue-type"] = "quorum";
        return channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: ct);
    }
}
