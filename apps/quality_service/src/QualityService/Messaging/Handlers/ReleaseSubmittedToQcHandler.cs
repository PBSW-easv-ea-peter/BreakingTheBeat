using MediatR;
using MusicQualityControl.Features.SubmitReleaseToQc;
using QualityService.Contracts;

namespace QualityService.Messaging.Handlers;

public class ReleaseSubmittedToQcHandler : IIntegrationEventHandler<ReleaseSubmittedToQcEvent>
{
    private readonly IMediator _mediator;

    public ReleaseSubmittedToQcHandler(IMediator mediator)
    {
        _mediator = mediator;
    }

    public async Task HandleAsync(ReleaseSubmittedToQcEvent integrationEvent, CancellationToken cancellationToken)
    {
        SubmitReleaseToQcCommand command = new(
            integrationEvent.ReleaseId,
            integrationEvent.Revision,
            integrationEvent.Title,
            integrationEvent.Version,
            integrationEvent.EAN);

        await _mediator.Send(command, cancellationToken);
    }
}
