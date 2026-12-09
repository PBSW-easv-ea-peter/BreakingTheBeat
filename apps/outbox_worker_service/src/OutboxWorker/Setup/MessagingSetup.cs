using OutboxWorker.Infrastructure.Interfaces;
using OutboxWorker.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMqMessaging.Connections;

namespace OutboxWorker.Setup;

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
            ClientProvidedName = "outbox-worker",
            // Reconnects after a broker restart. SharedConnection relies on this.
            AutomaticRecoveryEnabled = true
        };

        services.AddSingleton<IConnectionFactory>(connectionFactory);
        services.AddSingleton<SharedConnection>();
        // Stateless apart from the shared connection, so one instance serves every scope.
        services.AddSingleton<IMessaging, RabbitMqMessagingService>();
        services.AddHostedService<MessagingTopologyInitializer>();

        return services;
    }
}
