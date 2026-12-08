namespace PodcastCatalogService.Contracts.Contributor
{
    public class ContributorResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string? Description { get; set; }
    }
}
