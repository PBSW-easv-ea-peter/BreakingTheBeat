using System.Text.Encodings.Web;
using System.Text.Json;
using OutboxWorker.Infrastructure.Interfaces;
using RabbitMQ.Client;
using RabbitMqMessaging.Connections;
using RabbitMqMessaging.Events;
using RabbitMqMessaging.Exchanges;
using RabbitMqMessaging.RoutingKeys;

namespace OutboxWorker.Infrastructure.Messaging;

public class RabbitMqMessagingService : IMessaging
{
    private static readonly CreateChannelOptions ConfirmedChannelOptions = new(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true);

    private static readonly JsonSerializerOptions EventSerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly SharedConnection _sharedConnection;

    public RabbitMqMessagingService(SharedConnection sharedConnection)
    {
        _sharedConnection = sharedConnection;
    }

    public Task PublishReleaseSubmittedToQcAsync(ReleaseSubmittedToQcEvent releaseSubmittedToQc, CancellationToken cancellationToken)
    {
        return PublishAsync(MusicCatalogRoutingKeys.ReleaseSubmittedToQc, releaseSubmittedToQc, cancellationToken);
    }

    public Task PublishReleaseWithdrawnFromQcAsync(ReleaseWithdrawnFromQcEvent releaseWithdrawnFromQc, CancellationToken cancellationToken)
    {
        return PublishAsync(MusicCatalogRoutingKeys.ReleaseWithdrawnFromQc, releaseWithdrawnFromQc, cancellationToken);
    }
    
    private async Task PublishAsync<TEvent>(
        string routingKey,
        TEvent integrationEvent,
        CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
    {
        IConnection connection = await _sharedConnection.GetAsync(cancellationToken);
        await using IChannel channel = await connection.CreateChannelAsync(ConfirmedChannelOptions, cancellationToken);
        
        await MusicCatalogExchange.ConfigureAsync(channel, cancellationToken);

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(integrationEvent, EventSerializerOptions);
        BasicProperties properties = new()
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = integrationEvent.EventId.ToString(),
            Type = typeof(TEvent).Name
        };

        await channel.BasicPublishAsync(
            exchange: MusicCatalogExchange.Name,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
