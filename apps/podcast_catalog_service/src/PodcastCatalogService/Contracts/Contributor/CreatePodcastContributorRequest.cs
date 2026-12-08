namespace PodcastCatalogService.Contracts.Contributor
{
    public record CreatePodcastContributorRequest(
     string DisplayName,
     string? FullName,
     string? Title,
     string? Biography,
     string? Expertise,
     string? ProfileUrl
 );
}
