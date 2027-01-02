using MediatR;
using MusicQualityControl.Domain.Reviews;
using MusicQualityControl.Features.Reviews;

namespace MusicQualityControl.Features.GetQcQueue;

public class GetQcQueueHandler : IRequestHandler<GetQcQueueQuery, List<ReleaseReview>>
{
    private readonly IReleaseReviewRepository _repository;

    public GetQcQueueHandler(IReleaseReviewRepository repository)
    {
        _repository = repository;
    }

    public async Task<List<ReleaseReview>> Handle(GetQcQueueQuery request, CancellationToken cancellationToken)
    {
        return await _repository.GetQueueAsync(request.Status, cancellationToken);
    }
}
