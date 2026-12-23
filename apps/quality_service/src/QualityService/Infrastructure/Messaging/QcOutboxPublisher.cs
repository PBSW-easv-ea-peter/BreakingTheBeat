using System.Text.Json;
using MusicQualityControl.Domain.Reviews;
using MusicQualityControl.Features.Reviews;
using RabbitMQ.Client;
using RabbitMqMessaging.Connections;
using RabbitMqMessaging.Events;
using RabbitMqMessaging.Exchanges;
using RabbitMqMessaging.RoutingKeys;

namespace QualityService.Infrastructure.Messaging;

// Publishes QC's return events from the outbox embedded in each release document (decision 5).
// Publish first, then $pull. If the service dies in between, the event is published again
// (at least once), and MusicCatalog ignores the duplicate on Revision (ADR 0004).
public sealed partial class QcOutboxPublisher : BackgroundService
{
    private const int BatchSize = 20;
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(2);

    private static readonly CreateChannelOptions ConfirmedChannelOptions = new(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SharedConnection _sharedConnection;
    private readonly ILogger<QcOutboxPublisher> _logger;

    public QcOutboxPublisher(IServiceScopeFactory scopeFactory, SharedConnection sharedConnection, ILogger<QcOutboxPublisher> logger)
    {
        _scopeFactory = scopeFactory;
        _sharedConnection = sharedConnection;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Mongo or RabbitMQ down: the events stay in the outbox until the next poll.
                LogPollFailed(_logger, ex);
            }

            try
            {
                await Task.Delay(PollingInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task PublishPendingAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReleaseReviewRepository>();

        List<ReleaseReview> releases = await repository.GetWithPendingOutboxAsync(BatchSize, cancellationToken);
        if (releases.Count == 0)
            return;

        IConnection connection = await _sharedConnection.GetAsync(cancellationToken);
        await using IChannel channel = await connection.CreateChannelAsync(ConfirmedChannelOptions, cancellationToken);
        await QualityControlExchange.ConfigureAsync(channel, cancellationToken);

        foreach (ReleaseReview release in releases)
        {
            foreach (OutboxEntry entry in release.Outbox)
            {
                await PublishAsync(channel, release.Id, entry, cancellationToken);
                await repository.RemoveOutboxEntryAsync(release.Id, entry.EventId, cancellationToken);
                LogPublished(_logger, entry.Type, release.Id, entry.Revision, entry.EventId);
            }
        }
    }

    private static async Task PublishAsync(IChannel channel, Guid releaseId, OutboxEntry entry, CancellationToken cancellationToken)
    {
        (string routingKey, IntegrationEvent integrationEvent) = entry.Type switch
        {
            OutboxTypes.ReleaseApproved => (QualityControlRoutingKeys.ReleaseApproved, (IntegrationEvent)new ReleaseApprovedEvent
            {
                EventId = entry.EventId,
                ReleaseId = releaseId,
                Revision = entry.Revision,
                OccurredAtUtc = entry.At
            }),
            OutboxTypes.ReleaseReturnedForFixes => (QualityControlRoutingKeys.ReleaseReturnedForFixes, new ReleaseReturnedForFixesEvent
            {
                EventId = entry.EventId,
                ReleaseId = releaseId,
                Revision = entry.Revision,
                OccurredAtUtc = entry.At
            }),
            _ => throw new InvalidOperationException($"Unknown outbox type '{entry.Type}'.")
        };

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(integrationEvent, integrationEvent.GetType());

        BasicProperties properties = new()
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = entry.EventId.ToString(),
            Type = integrationEvent.GetType().Name
        };

        // With publisher confirms this only returns when the broker has the message.
        await channel.BasicPublishAsync(
            exchange: QualityControlExchange.Name,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Published {EventType} for release {ReleaseId} revision {Revision} (event {OutboxEventId})")]
    private static partial void LogPublished(ILogger logger, string eventType, Guid releaseId, int revision, Guid outboxEventId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing QC outbox failed. Retrying at next poll")]
    private static partial void LogPollFailed(ILogger logger, Exception exception);
}
