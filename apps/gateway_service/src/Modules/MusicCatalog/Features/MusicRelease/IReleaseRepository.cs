using SharedKernel;

namespace MusicCatalogContext.Features.MusicRelease
{
    public interface IReleaseRepository : ICrudRepository<MusicCatalogContext.Domain.Entities.Release>
    {
        // Only the Release row, tracked, without volumes, contributions etc. Used to change status,
        // e.g. by the QC event consumer, whose database role may only read "Release" (#20).
        Task<MusicCatalogContext.Domain.Entities.Release?> GetForStatusChangeAsync(Guid id);
    }
}
