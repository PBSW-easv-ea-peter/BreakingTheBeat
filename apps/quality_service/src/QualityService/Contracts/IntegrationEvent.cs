namespace QualityService.Contracts;

// RabbitMqMessaging.Events.IntegrationEvent, so the handlers do not
// depend on the shared library.
public abstract class IntegrationEvent
{
    public Guid EventId { get; init; }
}
