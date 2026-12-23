namespace QualityService.Contracts;

// Id/ReleaseId/Title/Version/EAN/ReceivedAtUtc as before; Status, Revision and LatestNote are new.
public record ReleaseQcQueueItemResponse(
    Guid Id,
    Guid ReleaseId,
    string Title,
    string? Version,
    string? EAN,
    DateTime ReceivedAtUtc,
    string Status,
    int Revision,
    string? LatestNote
);
