using System.Text.Json;
using Gateway.Infrastructure.Auth;
using MediatR;
using Microsoft.EntityFrameworkCore;
using MusicCatalogContext.Domain.Enums;
using MusicCatalogContext.Features.MusicRelease.QcDecisions;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using RabbitMqMessaging.Connections;
using RabbitMqMessaging.Events;
using RabbitMqMessaging.Exchanges;
using RabbitMqMessaging.RoutingKeys;

namespace Gateway.Infrastructure.Messaging;

// Consumes QC's return events and applies the decision to the release in MusicCatalog (#20).
// Rules: docs/Event_kontrakt.md and ADR 0004. Mirrors QualityService's MusicCatalogEventConsumer.
public sealed partial class QualityControlEventConsumer : BackgroundService
{
    private const ushort PrefetchCount = 10;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions EventSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IConnectionFactory _connectionFactory;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<QualityControlEventConsumer> _logger;

    public QualityControlEventConsumer(
        IConnectionFactory connectionFactory,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<QualityControlEventConsumer> logger)
    {
        _connectionFactory = connectionFactory;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using IConnection connection = await RabbitMqConnection.CreateWithRetryAsync(_connectionFactory, _logger, stoppingToken);
        await using IChannel channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await QualityControlExchange.ConfigureAsync(channel, stoppingToken);
        await QualityControlQueueTopology.ConfigureAsync(channel, stoppingToken);

        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: PrefetchCount, global: false, cancellationToken: stoppingToken);

        AsyncEventingBasicConsumer consumer = new(channel);
        consumer.ReceivedAsync += (_, deliverEventArgs) => OnMessageReceivedAsync(channel, deliverEventArgs, stoppingToken);

        await channel.BasicConsumeAsync(
            queue: QualityControlQueueTopology.Name,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        LogConsumingStarted(_logger, QualityControlQueueTopology.Name);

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
        ConsumeResult result = await ProcessAsync(deliverEventArgs, stoppingToken);

        try
        {
            switch (result)
            {
                case ConsumeResult.Ack:
                    await channel.BasicAckAsync(deliverEventArgs.DeliveryTag, multiple: false, CancellationToken.None);
                    break;
                case ConsumeResult.Retry:
                    await channel.BasicNackAsync(deliverEventArgs.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
                    break;
                default:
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
            ApplyQcDecisionCommand? command = deliverEventArgs.RoutingKey switch
            {
                QualityControlRoutingKeys.ReleaseApproved =>
                    ToCommand<ReleaseApprovedEvent>(deliverEventArgs, e => (e.ReleaseId, e.Revision), QcDecision.Approved),
                QualityControlRoutingKeys.ReleaseReturnedForFixes =>
                    ToCommand<ReleaseReturnedForFixesEvent>(deliverEventArgs, e => (e.ReleaseId, e.Revision), QcDecision.ReturnedForFixes),
                _ => UnknownRoutingKey(deliverEventArgs)
            };

            if (command is null)
                return ConsumeResult.Reject; // Already logged.

            return await ApplyAsync(command, deliverEventArgs.RoutingKey, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return ConsumeResult.Retry;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another replica changed the release between load and save (optimistic concurrency).
            // Requeue: on redelivery the aggregate sees the new status and ignores or applies it.
            LogConcurrencyConflict(_logger, deliverEventArgs.RoutingKey, messageId);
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
                // Stopping. Requeue without waiting.
            }

            return ConsumeResult.Retry;
        }
    }

    private ApplyQcDecisionCommand? UnknownRoutingKey(BasicDeliverEventArgs deliverEventArgs)
    {
        LogInvalidBody(_logger, null, deliverEventArgs.RoutingKey, deliverEventArgs.BasicProperties.MessageId);
        return null;
    }

    private ApplyQcDecisionCommand? ToCommand<TEvent>(
        BasicDeliverEventArgs deliverEventArgs,
        Func<TEvent, (Guid ReleaseId, int Revision)> fields,
        QcDecision decision)
        where TEvent : IntegrationEvent
    {
        TEvent? message;

        try
        {
            message = JsonSerializer.Deserialize<TEvent>(deliverEventArgs.Body.Span, EventSerializerOptions);
        }
        catch (JsonException ex)
        {
            LogInvalidBody(_logger, ex, deliverEventArgs.RoutingKey, deliverEventArgs.BasicProperties.MessageId);
            return null;
        }

        if (message is null)
        {
            LogInvalidBody(_logger, null, deliverEventArgs.RoutingKey, deliverEventArgs.BasicProperties.MessageId);
            return null;
        }

        var (releaseId, revision) = fields(message);
        return new ApplyQcDecisionCommand(message.EventId, releaseId, revision, decision);
    }

    private async Task<ConsumeResult> ApplyAsync(ApplyQcDecisionCommand command, string routingKey, CancellationToken stoppingToken)
    {
        // No HTTP request here, so choose the database role explicitly (least privilege, ROLES.md).
        using IDisposable role = DatabaseRoleOverride.Use(DatabaseRoleOverride.QcEventConsumer);

        await using AsyncServiceScope scope = _serviceScopeFactory.CreateAsyncScope();
        IMediator mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        ApplyQcDecisionResult result = await mediator.Send(command, stoppingToken);

        switch (result)
        {
            case ApplyQcDecisionResult.Applied:
                LogApplied(_logger, command.Decision, command.ReleaseId, command.Revision, command.EventId);
                break;
            case ApplyQcDecisionResult.Ignored:
                // Duplicate or older revision. Correct behaviour, so ack - never requeue.
                LogIgnored(_logger, routingKey, command.ReleaseId, command.Revision, command.EventId);
                break;
            case ApplyQcDecisionResult.ReleaseNotFound:
                LogReleaseNotFound(_logger, routingKey, command.ReleaseId, command.EventId);
                break;
        }

        return ConsumeResult.Ack;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Consuming RabbitMQ queue {QueueName}")]
    private static partial void LogConsumingStarted(ILogger logger, string queueName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied QC decision {Decision} to release {ReleaseId} revision {Revision} (event {IntegrationEventId})")]
    private static partial void LogApplied(ILogger logger, QcDecision decision, Guid releaseId, int revision, Guid integrationEventId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ignored {RoutingKey} for release {ReleaseId} revision {Revision} (event {IntegrationEventId}): duplicate or older revision")]
    private static partial void LogIgnored(ILogger logger, string routingKey, Guid releaseId, int revision, Guid integrationEventId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored {RoutingKey} for unknown release {ReleaseId} (event {IntegrationEventId})")]
    private static partial void LogReleaseNotFound(ILogger logger, string routingKey, Guid releaseId, Guid integrationEventId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Concurrency conflict on message {MessageId} with routing key {RoutingKey}. Requeueing it")]
    private static partial void LogConcurrencyConflict(ILogger logger, string routingKey, string? messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected message {MessageId} with routing key {RoutingKey}: unknown routing key or invalid body")]
    private static partial void LogInvalidBody(ILogger logger, Exception? exception, string routingKey, string? messageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling message {MessageId} with routing key {RoutingKey} failed. Requeueing it in {DelaySeconds} s")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string routingKey, string? messageId, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not send {Result} for message {MessageId}, because the channel is closed. RabbitMQ will redeliver it")]
    private static partial void LogAnswerFailed(ILogger logger, Exception exception, string? messageId, ConsumeResult result);
}
