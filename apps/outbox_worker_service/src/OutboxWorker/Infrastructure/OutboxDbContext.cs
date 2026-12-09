using Microsoft.EntityFrameworkCore;
using OutboxWorker.Entities;

namespace OutboxWorker.Infrastructure;

/// <summary>
/// EF context for the outbox table in the MusicCatalog database.
/// It maps only the outbox table; the MusicCatalog module owns the schema and its migrations.
/// </summary>
public class OutboxDbContext : DbContext
{
    public OutboxDbContext(DbContextOptions<OutboxDbContext> options) : base(options)
    {
    }

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OutboxDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
