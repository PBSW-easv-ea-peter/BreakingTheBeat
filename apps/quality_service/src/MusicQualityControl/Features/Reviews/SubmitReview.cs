using MediatR;
using MusicQualityControl.Domain.Reviews;

namespace MusicQualityControl.Features.Reviews;

// A3: QC's decision on one revision. Approve or return, with a comment per property.
public record SubmitReviewCommand(Guid ReleaseId, int Revision, IReadOnlyDictionary<string, PropertyDecision> Decisions)
    : IRequest<ReleaseReviewStatus>;

public class SubmitReviewHandler : IRequestHandler<SubmitReviewCommand, ReleaseReviewStatus>
{
    private readonly IReleaseReviewRepository _repository;

    public SubmitReviewHandler(IReleaseReviewRepository repository)
    {
        _repository = repository;
    }

    public async Task<ReleaseReviewStatus> Handle(SubmitReviewCommand request, CancellationToken cancellationToken)
    {
        var review = await _repository.GetAsync(request.ReleaseId, cancellationToken)
            ?? throw new KeyNotFoundException($"Release {request.ReleaseId} is not in QC.");

        var now = DateTime.UtcNow;
        var outcome = ReleaseReviewRules.Decide(review, request.Revision, request.Decisions, now);

        // Lost a race with another review or a resubmission between the read and the write.
        if (!await _repository.ApplyReviewAsync(request.ReleaseId, request.Revision, request.Decisions, outcome, now, cancellationToken))
            throw new InvalidOperationException(
                $"Release {request.ReleaseId} revision {request.Revision} was changed by someone else. Reload and try again.");

        return outcome.Status;
    }
}
