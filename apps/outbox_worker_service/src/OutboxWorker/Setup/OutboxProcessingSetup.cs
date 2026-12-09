using OutboxWorker.Domain;

namespace OutboxWorker.Setup;

public static class OutboxProcessingSetup
{
    public static IServiceCollection AddOutboxProcessing(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<MusicCatalogOutboxProcessor>();

        bool workerEnabled = configuration.GetValue<bool>("OutboxWorker:Enabled");

        if (workerEnabled)
        {
            services.AddHostedService<OutboxPollingService>();
        }

        return services;
    }
}
