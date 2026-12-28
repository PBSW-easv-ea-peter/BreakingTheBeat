namespace MusicCatalogContext.Domain.Enums
{
    // QC's final decision on one submission (revision) of a release. See ADR 0004.
    public enum QcDecision
    {
        Approved,
        ReturnedForFixes
    }
}
