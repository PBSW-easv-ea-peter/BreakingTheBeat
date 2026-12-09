namespace QualityService.Contracts;

public record ReleaseSubmittedToQcDto(Guid ReleaseId, string Title, string? Version, string? EAN);
