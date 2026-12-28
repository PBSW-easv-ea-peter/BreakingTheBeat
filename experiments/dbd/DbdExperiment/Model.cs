namespace DbdExperiment;

public sealed record Entry(string Property, int Revision, string Content, DateTime? ReviewedAt, bool? Approved, string? Comment, DateTime? WithdrawnAt);

public sealed record Release(Guid Id, DateTime SubmittedAt, int CurrentRevision, int? ApprovedRevision, string Status,
    string? LatestComment, DateTime? LatestCommentAt, DateTime? WithdrawnAt, List<Entry> Entries);

public static class Statuses
{
    public const string AwaitingQc = "AwaitingQc";
    public const string ReadyForRecheck = "ReadyForRecheck";
    public const string ReturnedForFixes = "ReturnedForFixes";
    public const string Approved = "Approved";
    public const string Withdrawn = "Withdrawn";
}
