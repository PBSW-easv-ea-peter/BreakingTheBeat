namespace RabbitMqMessaging.Events;

// A release was created or updated and is ready for quality control.
public class ReleaseSubmittedToQcEvent : IntegrationEvent
{
    public Guid ReleaseId { get; init; }
    // MusicCatalog's submission counter (ADR 0003). QC's decision refers back to it.
    public int Revision { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Version { get; init; }
    public string? EAN { get; init; }
}
