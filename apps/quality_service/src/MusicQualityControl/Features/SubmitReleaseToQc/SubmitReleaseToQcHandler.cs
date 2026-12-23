using MediatR;
using MusicQualityControl.Domain.Reviews;
using MusicQualityControl.Features.Reviews;

namespace MusicQualityControl.Features.SubmitReleaseToQc;

// A4: a ReleaseSubmitted event creates the review document or adds the new submission to it.
public class SubmitReleaseToQcHandler : IRequestHandler<SubmitReleaseToQcCommand>
{
    private readonly IReleaseReviewRepository _repository;

    public SubmitReleaseToQcHandler(IReleaseReviewRepository repository)
    {
        _repository = repository;
    }

    public async Task Handle(SubmitReleaseToQcCommand request, CancellationToken cancellationToken)
    {
        var incoming = new Dictionary<string, string?>
        {
            [ReleaseProperties.Title] = request.Title,
            [ReleaseProperties.Version] = request.Version,
            [ReleaseProperties.Ean] = request.EAN
        };
        var now = DateTime.UtcNow;

        var existing = await _repository.GetAsync(request.ReleaseId, cancellationToken);

        if (existing is null)
        {
            // False = a parallel delivery of the same event created it. Nothing to do.
            await _repository.InsertAsync(
                ReleaseReviewRules.NewReview(request.ReleaseId, request.Revision, incoming, now),
                cancellationToken);
            return;
        }

        // Events are delivered at least once: same or older revision = already handled.
        if (existing.CurrentRevision >= request.Revision)
            return;

        await _repository.AddSubmissionAsync(
            request.ReleaseId,
            request.Revision,
            ReleaseReviewRules.StatusOnResubmission(existing),
            now,
            ReleaseReviewRules.EntriesToPush(existing, incoming, request.Revision),
            cancellationToken);
    }
}
