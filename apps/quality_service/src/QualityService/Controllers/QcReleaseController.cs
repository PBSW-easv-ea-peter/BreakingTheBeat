using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MusicQualityControl.Domain.ReadModels;
using MusicQualityControl.Features.GetQcQueue;
using QualityService.Contracts;

namespace QualityService.Controllers;

// Releases reach the QC queue as RabbitMQ events (see Infrastructure/Messaging/MusicCatalogEventConsumer),
// so this controller only reads the queue.
[Route("api/qc/releases")]
[Authorize(AuthenticationSchemes = "Bearer")]
[ApiController]
public class QcReleaseController : ControllerBase
{
    private readonly IMediator _mediator;

    public QcReleaseController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet]
    [Authorize(Roles = "Admin,Quality controller")]
    public async Task<IActionResult> GetQcQueue(CancellationToken cancellationToken)
    {
        List<ReleaseQcQueueItem> items = await _mediator.Send(new GetQcQueueQuery(), cancellationToken);

        IEnumerable<ReleaseQcQueueItemResponse> result = items.Select(x => new ReleaseQcQueueItemResponse(
            x.Id,
            x.ReleaseId,
            x.Title,
            x.Version,
            x.EAN,
            x.ReceivedAtUtc
        ));

        return Ok(result);
    }
}
