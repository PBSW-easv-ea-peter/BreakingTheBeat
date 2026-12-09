namespace RabbitMqMessaging.Events;

// A release left quality control, because it was withdrawn to draft or deleted.
// Only the id is needed: the consumer removes the release from its QC queue.
public class ReleaseWithdrawnFromQcEvent : IntegrationEvent
{
    public Guid ReleaseId { get; init; }
}
