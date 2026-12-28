namespace MusicQualityControl.Domain.Reviews;

// One document per release in the "releases" collection (docs/QC_dokumentmodel.md).
// _id is the ReleaseId from MusicCatalog, so a redelivered event hits the same document (decision 4).
public class ReleaseReview
{
    public Guid Id { get; set; }
    public DateTime SubmittedAt { get; set; }

    // MusicCatalog's submission counter. QC never counts it up itself (ADR 0003).
    public int CurrentRevision { get; set; }
    public int? ApprovedRevision { get; set; }

    // Derived value, stored so the queue (A1) can filter on it with an index (decision 2).
    public ReleaseReviewStatus Status { get; set; }
    public LatestNote? LatestNote { get; set; }

    // Set when MusicCatalog withdraws or deletes the release. The document is kept, so the review
    // history is never deleted (entries are append-only, #10).
    public DateTime? WithdrawnAt { get; set; }

    // Each property is its own history: content from MusicCatalog + QC's decision on it (decision 3).
    public Dictionary<string, List<PropertyEntry>> Properties { get; set; } = new();

    // Return events waiting to be published. Written in the same updateOne as the status (decision 5).
    public List<OutboxEntry> Outbox { get; set; } = new();
}

public enum ReleaseReviewStatus
{
    AwaitingQc,
    ReadyForRecheck,
    ReturnedForFixes,
    Approved,

    // Withdrawn or deleted in MusicCatalog. A new submission brings it back to the queue.
    Withdrawn
}

public class PropertyEntry
{
    public string? Content { get; set; }
    public int Revision { get; set; }

    // null = waiting for review.
    public DateTime? ReviewedAt { get; set; }
    public bool? Approved { get; set; }
    public string? Comment { get; set; }

    // Set on an entry that was still pending when the release was withdrawn. It was never reviewed
    // and is closed for good: a new submission gets a new pending entry.
    public DateTime? WithdrawnAt { get; set; }
}

public class LatestNote
{
    public string Comment { get; set; } = string.Empty;
    public DateTime At { get; set; }
}

public class OutboxEntry
{
    // Used as EventId/MessageId, so MusicCatalog can spot a republished event.
    public Guid EventId { get; set; }
    public string Type { get; set; } = string.Empty;
    public int Revision { get; set; }
    public DateTime At { get; set; }
}

public static class ReleaseProperties
{
    // Only the release properties the event carries today. The rest of the list in
    // docs/QC_dokumentmodel.md (decision 6) needs a bigger ReleaseSubmitted event.
    public const string Title = "title";
    public const string Version = "version";
    public const string Ean = "ean";

    public static readonly IReadOnlyList<string> All = [Title, Version, Ean];
}

public static class OutboxTypes
{
    public const string ReleaseApproved = "ReleaseApproved";
    public const string ReleaseReturnedForFixes = "ReleaseReturnedForFixes";
}
