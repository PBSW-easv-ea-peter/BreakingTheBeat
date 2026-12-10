namespace QualityService.Infrastructure.Messaging;

public enum ConsumeResult
{
    // Handled. RabbitMQ removes the message.
    Ack,

    // Can never succeed (unknown routing key, invalid JSON). Nack without requeue, so RabbitMQ
    // moves it to the dead-letter queue.
    Reject,

    // Failed for a reason that may pass, such as a database outage. Nack with requeue, so the
    // message is delivered again.
    Retry
}
