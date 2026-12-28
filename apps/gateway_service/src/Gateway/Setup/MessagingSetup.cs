using Gateway.Infrastructure.Messaging;
using RabbitMQ.Client;

namespace Gateway.Setup;

public static class MessagingSetup
{
    // Starts the consumer of QC's return events (#20). Optional: without ConnectionStrings:RabbitMq
    // (e.g. dotnet run without RabbitMQ) the Gateway runs as before, just without the consumer.
    public static IServiceCollection AddQualityControlEventConsumer(this IServiceCollection services, IConfiguration configuration)
    {
        string? connectionString = configuration.GetConnectionString("RabbitMq");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.WriteLine("ConnectionStrings:RabbitMq is not set: the QC event consumer is not started.");
            return services;
        }

        ConnectionFactory connectionFactory = new()
        {
            Uri = new Uri(connectionString),
            // Shown in the management UI, so you can see which service owns a connection.
            ClientProvidedName = "gateway",
            AutomaticRecoveryEnabled = true
        };

        services.AddSingleton<IConnectionFactory>(connectionFactory);
        services.AddHostedService<QualityControlEventConsumer>();

        return services;
    }
}
