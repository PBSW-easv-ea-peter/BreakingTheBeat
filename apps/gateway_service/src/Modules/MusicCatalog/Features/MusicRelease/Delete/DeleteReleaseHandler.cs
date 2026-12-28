using System.Text.Json;
using MediatR;
using MusicCatalogContext.Domain;
using MusicCatalogContext.Domain.Enums;
using SharedKernel.Interfaces;

namespace MusicCatalogContext.Features.MusicRelease.Delete;

public class DeleteReleaseHandler : IRequestHandler<DeleteReleaseCommand, bool>
{
    private readonly IReleaseRepository _releaseRepository;
    private readonly IOutBoxRepository _outboxRepository;
    private readonly IUnitOfWork _unitOfWork;

    public DeleteReleaseHandler(
        IReleaseRepository releaseRepository,
        IOutBoxRepository outboxRepository,
        IUnitOfWork unitOfWork)
    {
        _releaseRepository = releaseRepository;
        _outboxRepository = outboxRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<bool> Handle(DeleteReleaseCommand request, CancellationToken cancellationToken)
    {
        await _unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var release = await _releaseRepository.GetByIdAsync(request.Id);

            if (release is null)
            {
                await _unitOfWork.RollbackAsync(cancellationToken);
                return false;
            }

            // Only a draft that was never submitted is unknown to QC. A draft that QC returned for fixes
            // has Revision > 0, so QC must hear that it is deleted. Releases from before the Revision
            // column have Revision 0, so the status check is kept for them.
            if (release.Status != ReleaseStatus.Draft || release.Revision > 0)
            {
                var outboxMessage = OutboxMessage.Create(
                    "ReleaseWithdrawnFromQc",
                    JsonSerializer.Serialize(new
                    {
                        ReleaseId = release.Id,
                        release.Status
                    }));

                await _outboxRepository.AddAsync(outboxMessage);
            }

            var deleted = await _releaseRepository.DeleteAsync(request.Id);

            if (!deleted)
            {
                await _unitOfWork.RollbackAsync(cancellationToken);
                return false;
            }

            await _unitOfWork.CommitAsync(cancellationToken);

            return true;
        }
        catch
        {
            await _unitOfWork.RollbackAsync(cancellationToken);
            throw;
        }
    }
}