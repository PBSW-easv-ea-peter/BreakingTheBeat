using RabbitMqMessaging.Events;

namespace OutboxWorker.Infrastructure.Interfaces;

public interface IMessaging
{
    /// <summary>
    /// Publishes an event saying that a new release has been submitted to quality control.
    /// Returns once the message broker has confirmed the message.
    /// </summary>
    Task PublishReleaseSubmittedToQcAsync(ReleaseSubmittedToQcEvent releaseSubmittedToQc, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes an event saying that a release has left quality control, because it was
    /// withdrawn to draft or deleted. Returns once the message broker has confirmed the message.
    /// </summary>
    Task PublishReleaseWithdrawnFromQcAsync(ReleaseWithdrawnFromQcEvent releaseWithdrawnFromQc, CancellationToken cancellationToken);
}
