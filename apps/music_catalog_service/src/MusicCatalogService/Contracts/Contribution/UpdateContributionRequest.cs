namespace MusicCatalogService.Contracts.Contribution
{
    public class UpdateContributionRequest
    {
        public Guid ContributorId { get; set; }
        public List<Guid> RoleIds { get; set; } = new();
    }
}
