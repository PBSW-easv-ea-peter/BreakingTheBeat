using PodcastCatalog.Domain.Entities;
using PodcastCatalog.Shared.Interfaces;

namespace PodcastCatalog.Features.Contributors
{
    public interface IContributorRepository : ICrudRepository<Contributor>
    {
    }
}