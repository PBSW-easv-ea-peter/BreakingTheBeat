using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace RabbitMqMessaging.Connections;

public static partial class RabbitMqConnection
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    // Keeps trying until the broker answers or the token is cancelled, doubling the delay up to
    // 30 s. A service that starts before RabbitMQ (Swarm ignores depends_on) waits instead of
    // crashing. Once connected, the client's automatic recovery handles later broker restarts.
    // Wrong credentials are not retried: they will not fix themselves, so they fail at once.
    public static async Task<IConnection> CreateWithRetryAsync(
        IConnectionFactory factory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        TimeSpan delay = FirstDelay;
        int attempt = 1;

        while (true)
        {
            try
            {
                return await factory.CreateConnectionAsync(cancellationToken);
            }
            catch (BrokerUnreachableException ex)
            {
                AuthenticationFailureException? authenticationFailure = FindAuthenticationFailure(ex);
                if (authenticationFailure is not null)
                {
                    throw authenticationFailure;
                }

                LogBrokerUnreachable(logger, ex, attempt, delay.TotalSeconds);

                await Task.Delay(delay, cancellationToken);
                delay = delay * 2 < MaxDelay ? delay * 2 : MaxDelay;
                attempt++;
            }
        }
    }

    // The client wraps a failed login in BrokerUnreachableException, sometimes inside an
    // AggregateException, so search the whole chain of inner exceptions.
    private static AuthenticationFailureException? FindAuthenticationFailure(Exception exception)
    {
        Exception? current = exception;

        while (current is not null)
        {
            if (current is AuthenticationFailureException authenticationFailure)
            {
                return authenticationFailure;
            }

            if (current is AggregateException aggregate)
            {
                foreach (Exception inner in aggregate.InnerExceptions)
                {
                    AuthenticationFailureException? found = FindAuthenticationFailure(inner);
                    if (found is not null)
                    {
                        return found;
                    }
                }

                return null;
            }

            current = current.InnerException;
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "RabbitMQ is unreachable (attempt {Attempt}). Retrying in {DelaySeconds} s.")]
    private static partial void LogBrokerUnreachable(ILogger logger, Exception exception, int attempt, double delaySeconds);
}
