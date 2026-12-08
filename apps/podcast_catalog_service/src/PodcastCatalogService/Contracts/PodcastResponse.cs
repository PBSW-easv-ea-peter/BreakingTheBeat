namespace PodcastCatalogService.Contracts
{
    public class PodcastResponse
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = null!;
    }
}
