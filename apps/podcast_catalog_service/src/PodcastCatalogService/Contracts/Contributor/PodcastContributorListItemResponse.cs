namespace PodcastCatalogService.Contracts.Contributor
{
    public record PodcastContributorListItemResponse(
     Guid Id,
     string DisplayName,
     string? FullName,
     string? Title,
     string? Biography,
     string? Expertise
 );
}
