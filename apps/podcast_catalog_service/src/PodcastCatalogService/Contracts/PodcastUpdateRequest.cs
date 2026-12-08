using PodcastCatalogService.Contracts.Contribution;
using PodcastCatalog.Domain.Entities;

namespace PodcastCatalogService.Contracts
{
    public class PodcastUpdateRequest
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = null!;
        public string? Description { get; set; }
        public Guid CategoryId { get; set; }
        public Guid LanguageId { get; set; }


        public List<ContributionRequest> Contributions { get; set; } = new();
    }
}
