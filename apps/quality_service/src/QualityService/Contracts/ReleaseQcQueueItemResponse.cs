namespace QualityService.Contracts;

public record ReleaseQcQueueItemResponse(
    Guid Id,
    Guid ReleaseId,
    string Title,
    string? Version,
    string? EAN,
    DateTime ReceivedAtUtc
);
