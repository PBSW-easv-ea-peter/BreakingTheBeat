namespace MusicCatalogService.Contracts.Language
{
    public class LanguageResponse
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ISO { get; set; } = string.Empty;
    }
}
