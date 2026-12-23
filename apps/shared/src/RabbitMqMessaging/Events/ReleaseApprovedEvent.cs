namespace RabbitMqMessaging.Events;

// QC approved one submission (revision) of a release. The decision is final (ADR 0004).
public class ReleaseApprovedEvent : IntegrationEvent
{
    public Guid ReleaseId { get; init; }

    // MusicCatalog's revision the decision applies to. QC does not count it up itself.
    public int Revision { get; init; }

    public DateTime OccurredAtUtc { get; init; }
}
