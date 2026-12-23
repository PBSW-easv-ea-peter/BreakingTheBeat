using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MusicQualityControl.Domain.Reviews;
using MusicQualityControl.Features.GetQcQueue;
using MusicQualityControl.Features.Reviews;
using QualityService.Contracts;

namespace QualityService.Controllers;

// Releases reach QC as RabbitMQ events (Infrastructure/Messaging/MusicCatalogEventConsumer).
// The decision goes back to MusicCatalog as an event via the outbox (QcOutboxPublisher).
// Error status codes come from ExceptionHandlingMiddleware: 400 ArgumentException, 404 KeyNotFound,
// 409 InvalidOperationException (already decided / wrong revision).
[Route("api/qc/releases")]
[Authorize(AuthenticationSchemes = "Bearer", Roles = "Admin,Quality controller")]
[ApiController]
public class QcReleaseController : ControllerBase
{
    private readonly IMediator _mediator;

    public QcReleaseController(IMediator mediator)
    {
        _mediator = mediator;
    }

    // A1. ?status=AwaitingQc|ReadyForRecheck|ReturnedForFixes|Approved|Withdrawn, none = all.
    [HttpGet]
    public async Task<IActionResult> GetQcQueue([FromQuery] ReleaseReviewStatus? status, CancellationToken cancellationToken)
    {
        List<ReleaseReview> reviews = await _mediator.Send(new GetQcQueueQuery(status), cancellationToken);

        return Ok(reviews.Select(r => new ReleaseQcQueueItemResponse(
            r.Id,
            r.Id,
            Latest(r, ReleaseProperties.Title) ?? string.Empty,
            Latest(r, ReleaseProperties.Version),
            Latest(r, ReleaseProperties.Ean),
            r.SubmittedAt,
            r.Status.ToString(),
            r.CurrentRevision,
            r.LatestNote?.Comment)));
    }

    // A2.
    [HttpGet("{releaseId:guid}")]
    public async Task<IActionResult> GetRelease(Guid releaseId, CancellationToken cancellationToken)
    {
        ReleaseReview r = await _mediator.Send(new GetReleaseReviewQuery(releaseId), cancellationToken);

        return Ok(new ReleaseReviewResponse(
            r.Id,
            r.CurrentRevision,
            r.ApprovedRevision,
            r.Status.ToString(),
            r.SubmittedAt,
            r.LatestNote?.Comment,
            r.Properties.ToDictionary(
                p => p.Key,
                p => p.Value.Select(e => new PropertyEntryResponse(e.Content, e.Revision, e.ReviewedAt, e.Approved, e.Comment, e.WithdrawnAt)).ToList())));
    }

    // A3.
    [HttpPost("{releaseId:guid}/review")]
    public async Task<IActionResult> SubmitReview(Guid releaseId, [FromBody] SubmitReviewRequest request, CancellationToken cancellationToken)
    {
        var decisions = (request.Decisions ?? new())
            .ToDictionary(d => d.Key, d => new PropertyDecision(d.Value.Approved, d.Value.Comment));

        ReleaseReviewStatus status = await _mediator.Send(
            new SubmitReviewCommand(releaseId, request.Revision, decisions), cancellationToken);

        return Ok(new SubmitReviewResponse(releaseId, request.Revision, status.ToString()));
    }

    private static string? Latest(ReleaseReview review, string property) =>
        review.Properties.TryGetValue(property, out var history) ? history.LastOrDefault()?.Content : null;
}
