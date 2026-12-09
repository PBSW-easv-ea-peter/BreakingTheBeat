# Eventkontrakt: MusicCatalog ↔ QualityService

Udkast til issue #13. Afhænger af beslutningerne i #10, se `docs/Synopse_scope.md` (branch `docs/synopse-scope`).

Begrundelserne står i ADR'erne: [0001](adr/0001-events-er-faktum-ikke-kommandoer.md) (faktum), [0002](adr/0002-hybrid-payload-i-events.md) (payload) og [0003](adr/0003-eventid-og-version-pr-release.md) (idempotens og rækkefølge).

## Principper

1. **Events er faktum, ikke kommandoer.** Et event beskriver, hvad der er sket hos afsenderen, i datid. Navnet nævner ikke modtageren (`ReleaseSubmitted`, ikke `ReleaseSubmittedToQc`). Modtageren afgør selv, hvad eventet betyder for den.
   - Eksempel: Ved genindsendelse efter *Returned for fixes* sender MusicCatalog igen `ReleaseSubmitted`. QC ser selv i sit dokument, at releasen tidligere er afvist, og viser den under *Ready for re-check*. MusicCatalog kender ikke QC's statusser.
   - Kilde: Newman, *Building Microservices* (2. udg.), kap. 4, "Events and Messages" og "What's in an Event?" (s. 110–114).
2. **Hybrid payload.** Eventet bærer de felter, QC skal bruge til oversigten (titel, artist, type, EAN), så QC ikke kalder MusicCatalog synkront for at vise listen. Selve reviewet sker på et snapshot, og releasen er låst for redigering, mens den er i QC. Derfor kan oversigtsdataene ikke blive forældede under et review.
3. **At-least-once levering.** Outboxen kan sende det samme event flere gange. Modtageren skal være idempotent.
4. **Rækkefølge pr. release.** Events kan ankomme i forkert rækkefølge (fx ved retry). Hvert event bærer et versionsnummer pr. release.

## Fælles felter (envelope)

| Felt | Type | Formål |
|---|---|---|
| `EventId` | Guid | Entydigt pr. event. Er `OutboxMessage.Id`. Bruges til idempotens: modtageren gemmer behandlede id'er og springer dubletter over. |
| `EventType` | string | Fx `ReleaseSubmitted`. Er `OutboxMessage.Type`. |
| `SchemaVersion` | int | Kontraktens version. Starter på 1. Øges ved breaking changes. |
| `ReleaseId` | Guid | Nøglen hos modtageren. Ikke EAN, da EAN kan mangle eller blive rettet. |
| `Version` | long | Tæller pr. release, som øges i samme transaktion som ændringen. Bruges til rækkefølge. |
| `OccurredAtUtc` | DateTime | Hvornår det skete. Til audit og visning, **ikke** til rækkefølge (clock skew). |
| `ActorUserId` | Guid | Hvem udløste eventet. Kun id: navnet slås op ved visning. |

## Events fra MusicCatalog

| Event | Ekstra felter | Hvornår |
|---|---|---|
| `ReleaseSubmitted` | `Title`, `Artist`, `Type`, `EAN` (nullable), `ReleaseVersion` (nullable) | Releasen indsendes til kontrol, også ved genindsendelse. |
| `ReleaseWithdrawn` | – | Kunstneren trækker releasen tilbage eller sletter den, før den er færdigbehandlet. |

## Events fra QualityService (returevents)

Sendes via QC's egen outbox (samme mønster).

| Event | Ekstra felter | Hvornår |
|---|---|---|
| `ReviewStarted` | – | En reviewer åbner releasen. |
| `ReleaseApproved` | – | Releasen er godkendt. |
| `ReleaseRejected` | `Comment` (nullable) | Releasen sendes retur til rettelser. |

`Version` i returevents er QC's egen tæller pr. release.

## Regler for modtageren

1. Findes `EventId` allerede i ProcessedEvents → ack og gør intet (dublet).
2. Er `Version` ≤ den senest gemte version for `ReleaseId` → ack og gør intet (forældet).
3. Ellers: opdatér dokumentet **og** gem `EventId` i samme transaktion → ack bagefter.
4. Kan beskeden ikke behandles (fx ugyldig payload) → retry et begrænset antal gange → dead-letter-kø.

## Eksempel

```json
{
  "eventId": "6f1c2a9e-3b7d-4e0a-9c55-1f2e8d4a7b10",
  "eventType": "ReleaseSubmitted",
  "schemaVersion": 1,
  "releaseId": "0b8e5d2c-77a4-4f6e-8a31-2c9d0e6f4a55",
  "version": 3,
  "occurredAtUtc": "2026-12-09T14:32:10Z",
  "actorUserId": "a4d2f7c1-1e9b-4c8a-b0f3-5d6e7a8b9c01",
  "title": "Nattens lys",
  "artist": "Eksempelartist",
  "type": "Single",
  "ean": "5701234567890",
  "releaseVersion": null
}
```

## Åbent

- Hvor bor kontrakten i koden? Forslag: et lille delt projekt med kun records (fx `Contracts.Events`), så OutboxWorker ikke længere refererer til `Gateway.csproj`. Alternativt dokumentation alene, og hver service har sine egne records.
- `Version` kræver en kolonne pr. release i MusicCatalog (fx `QcSubmissionVersion`), som øges ved hver indsendelse.
- Skal tracks have egne events, eller følger de altid releasen? (#10: afhænger releasens status af tracks?)
