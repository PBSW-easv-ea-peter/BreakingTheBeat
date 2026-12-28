namespace RabbitMqMessaging.Events;

// QC returned one submission (revision) of a release for fixes. The decision is final (ADR 0004).
// The comment stays in QC.
public class ReleaseReturnedForFixesEvent : IntegrationEvent
{
    public Guid ReleaseId { get; init; }

    // MusicCatalog's revision the decision applies to. QC does not count it up itself.
    public int Revision { get; init; }

    public DateTime OccurredAtUtc { get; init; }
}
