using MediatR;
using MusicQualityControl.Domain.Reviews;

namespace MusicQualityControl.Features.GetQcQueue;

public record GetQcQueueQuery(ReleaseReviewStatus? Status) : IRequest<List<ReleaseReview>>;
