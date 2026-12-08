using MusicCatalogContext.Shared.Interfaces;

namespace MusicCatalogContext.Features.Genre.Interfaces
{
    public interface IGenreRepository : IReadRepository<Domain.Entities.Genre>
    {
    }
}
