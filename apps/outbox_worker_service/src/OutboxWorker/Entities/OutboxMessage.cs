namespace OutboxWorker.Entities;

/// <summary>
/// A row in the MusicCatalog "OutboxMessage" table. The MusicCatalog module writes these;
/// the worker only reads them and marks them as processed or failed.
/// </summary>
public class OutboxMessage
{
    public Guid Id { get; private set; }
    public DateTime OccurredOnUtc { get; private set; }
    public required string Type { get; set; }
    public required string Payload { get; set; }
    public DateTime? ProcessedOnUtc { get; private set; }
    public string? Error { get; private set; }

    public void MarkAsProcessed()
    {
        ProcessedOnUtc = DateTime.UtcNow;
        Error = null;
    }

    public void MarkAsFailed(string error)
    {
        Error = error;
    }
}
