using MusicCatalogContext.Domain.Entities;
using MusicCatalogContext.Shared.Interfaces;

namespace MusicCatalogContext.Features.Countries.Get
{
    public interface ICountryRepository : IReadRepository<Country>
    {
    }
}