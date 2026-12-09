using System.Text.Json;
using OutboxWorker.Entities;
using OutboxWorker.Infrastructure.Interfaces;
using RabbitMqMessaging.Events;

namespace OutboxWorker.Domain;

public partial class MusicCatalogOutboxProcessor
{
    private const int BatchSize = 20;

    private const string ReleaseSubmittedToQcType = "ReleaseSubmittedToQc";
    private const string ReleaseWithdrawnFromQcType = "ReleaseWithdrawnFromQc";

    private static readonly JsonSerializerOptions PayloadSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IOutboxRepository _outboxRepository;
    private readonly IMessaging _messaging;
    private readonly ILogger<MusicCatalogOutboxProcessor> _logger;

    public MusicCatalogOutboxProcessor(IOutboxRepository outboxRepository, IMessaging messaging, ILogger<MusicCatalogOutboxProcessor> logger)
    {
        _outboxRepository = outboxRepository;
        _messaging = messaging;
        _logger = logger;
    }

    public async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<OutboxMessage> messages = await _outboxRepository.GetPendingAsync(BatchSize, cancellationToken);

        if (messages.Count == 0)
            return;

        foreach (OutboxMessage message in messages)
        {
            try
            {
                await PublishAsync(message, cancellationToken);
                message.MarkAsProcessed();
            }
            catch (Exception ex)
            {
                message.MarkAsFailed(ex.Message);
                LogPublishFailed(_logger, ex, message.Id, message.Type);
            }
        }

        await _outboxRepository.SaveChangesAsync(cancellationToken);
    }

    // An unknown type throws, so the message is marked failed instead of silently processed.
    private Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        return message.Type switch
        {
            ReleaseSubmittedToQcType => _messaging.PublishReleaseSubmittedToQcAsync(ToReleaseSubmittedToQcEvent(message), cancellationToken),
            ReleaseWithdrawnFromQcType => _messaging.PublishReleaseWithdrawnFromQcAsync(ToReleaseWithdrawnFromQcEvent(message), cancellationToken),
            _ => throw new InvalidOperationException($"Unknown outbox message type '{message.Type}'.")
        };
    }

    // The payload holds the event fields. EventId and OccurredOnUtc come from the outbox row, so a
    // retried message is published with the same EventId and the consumer can spot the duplicate.
    private static ReleaseSubmittedToQcEvent ToReleaseSubmittedToQcEvent(OutboxMessage message)
    {
        ReleaseSubmittedToQcEvent payload = DeserializePayload<ReleaseSubmittedToQcEvent>(message);

        return new ReleaseSubmittedToQcEvent
        {
            EventId = message.Id,
            OccurredOnUtc = message.OccurredOnUtc,
            ReleaseId = payload.ReleaseId,
            Title = payload.Title,
            Version = payload.Version,
            EAN = payload.EAN
        };
    }

    // Delete writes {ReleaseId, Status} and Withdraw writes {ReleaseId, Title}; only ReleaseId is used.
    private static ReleaseWithdrawnFromQcEvent ToReleaseWithdrawnFromQcEvent(OutboxMessage message)
    {
        ReleaseWithdrawnFromQcEvent payload = DeserializePayload<ReleaseWithdrawnFromQcEvent>(message);

        return new ReleaseWithdrawnFromQcEvent
        {
            EventId = message.Id,
            OccurredOnUtc = message.OccurredOnUtc,
            ReleaseId = payload.ReleaseId
        };
    }

    private static TEvent DeserializePayload<TEvent>(OutboxMessage message)
    {
        return JsonSerializer.Deserialize<TEvent>(message.Payload, PayloadSerializerOptions)
            ?? throw new InvalidOperationException($"Payload of outbox message {message.Id} could not be deserialized.");
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to publish outbox message {MessageId} of type {MessageType}.")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid messageId, string messageType);
}
