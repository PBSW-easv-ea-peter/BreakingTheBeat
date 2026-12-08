using MusicCatalogContext.Shared.Interfaces;

namespace MusicCatalog.Features.Label.Create
{
    public interface ILabelRepository : ICrudRepository<MusicCatalogContext.Domain.Entities.Label>
    {
    }
}