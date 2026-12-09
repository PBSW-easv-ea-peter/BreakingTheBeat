namespace MusicQualityControl.Features.Interfaces
{
    public interface IDeleteRepository<T> where T : class
    {
        Task<bool> DeleteAsync(Guid Id);
    }
}
