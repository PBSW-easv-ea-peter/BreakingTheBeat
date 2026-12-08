using MusicCatalogService.Contracts.Contribution;

namespace MusicCatalogService.Contracts.Track
{
    public class TrackRequest
    {
        public string Title { get; set; }
        public string Version { get; set; }
        public string ISRC { get; set; }
        public Guid GenreId { get; set; }
        public Guid AudioLanguageId { get; set; }
        public Guid MetadataLanguageId { get; set; }

        public List<ContributionRequest> Contributions { get; set; } = new();
    }
}
