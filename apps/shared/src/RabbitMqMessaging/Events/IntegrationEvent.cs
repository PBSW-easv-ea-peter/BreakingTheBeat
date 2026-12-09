namespace RabbitMqMessaging.Events;

// Base class for every event sent between services.
public abstract class IntegrationEvent
{
    // Unique per event. The publisher sets it to the outbox message id, so a consumer can
    // recognise a message it has already handled after a redelivery.
    public Guid EventId { get; init; }

    // When the event happened in the publishing service, not when it was sent.
    public DateTime OccurredOnUtc { get; init; }
}
