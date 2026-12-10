using RabbitMQ.Client;
using RabbitMqMessaging.Exchanges;
using RabbitMqMessaging.RoutingKeys;

namespace QualityService.Infrastructure.Messaging;

public static class MusicCatalogQueueTopology
{
    public const string Name = "quality-service.music-catalog";
    public const string DeadLetterName = Name + ".dlq";

    private static readonly string[] BoundRoutingKeys =
    [
        MusicCatalogRoutingKeys.ReleaseSubmittedToQc,
        MusicCatalogRoutingKeys.ReleaseWithdrawnFromQc
    ];

    public static async Task ConfigureAsync(IChannel channel, CancellationToken cancellationToken = default)
    {
        // DLQ declaration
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
        
        // Music catalog queue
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
                exchange: MusicCatalogExchange.Name,
                routingKey: routingKey,
                cancellationToken: cancellationToken);
        }
    }
}
