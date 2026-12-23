namespace QualityService.Contracts;

// POST api/qc/releases/{releaseId}/review
// { "revision": 2, "decisions": { "title": { "approved": true }, "ean": { "approved": false, "comment": "Mangler et ciffer" } } }
public record SubmitReviewRequest(int Revision, Dictionary<string, PropertyDecisionRequest> Decisions);

public record PropertyDecisionRequest(bool Approved, string? Comment);

public record SubmitReviewResponse(Guid ReleaseId, int Revision, string Status);

public record ReleaseReviewResponse(
    Guid ReleaseId,
    int Revision,
    int? ApprovedRevision,
    string Status,
    DateTime SubmittedAt,
    string? LatestNote,
    Dictionary<string, List<PropertyEntryResponse>> Properties);

// WithdrawnAt is set when the release was withdrawn before the entry was reviewed.
public record PropertyEntryResponse(string? Content, int Revision, DateTime? ReviewedAt, bool? Approved, string? Comment, DateTime? WithdrawnAt);
