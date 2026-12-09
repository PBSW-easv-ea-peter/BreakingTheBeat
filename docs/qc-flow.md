# Release flow: from artist upload to QC approval

Solid arrows are implemented. Dashed boxes marked **(planned)** are described in the report but not implemented yet.

## Sequence

```mermaid
sequenceDiagram
    autonumber
    actor Artist as Artist / Label<br/>(Content creator)
    participant FE as Frontend
    participant GW as Gateway API
    participant MC as MusicCatalog<br/>(MusicCatalog DB)
    participant OW as OutboxWorker
    participant QC as MusicQualityControl<br/>(QC DB, read model)
    actor QCU as Quality controller

    Artist->>FE: Create tracks, contributors, release
    FE->>GW: POST /api/Track, /api/Contributor
    GW->>MC: Save tracks & contributors
    FE->>GW: POST /api/Release (Status = Draft)
    GW->>MC: Save release (Draft)

    Artist->>FE: Submit for QC
    FE->>GW: POST / PUT /api/Release (Status = ReadyForQc)
    rect rgb(235, 245, 255)
        note over MC: One transaction (outbox pattern)
        GW->>MC: Save release (ReadyForQc)
        GW->>MC: Insert OutboxMessage "ReleaseSubmittedToQc"
    end

    loop Polls unprocessed messages
        OW->>MC: Read pending OutboxMessages
    end
    OW->>GW: POST /api/qc/releases<br/>(X-Worker-Key + ReleaseSubmittedToQcDto)
    GW->>QC: Add release to QC queue (read model)
    OW->>MC: Mark message processed

    QCU->>FE: Open QC queue
    FE->>GW: GET /api/qc/releases
    GW->>QC: Read queue
    QCU->>FE: Select release
    FE->>GW: GET /api/Release/{id}
    GW->>MC: Fetch full release details

    rect rgb(245, 245, 245)
        note over QCU,MC: (planned) Review decision
        alt Approved
            QCU-->>GW: Approve release (planned)
            GW-->>QC: ReleaseApproved
            QC-->>MC: Status = Approved → ready for Distribution
        else Rejected
            QCU-->>GW: Reject with note (planned)
            GW-->>QC: ReleaseRejected
            QC-->>MC: Status = Rejected + note
            MC-->>Artist: Fix and resubmit (back to ReadyForQc)
        end
    end
```
