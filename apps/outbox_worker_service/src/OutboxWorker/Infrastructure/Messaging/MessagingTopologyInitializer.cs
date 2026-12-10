using RabbitMQ.Client;
using RabbitMqMessaging.Connections;
using RabbitMqMessaging.Exchanges;

namespace OutboxWorker.Infrastructure.Messaging;

// Declares the exchanges OutboxWorker publishes to, once at start-up. It runs in the background
// and waits for the broker with retries, so the worker starts even while RabbitMQ is down.
// It uses its own short-lived connection, so the retry loop never touches SharedConnection.
public sealed partial class MessagingTopologyInitializer : BackgroundService
{
    private readonly IConnectionFactory _connectionFactory;
    private readonly ILogger<MessagingTopologyInitializer> _logger;

    public MessagingTopologyInitializer(IConnectionFactory connectionFactory, ILogger<MessagingTopologyInitializer> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using IConnection connection = await RabbitMqConnection.CreateWithRetryAsync(_connectionFactory, _logger, stoppingToken);
        await using IChannel channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await MusicCatalogExchange.ConfigureAsync(channel, stoppingToken);

        LogExchangeDeclared(_logger, MusicCatalogExchange.Name);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "RabbitMQ exchange {ExchangeName} is declared.")]
    private static partial void LogExchangeDeclared(ILogger logger, string exchangeName);
}
