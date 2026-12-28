namespace Gateway.Infrastructure.Messaging;

// Same meaning as in QualityService's consumer.
public enum ConsumeResult
{
    // Handled (also when ignored as a duplicate). RabbitMQ removes the message.
    Ack,

    // Can never succeed (unknown routing key, invalid JSON). Nack without requeue -> dead-letter queue.
    Reject,

    // Failed for a reason that may pass (database outage, concurrency conflict). Nack with requeue.
    Retry
}
