namespace MusicCatalogService.Contracts.Track
{
    public class TrackResponse
    {

        public string Title { get; set; }
        public string Version { get; set; }
        public string ISRC { get; set; }
        public string GenreName { get; set; }
        public string AudioLanguageName { get; set; }
        public string MetadataLanguageName { get; set; }

    }
}
