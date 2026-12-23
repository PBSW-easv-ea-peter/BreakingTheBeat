using RabbitMQ.Client;
using RabbitMqMessaging.Exchanges;
using RabbitMqMessaging.RoutingKeys;

namespace Gateway.Infrastructure.Messaging;

// Gateway's queue for QC's return events (#20). Same shape as QualityService's MusicCatalogQueueTopology.
public static class QualityControlQueueTopology
{
    public const string Name = "gateway.quality-control";
    public const string DeadLetterName = Name + ".dlq";

    private static readonly string[] BoundRoutingKeys =
    [
        QualityControlRoutingKeys.ReleaseApproved,
        QualityControlRoutingKeys.ReleaseReturnedForFixes
    ];

    public static async Task ConfigureAsync(IChannel channel, CancellationToken cancellationToken = default)
    {
        await channel.QueueDeclareAsync(
            queue: DeadLetterName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        Dictionary<string, object?> queueArguments = new()
        {
            ["x-dead-letter-exchange"] = string.Empty,
            ["x-dead-letter-routing-key"] = DeadLetterName
        };

        await channel.QueueDeclareAsync(
            queue: Name,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: queueArguments,
            cancellationToken: cancellationToken);

        foreach (string routingKey in BoundRoutingKeys)
        {
            await channel.QueueBindAsync(
                queue: Name,
                exchange: QualityControlExchange.Name,
                routingKey: routingKey,
                cancellationToken: cancellationToken);
        }
    }
}
