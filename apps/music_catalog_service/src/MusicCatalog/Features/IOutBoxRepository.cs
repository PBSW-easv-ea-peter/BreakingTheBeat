using MusicCatalogContext.Shared.Interfaces;

namespace MusicCatalogContext.Features
{
    public interface IOutBoxRepository : ICreateRepository<Domain.OutboxMessage>
    {
    }
}
