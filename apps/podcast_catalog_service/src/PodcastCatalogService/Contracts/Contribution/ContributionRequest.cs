namespace PodcastCatalogService.Contracts.Contribution
{
    public class ContributionRequest
    {
        public Guid ContributorId { get; set; }
        public Guid ContributorRoleId { get; set; }
    }
}
