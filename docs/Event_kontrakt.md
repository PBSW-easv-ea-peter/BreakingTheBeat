# Eventkontrakt: MusicCatalog ↔ QualityService

Udkast til issue #13 og #20. Følger beslutningerne i `docs/Synopse_scope.md` (PR #30) og `docs/QC_dokumentmodel.md` (PR #33).

Begrundelserne står i ADR'erne: [0001](adr/0001-events-er-faktum-ikke-kommandoer.md) (faktum), [0002](adr/0002-hybrid-payload-i-events.md) (payload), [0003](adr/0003-eventid-og-revision-pr-release.md) (idempotens og revision) og [0004](adr/0004-qc-afgoerelse-er-endelig-pr-revision.md) (én endelig afgørelse pr. revision).

## Principper

1. **Events er faktum, ikke kommandoer.** Et event beskriver, hvad der er sket hos afsenderen, i datid. Navnet nævner ikke modtageren (`ReleaseSubmitted`, ikke `ReleaseSubmittedToQc`). Modtageren afgør selv, hvad eventet betyder for den.
   - Eksempel: Ved genindsendelse efter *Returned for fixes* sender MusicCatalog igen `ReleaseSubmitted` med en ny `Revision`. QC ser selv i sit dokument, at releasen tidligere er afvist, og viser den under *Ready for re-check*. MusicCatalog kender ikke QC's statusser.
   - Kilde: Newman, *Building Microservices* (2. udg.), kap. 4, "Events and Messages" og "What's in an Event?" (s. 110–114).
2. **Hybrid payload.** Eventet bærer de felter, QC skal bruge til oversigten (titel, version, EAN), så QC ikke kalder MusicCatalog synkront for at vise listen. Releasen er låst for redigering, mens den er i QC, så oversigtsdataene kan ikke blive forældede under et review.
3. **At-least-once levering.** Outboxen kan sende det samme event flere gange. Modtageren skal være idempotent.
4. **Revision ejes af MusicCatalog.** `Revision` er en tæller pr. release, der stiger med 1 ved hver indsendelse, i samme transaktion som indsendelsen. Den betyder "hvilken indsendelse". QC tæller ikke selv op: Returevents refererer til den revision, afgørelsen gælder. (To tællere i hver sin database virker kun, så længe siderne skiftes til at handle. Ved fx withdraw kan begge tælle op fra samme tal.)
5. **Én endelig afgørelse pr. revision.** QC sender præcis én afgørelse pr. indsendelse og kan ikke fortryde den. Er creatoren uenig, indsendes releasen igen (ny revision). Når releasen er godkendt, er en ændring et *takedown*, som er uden for scope.

## Fælles felter (envelope)

| Felt | Type | Formål |
|---|---|---|
| `EventId` | Guid | Entydigt pr. event. Er outbox-rækkens id og sendes som `MessageId` i RabbitMQ. Til logning og tracing. QC genkender dubletter på `ReleaseId` + `Revision`, ikke på `EventId` (se Regler for QC). |
| `ReleaseId` | Guid | Nøglen hos modtageren. Ikke EAN, da EAN kan mangle eller blive rettet. |
| `Revision` | int | MusicCatalogs indsendelsestæller for releasen (princip 4). |
| `OccurredAtUtc` | DateTime | Hvornår det skete. Til audit og visning, **ikke** til rækkefølge (clock skew). |

Eventtypen bestemmes af routing key og klasse, så den står ikke i payloaden.

## Events fra MusicCatalog

Exchange `btb.music-catalog` (topic, durable). Navnene i koden på master er `ReleaseSubmittedToQcEvent` og `ReleaseWithdrawnFromQcEvent` (se Åbent).

| Event | Ekstra felter | Hvornår |
|---|---|---|
| `ReleaseSubmitted` | `Title`, `Version` (fx "Radio edit", nullable), `EAN` (nullable) | Releasen indsendes til kontrol, også ved genindsendelse. `Revision` er steget. |
| `ReleaseWithdrawn` | – | Releasen trækkes tilbage eller slettes, før den er færdigbehandlet (se Åbent). |

## Events fra QualityService (returevents)

Exchange `btb.quality-control` (topic, durable). Sendes via QC's egen outbox.

| Event | Routing key | Ekstra felter | Hvornår |
|---|---|---|---|
| `ReleaseApproved` | `quality-control.release.approved` | – | Releasen er godkendt. |
| `ReleaseReturnedForFixes` | `quality-control.release.returned-for-fixes` | – | Releasen sendes retur til rettelser. Kommentaren bliver i QC. |

`OccurredAtUtc` er tidspunktet for afgørelsen (#30's `ApprovedAt`/`ReturnedAt`).

MusicCatalog oversætter selv til sine statusser (princip 1): `ReleaseApproved` → `Approved`, `ReleaseReturnedForFixes` → `Rejected`.

## Regler for MusicCatalog (forbrugeren af returevents)

Afgørelsen går gennem aggregatet: `Release.ApplyQcDecision(revision, afgørelse)` accepterer kun, hvis releasen venter på QC (`ReadyForQc`/`InQc`), og `revision` er den aktuelle.

| Resultat | Betydning | Handling |
|---|---|---|
| Accepteret | Afgørelsen er brugt. | gem → ack |
| Afvist af aggregatet | Dublet (status er allerede afgjort) eller afgørelse på en ældre revision. | ack og log. **Ikke** requeue, ellers kører beskeden i ring. |
| `DbUpdateConcurrencyException` | En anden replika skrev imellem. | nack med requeue straks. Ved genleveringen hentes releasen igen, og aggregatet afgør (ADR 0004). |
| Ugyldig payload eller ukendt routing key | Fejlen er i beskeden. | nack uden requeue → dead-letter-kø. |
| Forbigående fejl (fx DB nede) | – | vent 5 s, nack med requeue. Ingen øvre grænse (ADR 0004, *Retry*). |

Hvorfor concurrency token: Med flere forbruger-replikaer kan "hent, kald metode, gem" give *lost update*. `Release` har Postgres' `xmin` som concurrency token, så EF Core kun gemmer, hvis rækken er uændret siden læsningen (optimistic concurrency, se ADR 0004).

Hvorfor ingen ProcessedEvents-tabel her: Status + revision afgør entydigt, om afgørelsen allerede er brugt, så EventId er ikke nødvendigt til idempotens hos MusicCatalog.

## Regler for QC (forbrugeren af MusicCatalogs events)

1. Er `Revision` ≤ den senest gemte for `ReleaseId` → ack og gør intet (dublet eller forældet).
2. Ellers: opdatér dokumentet → ack bagefter.
3. Forbigående fejl (fx databasen nede) → requeue, ingen øvre grænse. Ugyldig besked → dead-letter-kø.

## Eksempel

```json
{
  "eventId": "6f1c2a9e-3b7d-4e0a-9c55-1f2e8d4a7b10",
  "releaseId": "0b8e5d2c-77a4-4f6e-8a31-2c9d0e6f4a55",
  "revision": 3,
  "occurredAtUtc": "2026-12-13T14:32:10Z"
}
```

## Åbent (gruppemøde man 14/12)

- **Navne:** Koden på master hedder `ReleaseSubmittedToQc` / `ReleaseWithdrawnFromQc`, der nævner modtageren (strider mod ADR 0001). Omdøbes, eller accepteres det som kendt afvigelse i synopsen?
- **Withdraw:** #30 siger "ingen tilbagetrækning", men gruppen besluttede 11/12 at beholde den som `WithdrawRequested` → QC afgør. Med princip 5 bliver "withdraw accepteret" blot en tredje endelig afgørelse fra QC. Kun design i synopsen, eller implementeres det?
- **Revision i MusicCatalog:** `Release` har ingen `Revision`-kolonne endnu. Kræver en migration, og at indsendelsen tæller op.
- **Tracks:** #33 har også Revision pr. track. Returevents gælder hele releasen.
