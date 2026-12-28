using MusicCatalogContext.Domain;
using MusicCatalogContext.Features;
using MusicCatalogContext.Features.MusicRelease;
using MusicCatalogContext.Features.MusicRelease.Delete;
using MusicCatalogContext.Domain.Enums;
using NSubstitute;
using SharedKernel.Interfaces;
using ReleaseEntity = MusicCatalogContext.Domain.Entities.Release;

namespace Gateway.Tests.MusicCatalog;

// QC must hear about a deleted release once it has been submitted, also when it is a draft again.
public class DeleteReleaseHandlerTests
{
    private readonly IReleaseRepository _releaseRepository = Substitute.For<IReleaseRepository>();
    private readonly IOutBoxRepository _outboxRepository = Substitute.For<IOutBoxRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    private static ReleaseEntity NewDraft() => ReleaseEntity.Create(
        title: "Test Release",
        version: null,
        ean: "0123456789012",
        releaseDate: null,
        genreId: Guid.NewGuid(),
        languageId: Guid.NewGuid());

    private async Task Delete(ReleaseEntity release)
    {
        _releaseRepository.GetByIdAsync(release.Id).Returns(release);
        _releaseRepository.DeleteAsync(release.Id).Returns(true);

        DeleteReleaseHandler handler = new(_releaseRepository, _outboxRepository, _unitOfWork);
        Assert.True(await handler.Handle(new DeleteReleaseCommand(release.Id), CancellationToken.None));
    }

    [Fact]
    public async Task NeverSubmittedDraft_DoesNotEmitOutboxMessage()
    {
        await Delete(NewDraft());

        await _outboxRepository.DidNotReceiveWithAnyArgs().AddAsync(default!);
    }

    [Fact]
    public async Task DraftReturnedForFixes_EmitsOutboxMessage()
    {
        ReleaseEntity release = NewDraft();
        release.SubmitToQc();
        release.ApplyQcDecision(release.Revision, QcDecision.ReturnedForFixes);
        Assert.Equal(ReleaseStatus.Draft, release.Status);

        await Delete(release);

        await _outboxRepository.Received(1).AddAsync(Arg.Is<OutboxMessage>(m => m.Type == "ReleaseWithdrawnFromQc"));
    }

    [Fact]
    public async Task ReleaseFromBeforeRevisionColumn_EmitsOutboxMessage()
    {
        // Seeded and older releases have Revision 0 even when QC knows them.
        ReleaseEntity release = NewDraft();
        release.Status = ReleaseStatus.Approved;
        Assert.Equal(0, release.Revision);

        await Delete(release);

        await _outboxRepository.Received(1).AddAsync(Arg.Is<OutboxMessage>(m => m.Type == "ReleaseWithdrawnFromQc"));
    }
}
