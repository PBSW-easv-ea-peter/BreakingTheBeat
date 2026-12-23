using QualityService.Contracts;
using QualityService.Infrastructure.Messaging;
using QualityService.Messaging.Handlers;
using RabbitMQ.Client;

namespace QualityService.Setup;

public static class MessagingSetup
{
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        string connectionString = configuration.GetConnectionString("RabbitMq")
            ?? throw new InvalidOperationException("ConnectionStrings:RabbitMq is not configured.");

        ConnectionFactory connectionFactory = new()
        {
            Uri = new Uri(connectionString),
            // Shown in the management UI, so you can see which service owns a connection.
            ClientProvidedName = "quality-service",
            // Reconnects after a broker restart.
            AutomaticRecoveryEnabled = true
        };

        services.AddSingleton<IConnectionFactory>(connectionFactory);

        services.AddScoped<IIntegrationEventHandler<ReleaseSubmittedToQcEvent>, ReleaseSubmittedToQcHandler>();
        services.AddScoped<IIntegrationEventHandler<ReleaseWithdrawnFromQcEvent>, ReleaseWithdrawnFromQcHandler>();
        services.AddHostedService<MusicCatalogEventConsumer>();

        // Return events to MusicCatalog from the outbox in the release documents.
        services.AddSingleton<RabbitMqMessaging.Connections.SharedConnection>();
        services.AddHostedService<QcOutboxPublisher>();

        return services;
    }
}
