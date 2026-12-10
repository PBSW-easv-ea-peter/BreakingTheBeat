using MusicQualityControl.Domain.ReadModels;
using MusicQualityControl.Features.Interfaces;

namespace MusicQualityControl.Features
{
    public interface IReleaseQcQueueItemRepository : IReadRepository<ReleaseQcQueueItem>, ICreateRepository<ReleaseQcQueueItem>, IDeleteRepository<ReleaseQcQueueItem>
    {
        Task<bool> ExistsByReleaseIdAsync(Guid releaseId);
    }
}
