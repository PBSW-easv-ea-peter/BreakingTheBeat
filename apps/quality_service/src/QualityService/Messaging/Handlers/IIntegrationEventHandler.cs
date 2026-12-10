using QualityService.Contracts;

namespace QualityService.Messaging.Handlers;

#pragma warning disable CA1711 // "EventHandler" here means an integration event handler, not a .NET event delegate.
public interface IIntegrationEventHandler<in TEvent> where TEvent : IntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
#pragma warning restore CA1711
