using RabbitMQ.Client;

namespace RabbitMqMessaging.Exchanges;

// Events about QC's decisions on releases (return events), published by QualityService.
public static class QualityControlExchange
{
    public const string Name = "btb.quality-control";

    // Topic and durable like MusicCatalogExchange. Declaring is idempotent, so both publisher
    // and consumer call this and start-up order does not matter.
    public static async Task ConfigureAsync(IChannel channel, CancellationToken cancellationToken = default)
    {
        await channel.ExchangeDeclareAsync(
            exchange: Name,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
    }
}
