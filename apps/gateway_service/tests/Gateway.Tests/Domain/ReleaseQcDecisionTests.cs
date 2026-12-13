using MusicCatalogContext.Domain.Entities;
using MusicCatalogContext.Domain.Enums;

namespace Gateway.Tests.Domain;

// #20: QC's decision is final per revision (ADR 0004).
public class ReleaseQcDecisionTests
{
    private static Release SubmittedRelease()
    {
        var release = Release.Create(
            title: "Test Release",
            version: null,
            ean: "0123456789012",
            releaseDate: null,
            genreId: Guid.NewGuid(),
            languageId: Guid.NewGuid());
        release.SubmitToQc();
        return release;
    }

    [Fact]
    public void SubmitToQc_CountsUpRevision()
    {
        var release = SubmittedRelease();
        Assert.Equal(1, release.Revision);

        release.WithdrawFromQc();
        release.SubmitToQc();

        Assert.Equal(2, release.Revision);
    }

    [Theory]
    [InlineData(QcDecision.Approved, ReleaseStatus.Approved)]
    [InlineData(QcDecision.ReturnedForFixes, ReleaseStatus.Rejected)]
    public void ApplyQcDecision_CurrentRevision_SetsStatus(QcDecision decision, ReleaseStatus expected)
    {
        var release = SubmittedRelease();

        var applied = release.ApplyQcDecision(release.Revision, decision);

        Assert.True(applied);
        Assert.Equal(expected, release.Status);
    }

    [Fact]
    public void ApplyQcDecision_Duplicate_IsIgnored()
    {
        var release = SubmittedRelease();
        release.ApplyQcDecision(1, QcDecision.ReturnedForFixes);

        // Same event delivered again, or a second decision on the same revision.
        var applied = release.ApplyQcDecision(1, QcDecision.Approved);

        Assert.False(applied);
        Assert.Equal(ReleaseStatus.Rejected, release.Status);
    }

    [Fact]
    public void ApplyQcDecision_OlderRevision_IsIgnored()
    {
        var release = SubmittedRelease();
        release.WithdrawFromQc();
        release.SubmitToQc(); // revision 2 waits for QC

        var applied = release.ApplyQcDecision(1, QcDecision.Approved);

        Assert.False(applied);
        Assert.Equal(ReleaseStatus.ReadyForQc, release.Status);
    }

    [Fact]
    public void ApplyQcDecision_NotWaitingForQc_IsIgnored()
    {
        var release = SubmittedRelease();
        release.WithdrawFromQc(); // back in Draft, revision is still 1

        var applied = release.ApplyQcDecision(1, QcDecision.Approved);

        Assert.False(applied);
        Assert.Equal(ReleaseStatus.Draft, release.Status);
    }
}
