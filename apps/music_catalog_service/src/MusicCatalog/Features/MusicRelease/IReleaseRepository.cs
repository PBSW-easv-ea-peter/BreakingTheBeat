using MusicCatalogContext.Shared.Interfaces;

namespace MusicCatalogContext.Features.MusicRelease
{
    public interface IReleaseRepository : ICrudRepository<MusicCatalogContext.Domain.Entities.Release>
    {
    }
}