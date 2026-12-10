namespace QualityService.Contracts;

public class ReleaseWithdrawnFromQcEvent : IntegrationEvent
{
    public Guid ReleaseId { get; init; }
}
