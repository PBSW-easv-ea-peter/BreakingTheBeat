namespace PodcastCatalog.Shared.Interfaces
{
    public interface IDeleteRepository<T> where T : class
    {
        Task<bool> DeleteAsync(Guid Id);
    }
}
