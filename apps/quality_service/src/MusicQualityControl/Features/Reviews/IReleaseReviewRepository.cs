using MusicQualityControl.Domain.Reviews;

namespace MusicQualityControl.Features.Reviews;

public interface IReleaseReviewRepository
{
    Task<ReleaseReview?> GetAsync(Guid releaseId, CancellationToken cancellationToken);

    // Queue (A1): latest entry per property only.
    Task<List<ReleaseReview>> GetQueueAsync(ReleaseReviewStatus? status, CancellationToken cancellationToken);

    // False if the document already exists (redelivered event).
    Task<bool> InsertAsync(ReleaseReview review, CancellationToken cancellationToken);

    // Only applies if the stored revision is lower, so a duplicate or stale event changes nothing.
    Task<bool> AddSubmissionAsync(Guid releaseId, int revision, ReleaseReviewStatus status, DateTime submittedAt,
        IReadOnlyDictionary<string, PropertyEntry> entries, CancellationToken cancellationToken);

    // Fills the pending entries, sets the status and pushes the return event to the outbox in ONE
    // updateOne. False if the release was decided or resubmitted in the meantime.
    Task<bool> ApplyReviewAsync(Guid releaseId, int revision, IReadOnlyDictionary<string, PropertyDecision> decisions,
        ReviewOutcome outcome, DateTime reviewedAt, CancellationToken cancellationToken);

    // Marks the release as withdrawn and keeps its history. False if it is unknown or already withdrawn.
    Task<bool> WithdrawAsync(Guid releaseId, DateTime withdrawnAt, CancellationToken cancellationToken);

    Task<List<ReleaseReview>> GetWithPendingOutboxAsync(int limit, CancellationToken cancellationToken);

    Task RemoveOutboxEntryAsync(Guid releaseId, Guid eventId, CancellationToken cancellationToken);
}
