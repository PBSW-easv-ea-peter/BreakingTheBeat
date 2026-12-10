using RabbitMQ.Client;

namespace RabbitMqMessaging.Exchanges;

// Events about releases in the music catalog, published by OutboxWorker.
public static class MusicCatalogExchange
{
    public const string Name = "btb.music-catalog";

    // Durable like the queues bound to it and the persistent messages sent through it - otherwise
    // the exchange disappears on a broker restart. Changing an existing exchange's durability
    // fails with PRECONDITION_FAILED, so an old broker needs the exchange deleted once.
    // Declaring is idempotent, so both publisher and consumer call this and start-up order does
    // not matter.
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
