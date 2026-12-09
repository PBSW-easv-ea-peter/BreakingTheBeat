using MediatR;
using MusicQualityControl.Features.DeleteReleaseFromQc;
using QualityService.Contracts;

namespace QualityService.Messaging.Handlers;

public class ReleaseWithdrawnFromQcHandler : IIntegrationEventHandler<ReleaseWithdrawnFromQcEvent>
{
    private readonly IMediator _mediator;

    public ReleaseWithdrawnFromQcHandler(IMediator mediator)
    {
        _mediator = mediator;
    }

    public async Task HandleAsync(ReleaseWithdrawnFromQcEvent integrationEvent, CancellationToken cancellationToken)
    {
        WithdrawReleaseFromQcCommand command = new(integrationEvent.ReleaseId);

        await _mediator.Send(command, cancellationToken);
    }
}
