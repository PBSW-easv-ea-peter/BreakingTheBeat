using Microsoft.EntityFrameworkCore;
using OutboxWorker.Entities;
using OutboxWorker.Infrastructure.Interfaces;

namespace OutboxWorker.Infrastructure.Repositories;

public class OutboxRepository : IOutboxRepository
{
    private readonly OutboxDbContext _context;

    public OutboxRepository(OutboxDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetPendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        return await _context.OutboxMessages
            .Where(x => x.ProcessedOnUtc == null)
            .OrderBy(x => x.OccurredOnUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}
