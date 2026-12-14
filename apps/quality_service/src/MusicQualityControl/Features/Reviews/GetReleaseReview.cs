using MediatR;
using MusicQualityControl.Domain.Reviews;

namespace MusicQualityControl.Features.Reviews;

// A2/A5: one release with the full history of every property.
public record GetReleaseReviewQuery(Guid ReleaseId) : IRequest<ReleaseReview>;

public class GetReleaseReviewHandler : IRequestHandler<GetReleaseReviewQuery, ReleaseReview>
{
    private readonly IReleaseReviewRepository _repository;

    public GetReleaseReviewHandler(IReleaseReviewRepository repository)
    {
        _repository = repository;
    }

    public async Task<ReleaseReview> Handle(GetReleaseReviewQuery request, CancellationToken cancellationToken)
    {
        return await _repository.GetAsync(request.ReleaseId, cancellationToken)
            ?? throw new KeyNotFoundException($"Release {request.ReleaseId} is not in QC.");
    }
}
