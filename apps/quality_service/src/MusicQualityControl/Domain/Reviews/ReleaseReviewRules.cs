namespace MusicQualityControl.Domain.Reviews;

// The rules from docs/QC_dokumentmodel.md as pure functions, so they can be tested without MongoDB.
public static class ReleaseReviewRules
{
    public static ReleaseReview NewReview(Guid releaseId, int revision, IReadOnlyDictionary<string, string?> incoming, DateTime now)
    {
        return new ReleaseReview
        {
            Id = releaseId,
            SubmittedAt = now,
            CurrentRevision = revision,
            Status = ReleaseReviewStatus.AwaitingQc,
            Properties = incoming.ToDictionary(
                p => p.Key,
                p => new List<PropertyEntry> { Pending(p.Value, revision) })
        };
    }

    // Decision 3: compare each incoming value with the latest entry of the property.
    //   different + reviewed -> new pending entry
    //   same      + approved -> nothing, stays approved
    //   same      + rejected -> new pending entry (not fixed, must be reviewed again)
    //   same      + pending  -> nothing (duplicate)
    //   any       + withdrawn (closed without review) -> new pending entry
    public static Dictionary<string, PropertyEntry> EntriesToPush(ReleaseReview existing, IReadOnlyDictionary<string, string?> incoming, int revision)
    {
        var result = new Dictionary<string, PropertyEntry>();

        foreach (var (property, content) in incoming)
        {
            PropertyEntry? latest = existing.Properties.TryGetValue(property, out var history) ? history.LastOrDefault() : null;

            bool push = latest switch
            {
                null => true,
                { WithdrawnAt: not null } => true,
                { ReviewedAt: null } => false,
                _ when latest.Content != content => true,
                { Approved: true } => false,
                _ => true
            };

            if (push)
                result[property] = Pending(content, revision);
        }

        return result;
    }

    // A release QC returned earlier is shown under "Ready for re-check" when it comes back.
    public static ReleaseReviewStatus StatusOnResubmission(ReleaseReview existing) =>
        existing.Status == ReleaseReviewStatus.ReturnedForFixes
            ? ReleaseReviewStatus.ReadyForRecheck
            : ReleaseReviewStatus.AwaitingQc;

    public static bool IsAwaitingDecision(ReleaseReviewStatus status) =>
        status is ReleaseReviewStatus.AwaitingQc or ReleaseReviewStatus.ReadyForRecheck;

    // Validates a review and works out the new status. Throws ArgumentException (400) for a bad
    // request and InvalidOperationException (409) when the release is not waiting for this decision.
    public static ReviewOutcome Decide(
        ReleaseReview review,
        int revision,
        IReadOnlyDictionary<string, PropertyDecision> decisions,
        DateTime now)
    {
        if (revision != review.CurrentRevision)
            throw new InvalidOperationException(
                $"Review is for revision {revision}, but the release is at revision {review.CurrentRevision}.");

        // ADR 0004: one final decision per revision.
        if (!IsAwaitingDecision(review.Status))
            throw new InvalidOperationException(
                $"Revision {revision} has already been decided ({review.Status}).");

        var pending = review.Properties
            .Where(p => p.Value.LastOrDefault() is { ReviewedAt: null, WithdrawnAt: null })
            .Select(p => p.Key)
            .ToHashSet();

        var unknown = decisions.Keys.Where(k => !pending.Contains(k)).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException($"No pending entry for: {string.Join(", ", unknown)}.");

        var missing = pending.Where(p => !decisions.ContainsKey(p)).ToList();
        if (missing.Count > 0)
            throw new ArgumentException($"Every changed property must be reviewed. Missing: {string.Join(", ", missing)}.");

        var withoutComment = decisions.Where(d => !d.Value.Approved && string.IsNullOrWhiteSpace(d.Value.Comment)).Select(d => d.Key).ToList();
        if (withoutComment.Count > 0)
            throw new ArgumentException($"A comment is required when rejecting: {string.Join(", ", withoutComment)}.");

        // Properties that are not pending have an approved latest entry (EntriesToPush gives a
        // rejected one a new pending entry), so only this review's decisions can reject.
        bool approved = decisions.Values.All(d => d.Approved);

        string? note = decisions.Values
            .Where(d => !string.IsNullOrWhiteSpace(d.Comment))
            .Select(d => d.Comment)
            .LastOrDefault();

        return new ReviewOutcome(
            approved ? ReleaseReviewStatus.Approved : ReleaseReviewStatus.ReturnedForFixes,
            note is null ? null : new LatestNote { Comment = note, At = now },
            new OutboxEntry
            {
                EventId = Guid.NewGuid(),
                Type = approved ? OutboxTypes.ReleaseApproved : OutboxTypes.ReleaseReturnedForFixes,
                Revision = revision,
                At = now
            });
    }

    private static PropertyEntry Pending(string? content, int revision) =>
        new() { Content = content, Revision = revision };
}

public record PropertyDecision(bool Approved, string? Comment);

public record ReviewOutcome(ReleaseReviewStatus Status, LatestNote? LatestNote, OutboxEntry OutboxEntry);
