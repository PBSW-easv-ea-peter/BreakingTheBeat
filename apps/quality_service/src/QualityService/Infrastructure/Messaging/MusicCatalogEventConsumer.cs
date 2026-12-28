using System.Text.Json;
using QualityService.Contracts;
using QualityService.Messaging.Handlers;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using RabbitMqMessaging.Connections;
using SharedEvents = RabbitMqMessaging.Events;
using RabbitMqMessaging.Exchanges;
using RabbitMqMessaging.RoutingKeys;

namespace QualityService.Infrastructure.Messaging;

public sealed partial class MusicCatalogEventConsumer : BackgroundService
{
    private const ushort PrefetchCount = 10;

    // Wait before requeueing a failed message.
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions EventSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IConnectionFactory _connectionFactory;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<MusicCatalogEventConsumer> _logger;

    public MusicCatalogEventConsumer(
        IConnectionFactory connectionFactory,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<MusicCatalogEventConsumer> logger)
    {
        _connectionFactory = connectionFactory;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using IConnection connection = await RabbitMqConnection.CreateWithRetryAsync(_connectionFactory, _logger, stoppingToken);
        await using IChannel channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // Create the Exchange and queue
        await MusicCatalogExchange.ConfigureAsync(channel, stoppingToken);
        await MusicCatalogQueueTopology.ConfigureAsync(channel, stoppingToken);

        // Start consuming
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: PrefetchCount, global: false, cancellationToken: stoppingToken);

        AsyncEventingBasicConsumer consumer = new(channel);
        consumer.ReceivedAsync += (_, deliverEventArgs) => OnMessageReceivedAsync(channel, deliverEventArgs, stoppingToken);

        await channel.BasicConsumeAsync(
            queue: MusicCatalogQueueTopology.Name,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        LogConsumingStarted(_logger, MusicCatalogQueueTopology.Name);

        // Keep consuming until the service stops.
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // The service is stopping.
        }
    }

    private async Task OnMessageReceivedAsync(IChannel channel, BasicDeliverEventArgs deliverEventArgs, CancellationToken stoppingToken)
    {
        // Process the event
        ConsumeResult result = await ProcessAsync(deliverEventArgs, stoppingToken);

        // Tell RabbitMQ if the event was ACK
        try
        {
            switch (result)
            {
                case ConsumeResult.Ack:
                    await channel.BasicAckAsync(deliverEventArgs.DeliveryTag, multiple: false, CancellationToken.None);
                    break;
                case ConsumeResult.Reject:
                    await channel.BasicNackAsync(deliverEventArgs.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                    break;
                case ConsumeResult.Retry:
                    await channel.BasicNackAsync(deliverEventArgs.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
                    break;
                default:
                    // A ConsumeResult without a case here is a bug, so send it to the DLQ.
                    LogUnknownConsumeResult(_logger, result, deliverEventArgs.BasicProperties.MessageId, deliverEventArgs.RoutingKey, MusicCatalogQueueTopology.DeadLetterName);
                    await channel.BasicNackAsync(deliverEventArgs.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                    break;
            }
        }
        catch (AlreadyClosedException ex)
        {
            LogAnswerFailed(_logger, ex, deliverEventArgs.BasicProperties.MessageId, result);
        }
        
    }

    private async Task<ConsumeResult> ProcessAsync(BasicDeliverEventArgs deliverEventArgs, CancellationToken stoppingToken)
    {
        string? messageId = deliverEventArgs.BasicProperties.MessageId;

        try
        {
            switch (deliverEventArgs.RoutingKey)
            {
                case MusicCatalogRoutingKeys.ReleaseSubmittedToQc:
                    return await HandleAsync<SharedEvents.ReleaseSubmittedToQcEvent, ReleaseSubmittedToQcEvent>(deliverEventArgs, ToContract, stoppingToken);
                case MusicCatalogRoutingKeys.ReleaseWithdrawnFromQc:
                    return await HandleAsync<SharedEvents.ReleaseWithdrawnFromQcEvent, ReleaseWithdrawnFromQcEvent>(deliverEventArgs, ToContract, stoppingToken);
                default:
                    LogUnknownRoutingKey(_logger, deliverEventArgs.RoutingKey, messageId);
                    return ConsumeResult.Reject;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The service stops in the middle of a message, requeue it.
            return ConsumeResult.Retry;
        }

        catch (Exception ex)
        {
            LogHandlerFailed(_logger, ex, deliverEventArgs.RoutingKey, messageId, RetryDelay.TotalSeconds);

            try
            {
                await Task.Delay(RetryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // The service is stopping. Requeue without waiting.
            }

            return ConsumeResult.Retry;
        }
    }

    // Deserializes the shared event, convert it to QualityService's own contract
    private async Task<ConsumeResult> HandleAsync<TMessage, TEvent>(
        BasicDeliverEventArgs deliverEventArgs,
        Func<TMessage, TEvent> toContract,
        CancellationToken stoppingToken)
        where TMessage : SharedEvents.IntegrationEvent
        where TEvent : IntegrationEvent
    {
        TMessage? message;

        try
        {
            message = JsonSerializer.Deserialize<TMessage>(deliverEventArgs.Body.Span, EventSerializerOptions);
        }
        catch (JsonException ex)
        {
            LogInvalidBody(_logger, ex, deliverEventArgs.RoutingKey, deliverEventArgs.BasicProperties.MessageId);
            return ConsumeResult.Reject;
        }

        if (message is null)
        {
            LogInvalidBody(_logger, null, deliverEventArgs.RoutingKey, deliverEventArgs.BasicProperties.MessageId);
            return ConsumeResult.Reject;
        }

        // There is no HttpContext here, so PostgresRoleService picks app_background_worker.
        await using AsyncServiceScope scope = _serviceScopeFactory.CreateAsyncScope();
        IIntegrationEventHandler<TEvent> handler = scope.ServiceProvider.GetRequiredService<IIntegrationEventHandler<TEvent>>();

        await handler.HandleAsync(toContract(message), stoppingToken);

        return ConsumeResult.Ack;
    }

    private static ReleaseSubmittedToQcEvent ToContract(SharedEvents.ReleaseSubmittedToQcEvent message)
    {
        return new ReleaseSubmittedToQcEvent
        {
            EventId = message.EventId,
            ReleaseId = message.ReleaseId,
            Revision = message.Revision,
            Title = message.Title,
            Version = message.Version,
            EAN = message.EAN
        };
    }

    private static ReleaseWithdrawnFromQcEvent ToContract(SharedEvents.ReleaseWithdrawnFromQcEvent message)
    {
        return new ReleaseWithdrawnFromQcEvent
        {
            EventId = message.EventId,
            ReleaseId = message.ReleaseId
        };
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Consuming RabbitMQ queue {QueueName}")]
    private static partial void LogConsumingStarted(ILogger logger, string queueName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected message {MessageId}: unknown routing key {RoutingKey}")]
    private static partial void LogUnknownRoutingKey(ILogger logger, string routingKey, string? messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected message {MessageId} with routing key {RoutingKey}: the body is not a valid event")]
    private static partial void LogInvalidBody(ILogger logger, Exception? exception, string routingKey, string? messageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling message {MessageId} with routing key {RoutingKey} failed. Requeueing it in {DelaySeconds} s")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string routingKey, string? messageId, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not send {Result} for message {MessageId}, because the channel is closed. RabbitMQ will redeliver it")]
    private static partial void LogAnswerFailed(ILogger logger, Exception exception, string? messageId, ConsumeResult result);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unknown consume result {Result} for message {MessageId} with routing key {RoutingKey}. Sending it to {DeadLetterQueue}")]
    private static partial void LogUnknownConsumeResult(ILogger logger, ConsumeResult result, string? messageId, string routingKey, string deadLetterQueue);
}
