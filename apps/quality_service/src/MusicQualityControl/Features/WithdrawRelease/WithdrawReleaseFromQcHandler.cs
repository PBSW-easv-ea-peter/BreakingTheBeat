using MediatR;
using MusicQualityControl.Features.Reviews;

namespace MusicQualityControl.Features.DeleteReleaseFromQc;

// Keeps today's behaviour (remove from the queue). WithdrawRequested -> QC decides (#10) is not built yet.
public class WithdrawReleaseFromQcHandler : IRequestHandler<WithdrawReleaseFromQcCommand, bool>
{
    private readonly IReleaseReviewRepository _repository;

    public WithdrawReleaseFromQcHandler(IReleaseReviewRepository repository)
    {
        _repository = repository;
    }

    public async Task<bool> Handle(WithdrawReleaseFromQcCommand request, CancellationToken cancellationToken)
    {
        return await _repository.DeleteAsync(request.ReleaseId, cancellationToken);
    }
}
