# Eventkontrakt: MusicCatalog ↔ QualityService

Kontrakten beskriver eventene, **som de er implementeret**. Hvert afsnit siger, hvor koden ligger:

- **master**: det synopsen beskriver (commit `82330ce`).
- **PR #35**: returevents ind i MusicCatalog (forbruger, `Revision` på `Release`, xmin).
- **PR #37**: QC i MongoDB, `Revision` i eventet og QC's afsender af returevents (bygger på #35).

Det, der kun er planlagt, står samlet under *Ikke implementeret* til sidst. Begrundelserne står i ADR'erne: [0001](adr/0001-events-er-faktum-ikke-kommandoer.md), [0002](adr/0002-hybrid-payload-i-events.md), [0003](adr/0003-eventid-og-revision-pr-release.md) og [0004](adr/0004-qc-afgoerelse-er-endelig-pr-revision.md).

## Levering (master)

1. MusicCatalog skriver ændringen af releasen og en outbox-række i **samme transaktion** (Unit of Work).
2. OutboxWorker poller hvert 10. sekund og henter op til 20 rækker med `ProcessedOnUtc IS NULL`, ældste først.
3. Beskeden publiceres persistent med `mandatory: true` og publisher confirms. Først efter bekræftelsen stemples rækken (`ProcessedOnUtc`). Ved fejl skrives kun `Error`, og rækken prøves igen ved næste poll, uden øvre grænse.
4. Levering er **at-least-once**. Forbrugerne skal være idempotente.

## Fælles felt (master)

| Felt | Type | Formål |
|---|---|---|
| `EventId` | Guid | Outbox-rækkens id, sendt som RabbitMQ `MessageId`. Samme værdi ved genafsendelse. Bruges til logning. Ingen forbruger bruger det til idempotens (se reglerne nedenfor). |

## Events fra MusicCatalog (master)

Exchange `btb.music-catalog` (topic, durable).

| Event (klasse) | Routing key | Felter | Hvornår |
|---|---|---|---|
| `ReleaseSubmittedToQcEvent` | `music-catalog.release.submitted-to-qc` | `ReleaseId`, `Title`, `Version` (tekst, fx "Radio edit", nullable), `EAN` (nullable). **#37:** + `Revision` (int) | En release oprettes eller opdateres til `ReadyForQc`. Sendes ikke igen, hvis den allerede er `ReadyForQc`. |
| `ReleaseWithdrawnFromQcEvent` | `music-catalog.release.withdrawn-from-qc` | `ReleaseId` | `POST /api/Release/{id}/withdraw`, når status er `ReadyForQc` eller `InQc` (status → `Draft`), eller når en release slettes, som ikke er `Draft`, eller som har været indsendt (`Revision > 0`, fx en kladde, QC har returneret). |

`ReleaseId` er nøglen hos modtageren. EAN bruges ikke som nøgle, fordi den kan mangle eller være forkert og netop skal kunne rettes i QC.

## Regler for QC (forbrugeren af MusicCatalogs events)

Kø `quality-service.music-catalog` (durable) med dead-letter-kø `quality-service.music-catalog.dlq`. Manuel ack, prefetch 10.

| Situation | master | PR #37 |
|---|---|---|
| Indsendelse af en release, QC allerede har | Gør intet, ack (tjekker kun `ReleaseId`). En genindsendelse kan derfor ikke skelnes fra en dublet. | Ignoreres, hvis `Revision` ≤ den gemte. Højere `Revision` = genindsendelse. |
| Tilbagetrækning | Slet releasen i QC og ack. Findes den ikke, ack'es den også. | Status → `Withdrawn` og `withdrawnAt` sættes. Dokumentet og historikken bevares. Ukendt eller allerede trukket tilbage: ack. |
| Ukendt routing key, ugyldig JSON eller `null` | nack uden requeue → DLQ. | Som master. |
| Anden fejl (fx databasen nede) | Vent 5 s, nack med requeue. Efter 5 genleveringer → DLQ (quorum queue, `x-delivery-limit`, #40). | Som master. |

## Returevents fra QC (PR #37 sender, PR #35 modtager)

Exchange `btb.quality-control` (topic, durable). QC sender via sin egen outbox (indlejret i review-dokumentet i Mongo).

| Event (klasse) | Routing key | Felter |
|---|---|---|
| `ReleaseApprovedEvent` | `quality-control.release.approved` | `EventId`, `ReleaseId`, `Revision`, `OccurredAtUtc` |
| `ReleaseReturnedForFixesEvent` | `quality-control.release.returned-for-fixes` | `EventId`, `ReleaseId`, `Revision`, `OccurredAtUtc` |

`Revision` er den indsendelse, afgørelsen gælder. QC tæller ikke selv op.

## Regler for MusicCatalog (forbrugeren af returevents, PR #35)

Kø `gateway.quality-control` (durable) med dead-letter-kø `gateway.quality-control.dlq`. Manuel ack.

`Revision` ejes af MusicCatalog og stiger med 1 ved hver indsendelse (`Release.SubmitToQc()`), ikke ved tilbagetrækning. Afgørelsen går gennem aggregatet: `Release.ApplyQcDecision(revision, afgørelse)` accepterer kun, hvis releasen venter på QC (`ReadyForQc`/`InQc`), og `revision` er den aktuelle.

| Udfald | Svar |
|---|---|
| Afgørelsen anvendt | ack |
| Afvist af aggregatet (dublet eller ældre revision) | ack + log. Aldrig requeue, ellers kører beskeden i ring. |
| Ukendt release | ack + log |
| Ukendt routing key eller ugyldig payload | nack uden requeue → DLQ |
| `DbUpdateConcurrencyException` (xmin) | nack med requeue straks. Ved genleveringen hentes releasen igen, og aggregatet afgør. |
| Anden fejl (fx databasen nede) | vent 5 s, nack med requeue. Efter 5 genleveringer → DLQ (#40) |

Detaljerne står i ADR 0004 (*Retry*).

## Eksempel (master)

```json
{
  "eventId": "6f1c2a9e-3b7d-4e0a-9c55-1f2e8d4a7b10",
  "releaseId": "0b8e5d2c-77a4-4f6e-8a31-2c9d0e6f4a55",
  "title": "Vinterlys",
  "version": "Radio edit",
  "ean": "5701234567890"
}
```

## Ikke implementeret (plan)

- **Navne uden modtager** (`ReleaseSubmitted`/`ReleaseWithdrawn`, ADR 0001). Koden hedder stadig `…ToQc`/`…FromQc`.
- **Artist og type i payloaden** (ADR 0002).
- **Sekvensnummer pr. release** til rækkefølge. `Revision` stiger kun ved indsendelse, og tilbagetrækningen har ingen revision. Et sent withdraw kan derfor ikke genkendes som forældet (ADR 0003, konsekvenser).
- **`WithdrawRequested` → QC afgør** (gruppen 11/12). I dag markerer QC bare releasen som `Withdrawn`.
- **Øvre grænse for retries** og **trace-propagering** (`traceparent`) gennem outboxen.
