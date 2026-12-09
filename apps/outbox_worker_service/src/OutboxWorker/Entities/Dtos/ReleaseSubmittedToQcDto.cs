namespace OutboxWorker.Entities.Dtos;

public class ReleaseSubmittedToQcDto
{
    public Guid ReleaseId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Version { get; init; }
    public string? EAN { get; init; }
}
