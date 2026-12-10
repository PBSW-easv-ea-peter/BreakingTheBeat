using OutboxWorker.Entities;

namespace OutboxWorker.Infrastructure.Interfaces;

public interface IOutboxRepository
{
    /// <summary>
    /// Returns up to <paramref name="batchSize"/> unprocessed messages, oldest first.
    /// The returned messages are tracked, so changes to them are stored by <see cref="SaveChangesAsync"/>.
    /// </summary>
    Task<IReadOnlyList<OutboxMessage>> GetPendingAsync(int batchSize, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
