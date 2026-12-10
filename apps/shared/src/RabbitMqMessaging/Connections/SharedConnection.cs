using RabbitMQ.Client;

namespace RabbitMqMessaging.Connections;

// One connection per service instead of one per publish - opening a connection is a TCP and AMQP
// handshake, a channel is cheap. Register as a singleton. The connection is opened on first use,
// so the service starts while the broker is down, and reopened only if it has been closed for good.
// While the client's automatic recovery is reconnecting after a broker restart, the same (not yet
// open) connection is returned: creating a channel on it fails, and the caller retries later
// (the outbox simply keeps the message pending until the next poll).
public sealed class SharedConnection(IConnectionFactory factory) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly bool _automaticRecoveryEnabled = factory is ConnectionFactory { AutomaticRecoveryEnabled: true };
    private volatile IConnection? _connection;

    public async Task<IConnection> GetAsync(CancellationToken cancellationToken = default)
    {
        IConnection? connection = _connection;
        if (connection is not null && !IsClosedForGood(connection))
        {
            return connection;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            connection = _connection;
            if (connection is not null && !IsClosedForGood(connection))
            {
                return connection;
            }

            if (connection is not null)
            {
                // Clear the field first, so a failed reconnect below never leaves a disposed
                // connection behind to be disposed again on the next call.
                _connection = null;
                await connection.DisposeAsync();
            }

            _connection = await factory.CreateConnectionAsync(cancellationToken);
            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        IConnection? connection = _connection;
        _connection = null;

        if (connection is not null)
        {
            await connection.DisposeAsync();
        }

        _lock.Dispose();
    }

    // Automatic recovery does not reconnect a connection the application closed itself, and does
    // nothing at all when it is turned off. Any other closed connection is still being recovered.
    private bool IsClosedForGood(IConnection connection)
    {
        if (connection.IsOpen)
        {
            return false;
        }

        if (!_automaticRecoveryEnabled)
        {
            return true;
        }

        return connection.CloseReason?.Initiator == ShutdownInitiator.Application;
    }
}
