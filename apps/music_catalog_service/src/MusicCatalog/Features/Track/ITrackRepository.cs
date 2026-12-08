using MusicCatalogContext.Shared.Interfaces;


namespace MusicCatalogContext.Features.Track
{
    public interface ITrackRepository : ICrudRepository<Domain.Entities.Track>
    {

    }
}
