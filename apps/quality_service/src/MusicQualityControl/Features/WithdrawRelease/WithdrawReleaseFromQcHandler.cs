using MediatR;
using MusicQualityControl.Features.Reviews;

namespace MusicQualityControl.Features.DeleteReleaseFromQc;

// Takes the release out of the queue but keeps the review history (#37, point 4).
// WithdrawRequested -> QC decides (#10) is not built yet.
public class WithdrawReleaseFromQcHandler : IRequestHandler<WithdrawReleaseFromQcCommand, bool>
{
    private readonly IReleaseReviewRepository _repository;

    public WithdrawReleaseFromQcHandler(IReleaseReviewRepository repository)
    {
        _repository = repository;
    }

    public async Task<bool> Handle(WithdrawReleaseFromQcCommand request, CancellationToken cancellationToken)
    {
        return await _repository.WithdrawAsync(request.ReleaseId, DateTime.UtcNow, cancellationToken);
    }
}
