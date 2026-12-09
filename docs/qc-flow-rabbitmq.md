# Release flow with RabbitMQ: from artist upload to the QC queue

The flow after QualityService became its own service and the OutboxWorker started sending events over RabbitMQ instead of HTTP. `qc-flow.md` shows the earlier flow.

Solid arrows are implemented. Dashed arrows marked **(planned)** are not implemented yet.

## Overview

```mermaid
flowchart LR
    FE[Frontend]
    GW[Gateway API]
    MCDB[(MusicCatalog DB<br/>Release + OutboxMessage)]
    OW[OutboxWorker]
    EX{{RabbitMQ exchange<br/>btb.music-catalog<br/>topic}}
    Q[[quality-service.music-catalog]]
    DLQ[[quality-service.music-catalog.dlq]]
    QS[QualityService]
    QCDB[(MusicQualityControl DB<br/>ReleaseQcQueueItem)]

    FE -- "POST / PUT /api/Release" --> GW
    GW -- "Release + OutboxMessage<br/>(one transaction)" --> MCDB
    OW -- "poll pending rows (10 s)" --> MCDB
    OW -- "publish event" --> EX
    EX -- "music-catalog.release.submitted-to-qc<br/>music-catalog.release.withdrawn-from-qc" --> Q
    Q -- "deliver (manual ack)" --> QS
    Q -. "rejected messages" .-> DLQ
    QS -- "insert / delete" --> QCDB
    FE -- "GET /api/qc/releases<br/>(:8081, JWT)" --> QS
```

## Sequence: submit, review queue, withdraw

```mermaid
sequenceDiagram
    autonumber
    actor Artist as Artist / Label<br/>(Content creator)
    participant FE as Frontend
    participant GW as Gateway API
    participant MC as MusicCatalog DB
    participant OW as OutboxWorker
    participant RMQ as RabbitMQ<br/>btb.music-catalog
    participant QS as QualityService
    participant QC as MusicQualityControl DB
    actor QCU as Quality controller

    Artist->>FE: Create tracks, contributors, release
    FE->>GW: POST /api/Track, /api/Contributor, /api/Release (Draft)
    GW->>MC: Save

    Artist->>FE: Submit for QC
    FE->>GW: POST / PUT /api/Release (Status = ReadyForQc)
    rect rgb(235, 245, 255)
        note over GW,MC: One transaction (outbox pattern)
        GW->>MC: Save release (ReadyForQc)
        GW->>MC: Insert OutboxMessage "ReleaseSubmittedToQc"
    end

    loop Every 10 s
        OW->>MC: Read pending OutboxMessages
    end
    OW->>RMQ: Publish ReleaseSubmittedToQcEvent<br/>(persistent, MessageId = outbox id)
    RMQ-->>OW: Broker confirm
    OW->>MC: Mark message processed

    RMQ->>QS: Deliver from quality-service.music-catalog
    rect rgb(235, 255, 240)
        note over QS,QC: Idempotent: skip if the release is already queued
        QS->>QC: Exists by ReleaseId?
        QS->>QC: Insert ReleaseQcQueueItem
    end
    QS->>RMQ: Ack

    QCU->>FE: Open QC queue
    FE->>QS: GET /api/qc/releases (JWT, :8081)
    QS->>QC: Read queue
    QCU->>FE: Select release
    FE->>GW: GET /api/Release/{id}
    GW->>MC: Fetch full release details

    opt Artist withdraws or deletes the release
        FE->>GW: Withdraw / DELETE /api/Release/{id}
        GW->>MC: Save + insert OutboxMessage "ReleaseWithdrawnFromQc"
        OW->>RMQ: Publish ReleaseWithdrawnFromQcEvent
        RMQ->>QS: Deliver
        QS->>QC: Delete ReleaseQcQueueItem (not found = success)
        QS->>RMQ: Ack
    end

    rect rgb(245, 245, 245)
        note over QCU,MC: (planned) Review decision
        alt Approved
            QCU-->>FE: Approve (planned)
            FE-->>QS: POST /api/qc/releases/{id}/approve (planned)
            QS-->>RMQ: ReleaseApproved via a QualityService outbox (planned)
            RMQ-->>MC: Status = Approved (planned)
        else Returned for fixes
            QCU-->>FE: Return with note (planned)
            FE-->>QS: POST /api/qc/releases/{id}/return-for-fixes (planned)
            QS-->>RMQ: ReleaseRejected via a QualityService outbox (planned)
            RMQ-->>MC: Status = Rejected + note (planned)
        end
    end
```

## When something fails

| Situation | What happens |
|---|---|
| QualityService is down | The worker still publishes. The event waits in the durable queue and is handled when QualityService starts. |
| RabbitMQ restarts | The queue is durable and messages are persistent, so waiting events survive. Both services reconnect by themselves. |
| RabbitMQ is down when the worker polls | Publishing fails, the outbox row stays pending and is sent on a later poll. |
| The same event arrives twice | `SubmitReleaseToQcHandler` skips a release that is already queued. A withdraw for a missing release counts as success. |
| Unknown routing key or invalid JSON | The message is rejected and moved to `quality-service.music-catalog.dlq`. |
| Handler fails (for example the database is down) | The message is requeued after 5 s and tried again. There's no retry limit yet. |

See `rabbitmq-tests.md` for the tests behind this table, and `rabbitmq_plan.md` for the design decisions.
