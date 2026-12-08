namespace PodcastCatalog.Shared.Interfaces
{
    public interface ICreateRepository<T> where T : class
    {
        Task<T> AddAsync(T entity);
    }
}
