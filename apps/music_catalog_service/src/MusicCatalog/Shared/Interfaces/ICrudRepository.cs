namespace MusicCatalogContext.Shared.Interfaces
{
    public interface ICrudRepository<T> : IReadRepository<T>, ICreateRepository<T>, IUpdateRepository<T>, IDeleteRepository<T> where T : class
    {
    }
}
