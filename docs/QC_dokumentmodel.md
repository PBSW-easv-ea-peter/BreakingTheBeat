# QC-dokumentmodel (MongoDB)

Dokumentmodellen for QualityService' review-data og audit-log (#15). Bygger på beslutningerne i #10, som står i `docs/Synopse_scope.md` (PR #30), og danner grundlag for DBD-synopsens punkt 1 (dokumentmodellering).

**Status:** Udkast. Indexes og repository mangler. Se [Åbne punkter](#åbne-punkter).

## Udgangspunkt: adgangsmønstre

Modellen er formet efter forespørgslerne, ikke efter normalisering.

| # | Hvem | Forespørgsel | Hyppighed |
|---|---|---|---|
| A1 | Quality controller | Liste over releases pr. status med titel, artist, type, EAN, indsendt og seneste note | Meget ofte |
| A2 | Quality controller | Hent én release med dens tracks, status og seneste kommentar pr. property | Ofte |
| A3 | Quality controller | Indsend review: status og kommentar pr. property | Ofte |
| A4 | Consumer | Event modtaget: opret eller opdatér release og tracks, markér ændringer | Ved hver indsendelse |
| A5 | Content creator | Læs review og kommentarer for én release | Af og til |
| A6 | Alle | Historik: hvad blev der sagt om en property, hvornår og af hvem | Sjældent |

## Collections

To collections: `releases` og `tracks`. Typen er givet af collectionen, så `_id` er blot ID'et fra MusicCatalog.

### `tracks`

```js
{
  _id: UUID("..."),              // TrackId fra MusicCatalog
  title: "Song",
  version: "Radio edit",         // domæne-version; en ny version er et nyt track
  currentRevision: 3,            // seneste revision modtaget fra MusicCatalog
  approvedRevision: null,        // revisionen, der blev godkendt; null indtil da (se beslutning 1)
  properties: {
    isrc: [                      // historik for denne property, kun $push
      { revision: 1, status: "Rejected", comment: "Ugyldigt format", by: "u-12", at: ISODate("1998-11-25") },
      { revision: 2, status: "Rejected", comment: "Igen ugyldigt",   by: "u-07", at: ISODate("1998-11-27") }
    ],                           // seneste post har revision 2 < 3: ændret siden sidste review
    title: [
      { revision: 1, status: "Approved", by: "u-12", at: ISODate("1998-11-25") }
    ]
  }
}
```

### `releases`

```js
{
  _id: UUID("..."),              // ReleaseId fra MusicCatalog
  title: "Album", version: null, artist: "Artist", type: "Album", ean: "...",
  submittedAt: ISODate("..."),
  currentRevision: 3,
  approvedRevision: null,
  status: "ReadyForRecheck",     // afledt værdi, se beslutning 2
  tracks: [                      // reference med fastlåst revision, se beslutning 1
    { trackId: UUID("..."), revision: 3 },   // nyt track, under review
    { trackId: UUID("..."), revision: 1 }    // genbrugt, allerede godkendt
  ],
  properties: { /* samme mønster som tracks */ },
  outbox: []                     // returevents, der venter på at blive publiceret, se beslutning 5
}
```

## Beslutninger

### 1. Tracks ejer deres godkendelse, knyttet til en revision
Et tracks godkendelse ligger i track-dokumentet og gælder for **(TrackId, Revision)**. En release refererer til tracks med den revision, den bruger.

**Begrundelse:** Et track kan genbruges i flere releases (fx greatest hits). Ét sted for godkendelsen betyder, at et uændret, genbrugt track ikke skal reviewes igen. Når godkendelsen er knyttet til revisionen, påvirker en ændring efter godkendelse ikke releases, der peger på den gamle revision.

**MVP-regel:** Godkendte tracks er låst i MusicCatalog, og en ændring betyder et nyt track (synopse-scope, beslutning 5). Et track godkendes derfor højst én gang, og `approvedRevision` er én værdi, ikke en liste. Det samme gælder releasen, så længe en godkendt release ikke kan redigeres.

**Afgrænsning:** Referencen med fastlåst revision på releasen er ikke nødvendig i MVP'en, men den bevares. Den gør modellen klar til versionering af tracks, som det rigtige system har, uden at dokumenterne skal ændres. Kun `approvedRevision` skal tilbage til en liste.

**Pris:** A2 kræver to opslag: releasen og derefter `tracks` med `{ _id: { $in: [...] } }`.

### 2. Release-status gemmes som afledt værdi
`releases.status` gemmes på dokumentet og beregnes ud fra releasens egne properties og dens tracks' godkendelser. Det sker med en idempotent genberegning (`RecomputeReleaseStatus`).

**Begrundelse:** A1 er den hyppigste forespørgsel og skal kunne filtrere på status med et index. At beregne status ved hver læsning ville gøre den hyppigste forespørgsel til den dyreste.

**Konsistens:** Et review kan opdatere både tracks og releasen, og det er flere dokumenter. MongoDB's multi-dokument-transaktioner kræver et replica set, og compose kører standalone. I stedet opdateres tracks først, og derefter genberegnes releasen. Fejler genberegningen, kan den køres igen uden risiko.

**Fan-out:** Et track reviewes kun på den release, det blev oprettet på. Genbrugte tracks er altid godkendte, så et review rammer præcis én release.

### 3. Historik pr. property, kun tilføjelser
Hver property har en liste med alle review-poster: `revision`, `status`, `comment`, `by` (bruger-ID) og `at`. Poster tilføjes med `$push` og ændres eller slettes aldrig.

**Begrundelse:**
- Den **seneste** post er det sidste element og kan hentes alene med `{ $slice: -1 }`. A2 behøver ingen separat kopi af den nuværende tilstand.
- **Tidligere** poster er resten af listen. Det er grundlaget for dropdownen med tidligere kommentarer på review-siden.
- **Audit-log uden duplikering:** Historikken er selve dataene.
- **Atomisk:** Et review er ét `updateOne` med flere `$push`, og skrivning til ét dokument er atomisk i MongoDB.
- **"Ændret siden sidste review":** Har den seneste post en lavere `revision` end `currentRevision`, er propertyen ikke reviewet i den nye revision og skal markeres.

**GDPR:** `by` er et bruger-ID. Navnet slås op ved visning.

### 4. `_id` er ID'et fra MusicCatalog
`ReleaseId` og `TrackId` bruges som `_id`.

**Begrundelse:** Consumeren laver upsert på `_id`. Et event, der modtages to gange (RabbitMQ leverer at-least-once), rammer det samme dokument, og der opstår ingen dublet. Med `ObjectId` skulle dubletter håndteres separat.

**Dubletter:** Upsert'en filtrerer på `currentRevision: { $lt: event.revision }`. Har dokumentet allerede samme eller en højere revision, giver upsert'en en duplicate key-fejl, og consumeren tolker den som "allerede behandlet". Det dækker også genbrugte tracks: de kommer med i en ny releases event med deres gamle revision og bliver ikke ændret.

**Rækkefølge:** Events for samme release kan ikke komme i forkert rækkefølge. Releasen er låst under QC og kan først indsendes igen, når QC har sendt den retur. Til den tid har QC allerede behandlet den forrige indsendelse. Filteret beskytter alligevel mod det.

**Guid:** MusicCatalog bruger `Guid`. `MongoDB.Driver` 3.x kræver en angivet repræsentation:
`BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));`

### 5. Outbox for returevents, indlejret på releasen
Når en release bliver `Approved` eller `ReturnedForFixes`, skal MusicCatalog have besked med `ReleaseApproved` eller `ReleaseReturnedForFixes` (synopse-scope, beslutning 4). Eventet skal skrives atomisk sammen med statusændringen. Ellers kan QC godkende, uden at kataloget nogensinde hører om det.

`RecomputeReleaseStatus` sætter `status` og laver `$push` af eventet til `outbox` i **samme** `updateOne`:

```js
db.releases.updateOne(
  { _id: releaseId, status: { $ne: "Approved" } },   // kun ved en reel statusændring
  {
    $set:  { status: "Approved", approvedRevision: 3 },
    $push: { outbox: { id: UUID("..."), type: "ReleaseApproved", revision: 3, at: ISODate("...") } }
  }
)
```

En publisher finder releases med en ikke-tom `outbox`, publicerer hver post til RabbitMQ og fjerner den derefter med `$pull` på `id`.

**Begrundelse:** Skrivning til ét dokument er atomisk, så hverken transaktioner eller et replica set er nødvendige (se beslutning 2). Atomiciteten opnås gennem modellering.

**Idempotens:**
- Filteret `status: { $ne: ... }` sikrer, at en genberegning, der køres igen, ikke lægger eventet i outboxen to gange.
- Går publisheren ned mellem publicering og `$pull`, publiceres posten igen. Det er at-least-once, og consumeren i MusicCatalog ignorerer dubletten på `Revision`. `id` kan bruges som message-id.

**Pris:**
- Publisheren skal kunne finde dokumenter med ventende events. Det kræver et partial index på `outbox`.
- Outboxen er spredt ud over release-dokumenterne i stedet for at ligge i én collection. Det gør den sværere at overvåge.

## Afvejninger og grænsetilfælde

- **Tidslinje på tværs af properties** ("hvad skete der i reviewet d. 25/11?") kræver, at alle properties' lister samles og sorteres på `at`. Det accepteres, fordi A6 er sjældent.
- **Dokumentstørrelse (tænkt grænsetilfælde, bygges ikke):** MongoDB tillader højst 16 MB pr. dokument. Med ca. 300 bytes pr. post svarer det til ca. 50.000 poster på ét track eller én release. Skulle grænsen nås efter flere års konflikt, er løsningen *outlier pattern*: overflow-dokumenter med `parentId` til hoveddokumentet, som kan hentes i én forespørgsel.
- **Autorisation flytter til applikationen:** Postgres håndhævede rettigheder i databasen (`SET ROLE` og grants pr. rolle). I MongoDB logger QC ind som én app-bruger med `readWrite` på `QualityControl`. Rolle-tjek sker kun i QC's kode.
- **Låst under QC:** En release og dens tracks kan ikke redigeres fra indsendelse til QC's afgørelse (synopse-scope, beslutning 3). Den version, QC reviewer, er derfor altid den aktuelle. En ny `Revision` kommer først ved næste indsendelse.

## Åbne punkter

- [ ] Gemmes `latestNote` på releasen til A1, opdateret i samme skrivning?
- [ ] Hvad er en property: hvert felt (titel, ISRC, varighed, artwork, lydfil) eller grupper (metadata, lyd, cover)?
- [ ] Indexes til A1, A2, A4 og outbox-publisheren.
- [ ] Repository i QC: opret, opdatér og hent.
