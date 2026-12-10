using Microsoft.EntityFrameworkCore;
using OutboxWorker.Infrastructure;
using OutboxWorker.Infrastructure.Interfaces;
using OutboxWorker.Infrastructure.Repositories;

namespace OutboxWorker.Setup;

public static class DatabaseSetup
{
    public static IServiceCollection AddOutboxDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        string? connectionString = configuration.GetConnectionString("MusicCatalogDb");

        services.AddDbContext<OutboxDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IOutboxRepository, OutboxRepository>();

        return services;
    }
}
