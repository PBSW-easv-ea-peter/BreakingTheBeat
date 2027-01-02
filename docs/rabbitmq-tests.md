# RabbitMQ messaging: manual tests

## Running the tests

Start the database first, because it creates the shared Docker network, then start the system:

```
docker compose -f Database/Postgres/compose.yaml up -d
docker compose -f apps/compose.dev.yaml up
```

## Flow under test

```mermaid
sequenceDiagram
    participant MC as MusicCatalog DB<br/>(OutboxMessage)
    participant OW as OutboxWorker
    participant RMQ as RabbitMQ<br/>btb.music-catalog
    participant Q as quality-service.music-catalog
    participant QS as QualityService
    participant QC as MusicQualityControl DB

    OW->>MC: Poll pending rows (every 10 s)
    OW->>RMQ: Publish event (persistent, MessageId = EventId)
    OW->>MC: Mark row processed
    RMQ->>Q: Route by routing key
    Q->>QS: Deliver (prefetch 10, manual ack)
    QS->>QC: Insert or delete ReleaseQcQueueItem
    QS->>Q: Ack
```

## Tests

| # | Test | How | Expected | Result |
|---|---|---|---|---|
| 1 | New release | Insert a `ReleaseSubmittedToQc` outbox row | The release appears in the QC queue | ✅ Passed |
| 2 | Withdrawal of a release | Insert a `ReleaseWithdrawnFromQc` row (both payload shapes) | The release is removed from the QC queue | ✅ Passed |
| 3 | Same event twice | Reset the submitted row to pending, so it is sent again with the same `EventId` | Still one queue item, and the message is acked | ✅ Passed |
| 4 | QualityService stopped | Stop `quality`, then insert a submitted row | The worker publishes and the event waits in the queue | ✅ Passed |
| 5 | RabbitMQ restart | Restart `rabbitmq` while the event from test 4 waits, then start `quality` | The event survives and is handled once QualityService starts | ✅ Passed |
| 6 | Retry while the database is down | Stop Postgres while an event waits, start `quality`, then start Postgres | The message is requeued every 5 s and succeeds once Postgres is back, with nothing in the DLQ | ✅ Passed |
| 7 | Publishing while RabbitMQ is down | Stop `rabbitmq`, insert a withdrawn row, then start `rabbitmq` | The row stays pending with an error, then is sent once RabbitMQ is back | ✅ Passed |
| 8 | Dead-letter queue | Publish invalid JSON, a `null` body and an unknown routing key from the management API, then a valid event | The 3 bad messages end up in the DLQ, and the consumer keeps running and handles the valid event | ✅ Passed |

### 1. New release: passed

**Steps:** insert a `ReleaseSubmittedToQc` row (`…0001`).

**Result:**
- The worker sent it on the next poll and marked it processed (23:24:55.33).
- QualityService handled it 9 ms later. The queue item has the right `Title`, `Version` and `EAN`.
- Log: `Handling …`, `SET ROLE: app_background_worker` twice (the existence check, then the insert), `Handled request`.

### 2. Withdrawal of a release: passed

**Steps:** insert a `ReleaseWithdrawnFromQc` row (`…0002`) with the Withdraw payload shape `{ReleaseId, Title}`.

**Result:**
- Processed at 23:25:25. The queue item for the test release was removed (0 rows).
- The Delete payload shape `{ReleaseId, Status}` was also tested, during cleanup after test 5 (`…0004`). It also removed the item.

### 3. QualityService gets the same event twice: passed

**Steps:** after test 1, set `ProcessedOnUtc = null` on row `…0001`, so the worker publishes it again with the same `EventId`/`MessageId`.

**Result:**
- Republished at 23:25:05 and handled by QualityService.
- Still exactly **1** queue item for the release.
- Only **one** `SET ROLE` was logged: `SubmitReleaseToQcHandler` found the existing item and skipped the insert.
- The message was acked: 0 ready and 0 unacked afterwards.

### 4. QualityService stopped, OutboxWorker keeps going: passed

**Steps:** `docker compose -f apps/compose.dev.yaml stop quality`, then insert a `ReleaseSubmittedToQc` row (`…0003`, `Version = "While QS is down"`).

**Result:**
- The worker published the event and marked the row processed (23:25:45), with no error.
- The message waited in the queue: `quality-service.music-catalog` showed **1 ready, 0 consumers**.
- The worker doesn't depend on QualityService being up, only on RabbitMQ.

### 5. An unhandled event survives a RabbitMQ restart: passed

**Steps:** with QualityService still stopped and the message from test 4 waiting, `docker compose -f apps/compose.dev.yaml restart rabbitmq`. Then `start quality`.

**Result:**
- After the restart, the queue still held the message: **1 ready, 0 consumers**. The queue is durable and the message is persistent (`Persistent = true` in `RabbitMqMessagingService`).
- QualityService started, logged `Consuming RabbitMQ queue quality-service.music-catalog` and handled the message within 1 s (23:26:05). The queue item has `Version = "While QS is down"`.
- The queue was empty afterwards (0 ready, 0 unacked).
- OutboxWorker recovered from the restart by itself: the next row (`…0004`, at 23:26:35) was sent with no error.

### 6. Retry path, database stopped: passed

**Run:** 2026-12-09, 23:42–23:43 UTC.

**Steps:**
1. `stop quality`, then insert a `ReleaseSubmittedToQc` row (`…0005`, `Version = "Retry test"`). The worker published it at 23:42:35 and the message waited in the queue (1 ready, 0 consumers).
2. `docker compose -f Database/Postgres/compose.yaml stop postgres` (23:42:40), then `start quality`.
3. Watch for 30 s, then `start postgres` (23:43:09).

**Result:**
- QualityService picked up the message at 23:42:41. The handler failed with `Npgsql.NpgsqlException: Name or service not known`, and the consumer logged `Handling message …0005 with routing key music-catalog.release.submitted-to-qc failed. Requeueing it in 5 s`.
- It was delivered again 5 s after each failure: 5 attempts at 23:42:41, :48, :57, 23:43:04 and :13. Each attempt took 2–4 s to fail, because EF Core retries the connection first.
- While it waited, the queue showed **0 ready, 1 unacked**: the message stays with the consumer during the 5 s delay and is only requeued afterwards.
- The first attempt after Postgres was back (23:43:13) succeeded. The queue item has `Version = "Retry test"`, and the queue was empty afterwards (0 ready, 0 unacked).
- Nothing went to the DLQ.
- OutboxWorker logged `Error while processing outbox messages` on each poll while Postgres was down and carried on by itself once it was back.

### 7. Publishing while RabbitMQ is down: passed

**Run:** 2026-12-09, 23:43–23:44 UTC.

**Steps:**
1. `docker compose -f apps/compose.dev.yaml stop rabbitmq` (23:43:45).
2. Insert a `ReleaseWithdrawnFromQc` row (`…0006`) for the test release, which was queued by test 6.
3. Wait 30 s, then `start rabbitmq` (23:44:21).

**Result:**
- Each poll (23:43:53, 23:44:03, 23:44:13) logged `Failed to publish outbox message …0006 of type ReleaseWithdrawnFromQc` with `AlreadyClosedException … CONNECTION_FORCED - broker forced connection closure with reason 'shutdown'`.
- The row stayed pending: `ProcessedOnUtc = null`, with the exception message in `Error`.
- After RabbitMQ started, the row was sent and marked processed at 23:44:33, 12 s later (broker start-up plus the next poll). `Error` was cleared (null).
- QualityService had reconnected on its own and handled the withdrawal at 23:44:33. The queue item was gone, and the queue was empty afterwards.
- Neither service had to be restarted.

### 8. Dead-letter queue: passed

**Run:** 2026-12-10, 00:10–00:11 UTC.

**Steps:** publish through the management API (`POST /api/exchanges/%2F/<exchange>/publish`, persistent):
1. `dlq-test-invalid-json`: routing key `music-catalog.release.submitted-to-qc`, a body cut off in the middle of the JSON.
2. `dlq-test-null-body`: same routing key, body `null`.
3. `dlq-test-unknown-routing-key`: published to the default exchange with routing key `quality-service.music-catalog`, so it lands straight in the queue with a routing key the consumer doesn't know. Through `btb.music-catalog` an unknown key can't reach the queue, because the queue is only bound to the two release keys.
4. 3 s later, `dlq-test-valid-after`: a valid `ReleaseSubmittedToQc` event for the test release.

**Result:**
- All 3 bad messages were rejected within the same second (00:10:41), with one warning each:
  - `Rejected message dlq-test-invalid-json with routing key music-catalog.release.submitted-to-qc: the body is not a valid event`, plus the `JsonException`
  - `Rejected message dlq-test-null-body … the body is not a valid event`
  - `Rejected message dlq-test-unknown-routing-key: unknown routing key quality-service.music-catalog`
- The queues afterwards: `quality-service.music-catalog` had **0 ready, 0 unacked**, and `quality-service.music-catalog.dlq` had **3 ready**. No message was retried.
- Each DLQ message kept its body and `message_id`. RabbitMQ added an `x-death` header with `reason = rejected`, `count = 1`, `queue = quality-service.music-catalog` and the original exchange and routing key. So you can see where a dead message came from and why.
- The consumer kept running: the valid event was handled at 00:10:44, and the queue item has `Version = "After DLQ test"`.
- **Cleanup:** the DLQ was purged, and a withdraw event removed the test release from the QC queue.

## Observations

- **Request log is empty:** `LoggingBehavior` logs `Handling {"ValueKind": "Object", "$type": "JsonElement"}` instead of the command's fields. It serialises the request to JSON and back to `object`, which Serilog can't destructure. This was already the case before the messaging work.
- **Database login:** QualityService still logs in as `app_gateway` (see the compose file) until `QualityService_plan.md` step 6 adds `app_quality_service`.
- **Noisy worker log:** OutboxWorker logs every EF Core query at Information level, so its log is mostly polling queries.
- **Retry blocks the queue:** during the 5 s retry delay the consumer holds on to the message, and with `ConsumerDispatchConcurrency = 1` no other message is handled in that time. While the database is down that makes no difference, but a single message that keeps failing for its own reasons slows down everything behind it. Since #40 both queues are quorum queues with `x-delivery-limit = 5`, so such a message is dead-lettered after the first delivery plus 5 redeliveries (reason `delivery_limit`). Checked against RabbitMQ 4.4: `x-delivery-count` goes 1→5 on the redeliveries, and a requeued message still comes back at the front of the queue. **Upgrading a dev environment:** a classic queue can't change type, so delete `quality-service.music-catalog` and `gateway.quality-control` once (or the RabbitMQ volume), or startup fails with `PRECONDITION_FAILED`.
- **Error column after recovery:** `OutboxMessage.MarkAsProcessed` clears `Error` when a row that failed before is sent, so a processed row never carries an old error.
- **Unknown routing keys are rare in practice:** the queue is only bound to the routing keys QualityService handles, so a message with another key never reaches it through the exchange. The OutboxWorker publishes with `mandatory: true`, so it gets `NO_ROUTE` instead. The unknown-key branch only catches messages published straight to the queue, or a binding added without a matching `case`.
