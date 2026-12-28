using MusicCatalogContext.Domain.Enums;
using MusicCatalogContext.Features.MusicRelease;
using MusicCatalogContext.Features.MusicRelease.QcDecisions;
using NSubstitute;
using SharedKernel.Interfaces;
using ReleaseEntity = MusicCatalogContext.Domain.Entities.Release;

namespace Gateway.Tests.MusicCatalog;

// #20: the consumer's handler. Rules: ADR 0004.
public class ApplyQcDecisionHandlerTests
{
    private readonly IReleaseRepository _releaseRepository = Substitute.For<IReleaseRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ApplyQcDecisionHandler _handler;

    public ApplyQcDecisionHandlerTests()
    {
        _handler = new ApplyQcDecisionHandler(_releaseRepository, _unitOfWork);
    }

    private ReleaseEntity SubmittedRelease()
    {
        var release = ReleaseEntity.Create("Test Release", null, "0123456789012", null, Guid.NewGuid(), Guid.NewGuid());
        release.SubmitToQc(); // revision 1
        _releaseRepository.GetForStatusChangeAsync(release.Id).Returns(release);
        return release;
    }

    [Fact]
    public async Task CurrentRevision_IsAppliedAndSaved()
    {
        var release = SubmittedRelease();

        var result = await _handler.Handle(new ApplyQcDecisionCommand(Guid.NewGuid(), release.Id, 1, QcDecision.Approved), CancellationToken.None);

        Assert.Equal(ApplyQcDecisionResult.Applied, result);
        Assert.Equal(ReleaseStatus.Approved, release.Status);
        await _unitOfWork.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Duplicate_IsIgnoredAndNotSaved()
    {
        var release = SubmittedRelease();
        await _handler.Handle(new ApplyQcDecisionCommand(Guid.NewGuid(), release.Id, 1, QcDecision.Approved), CancellationToken.None);
        _unitOfWork.ClearReceivedCalls();

        var result = await _handler.Handle(new ApplyQcDecisionCommand(Guid.NewGuid(), release.Id, 1, QcDecision.Approved), CancellationToken.None);

        Assert.Equal(ApplyQcDecisionResult.Ignored, result);
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnknownRelease_IsReportedAndNotSaved()
    {
        var result = await _handler.Handle(new ApplyQcDecisionCommand(Guid.NewGuid(), Guid.NewGuid(), 1, QcDecision.Approved), CancellationToken.None);

        Assert.Equal(ApplyQcDecisionResult.ReleaseNotFound, result);
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }
}
