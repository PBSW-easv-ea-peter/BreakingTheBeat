using MediatR;
using SharedKernel.Interfaces;

namespace MusicCatalogContext.Features.MusicRelease.QcDecisions;

// Applies QC's decision through the Release aggregate, so the rules stay in Release.ApplyQcDecision.
// Concurrency: Release has xmin as concurrency token. If another consumer replica changed the row
// between load and save, SaveChanges throws DbUpdateConcurrencyException. The consumer then
// requeues the message, and on redelivery the aggregate sees the new status (ADR 0004).
public class ApplyQcDecisionHandler : IRequestHandler<ApplyQcDecisionCommand, ApplyQcDecisionResult>
{
    private readonly IReleaseRepository _releaseRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ApplyQcDecisionHandler(IReleaseRepository releaseRepository, IUnitOfWork unitOfWork)
    {
        _releaseRepository = releaseRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<ApplyQcDecisionResult> Handle(ApplyQcDecisionCommand request, CancellationToken cancellationToken)
    {
        var release = await _releaseRepository.GetForStatusChangeAsync(request.ReleaseId);

        if (release is null)
            return ApplyQcDecisionResult.ReleaseNotFound;

        if (!release.ApplyQcDecision(request.Revision, request.Decision))
            return ApplyQcDecisionResult.Ignored;

        // One UPDATE of one row, so SaveChanges is atomic without an explicit transaction.
        await _unitOfWork.CommitAsync(cancellationToken);

        return ApplyQcDecisionResult.Applied;
    }
}
