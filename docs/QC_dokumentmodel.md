# QC-dokumentmodel (MongoDB)

Dokumentmodellen for QualityService' review-data og audit-log (#15). Bygger på beslutningerne i #10, som står i `docs/Synopse_scope.md` (PR #30), og danner grundlag for DBD-synopsens punkt 1 (dokumentmodellering).

**Status:** Modellen er klar. Repository mangler. Se [Åbne punkter](#åbne-punkter).

## Udgangspunkt: adgangsmønstre

Modellen er formet efter forespørgslerne, ikke efter normalisering.

| # | Hvem | Forespørgsel | Hyppighed |
|---|---|---|---|
| A1 | Quality controller | Liste over releases pr. status med titel, artist, type, EAN, indsendt og seneste note | Meget ofte |
| A2 | Quality controller | Hent én release med dens tracks, status og seneste kommentar pr. property | Ofte |
| A3 | Quality controller | Indsend review: godkendt eller afvist og kommentar pr. property | Ofte |
| A4 | Consumer | Event modtaget: opret eller opdatér release og tracks, markér ændringer | Ved hver indsendelse |
| A5 | Content creator | Læs review og kommentarer for én release | Af og til |
| A6 | Alle | Historik: hvad har en property indeholdt, og hvad blev der sagt om den hvornår | Sjældent |

## Collections

To collections: `releases` og `tracks`. Typen er givet af collectionen, så `_id` er blot ID'et fra MusicCatalog.

### `tracks`

```js
{
  _id: UUID("..."),              // TrackId fra MusicCatalog
  currentRevision: 3,            // seneste revision modtaget fra MusicCatalog
  approvedRevision: null,        // revisionen, der blev godkendt; null indtil da (se beslutning 1)
  properties: {                  // se beslutning 3 og 6
    isrc: [
      { content: "DKABC24",      revision: 1, reviewedAt: ISODate("1998-11-25"), approved: false, comment: "Ugyldigt format" },
      { content: "DKABC240001",  revision: 2, reviewedAt: ISODate("1998-11-27"), approved: false, comment: "Mangler et ciffer" },
      { content: "DKABC2400001", revision: 3, reviewedAt: null,                  approved: null }   // afventer
    ],
    title: [
      { content: "Song",         revision: 1, reviewedAt: ISODate("1998-11-25"), approved: true }  // uændret siden
    ],
    duration: [ /* ... */ ], genre: [ /* ... */ ], contributors: [ /* ... */ ]
  }
}
```

### `releases`

```js
{
  _id: UUID("..."),              // ReleaseId fra MusicCatalog
  type: "Album",                 // vises i A1, reviewes ikke
  submittedAt: ISODate("..."),
  currentRevision: 3,
  approvedRevision: null,
  status: "ReadyForRecheck",     // afledt værdi, se beslutning 2
  latestNote: { comment: "Mangler et ciffer", at: ISODate("1998-11-27") },  // afledt værdi, se beslutning 8
  tracks: [                      // reference med fastlåst revision, se beslutning 1
    { trackId: UUID("..."), revision: 3 },   // nyt track, under review
    { trackId: UUID("..."), revision: 1 }    // genbrugt, allerede godkendt
  ],
  properties: { /* samme mønster som tracks, se beslutning 6 */ },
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
`releases.status` gemmes på dokumentet og beregnes ud fra releasens egne properties og dens tracks' godkendelser. Det sker med en idempotent genberegning (`RecomputeReleaseStatus`). Releasen er godkendt, når den seneste post i alle dens properties har `approved: true`, og alle dens tracks er godkendt i den fastlåste revision.

**Begrundelse:** A1 er den hyppigste forespørgsel og skal kunne filtrere på status med et index. At beregne status ved hver læsning ville gøre den hyppigste forespørgsel til den dyreste.

**Konsistens:** Et review kan opdatere både tracks og releasen, og det er flere dokumenter. MongoDB's multi-dokument-transaktioner kræver et replica set, og compose kører standalone. I stedet opdateres tracks først, og derefter genberegnes releasen. Fejler genberegningen, kan den køres igen uden risiko.

**Fan-out:** Et track reviewes kun på den release, det blev oprettet på. Genbrugte tracks er altid godkendte, så et review rammer præcis én release.

**Tilbagetrækning:** Når MusicCatalog trækker en release tilbage eller sletter den, sættes `status: "Withdrawn"` og `withdrawnAt`. Dokumentet slettes ikke, så historikken bevares (poster må kun tilføjes, #10), fx til statistik over hyppige fejl. Poster, der stadig ventede, får `withdrawnAt` og er lukket uden afgørelse. En ny indsendelse giver derfor nye ventende poster, også hvis indholdet er det samme. Den nulstiller releasens `withdrawnAt`, mens posternes `withdrawnAt` bevares som historik.

### 3. Hver property er sin egen historik
Hver property er en liste af poster. En post er ét indhold, som det kom fra MusicCatalog, og QC's afgørelse om det:

| Felt | Betydning |
|---|---|
| `content` | Værdien fra eventet |
| `revision` | Den indsendelse, værdien kom med |
| `reviewedAt` | Hvornår den blev reviewet. `null` betyder, at den afventer review |
| `approved` | `true` for godkendt, `false` for afvist, `null` mens den afventer |
| `comment` | Påkrævet ved afvisning, valgfri ved godkendelse |
| `withdrawnAt` | Sættes, hvis releasen blev trukket tilbage, mens posten afventede review. Posten er lukket uden afgørelse |

**Consumeren** sammenligner hver property i eventet med den seneste post:

| Eventets værdi i forhold til seneste post | Seneste post er | Handling |
|---|---|---|
| Forskellig | reviewet | `$push` ny post, der afventer |
| Ens | godkendt | intet, forbliver godkendt |
| Ens | afvist | `$push` ny post, der afventer (ikke rettet, skal reviewes igen) |
| Ens | afventer | intet (dublet-event) |

"Forskellig, mens seneste post afventer" kan ikke ske, fordi releasen er låst under QC. Reglen sikrer, at en property højst har én post, der afventer.

**Review (A3)** udfylder den post, der afventer, i alle properties i ét `updateOne`:

```js
db.tracks.updateOne(
  { _id: trackId },
  { $set: {
      "properties.isrc.$[p].reviewedAt":  ISODate("..."),
      "properties.isrc.$[p].approved":    false,
      "properties.isrc.$[p].comment":     "Landekode mangler",
      "properties.title.$[p].reviewedAt": ISODate("..."),
      "properties.title.$[p].approved":   true
  } },
  { arrayFilters: [ { "p.reviewedAt": null } ] }
)
```

**Begrundelse:**
- **Audit-log uden duplikering:** Listen viser både, hvad creatoren ændrede (nyt `content`), og hvad QC besluttede. En afløser for den QC-ansvarlige kan se hele forløbet for et track eller en release på ét sted.
- **"Ændret siden sidste review"** er præcist pr. felt: consumeren skubber kun en ny post, hvis værdien er ændret. Revisionen alene ville markere alle properties ved en ny indsendelse.
- **Seneste post** er det sidste element og hentes med `{ $slice: -1 }`. Det giver værdien, der skal vises, og den seneste kommentar (A2) uden en separat kopi af den nuværende tilstand.
- **Atomisk:** Både consumerens `$push` og reviewets `$set` er ét `updateOne` på ét dokument.

**Afvejning, skrives kun én gang i stedet for kun tilføjelser:** En post oprettes ved eventet og udfyldes ved review, så den ændres én gang. `arrayFilters` matcher kun poster med `reviewedAt: null`. En reviewet post kan derfor ikke overskrives, heller ikke ved et dobbelt indsendt review. Alternativet var separate poster for indhold og afgørelse. Det ville være rent tilføjelse, men det ville kræve, at de to blev parret ved læsning.

**Dataminimering (GDPR):** Posterne gemmer ikke, hvem der reviewede. Virksomheden har én QC-ansvarlig, og ingen proces kræver, at et review kan henføres til en person. Får QC flere medarbejdere, kan `by` (bruger-ID) tilføjes på nye poster uden migrering, fordi dokumenterne ikke deler et fast skema. Ældre poster har så ikke feltet. I en relationel model ville det kræve en ny kolonne og en beslutning om de eksisterende rækker.

### 4. `_id` er ID'et fra MusicCatalog
`ReleaseId` og `TrackId` bruges som `_id`.

**Begrundelse:** Consumeren laver upsert på `_id`. Et event, der modtages to gange (RabbitMQ leverer at-least-once), rammer det samme dokument, og der opstår ingen dublet. Med `ObjectId` skulle dubletter håndteres separat.

**Dubletter:** Consumeren læser dokumentet, finder de properties, der skal have en ny post (beslutning 3), og skriver med filteret `currentRevision: { $lt: event.revision }`. Har dokumentet allerede samme eller en højere revision, sker der intet. Ved et nyt dokument giver upsert'en en duplicate key-fejl, og consumeren tolker den som "allerede behandlet". Filteret beskytter også mod, at to consumere behandler samme event samtidig mellem læsning og skrivning. Genbrugte tracks kommer med i en ny releases event med deres gamle revision og bliver ikke ændret.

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
    $set:  { status: "Approved", approvedRevision: 3, latestNote: { comment: "...", at: ISODate("...") } },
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

### 6. Properties: hvert felt, fra en fast liste
Hvert felt, der kan reviewes, er sin egen property. Listen er fast og defineres af QC:

| Release | Track |
|---|---|
| `title`, `version`, `ean`, `releaseDate`, `genre`, `language`, `contributors`, `trackList` | `title`, `version`, `isrc`, `duration`, `genre`, `metadataLanguage`, `audioLanguage`, `contributors` |

- `trackList` er releasens struktur: volumes, tracks og tracknumre. Den hører til releasen og ikke til et track. Ændres rækkefølgen, markeres den som ændret efter samme regel som andre properties.
- `genre` og sprog gemmes som det viste navn, ikke som ID. QC skal vise værdien uden at slå op i MusicCatalog.
- `contributors` er én property med en liste som `content` (navn og rolle). Listen sorteres i eventet, så sammenligningen ikke giver et falsk "ændret" ved en anden rækkefølge.

**Begrundelse:**
- Den QC-ansvarlige kommenterer på konkrete felter ("ISRC mangler landekode"). Med grupper som "metadata" skulle feltet angives i fritekst.
- Præcis markering af ændringer (beslutning 3) kræver, at det, der markeres, er et felt.
- At reviewe hver bidragyder for sig er for detaljeret til MVP'en.

**Forudsætning:** Eventet skal bære alle felter på listen (synopse-scope, beslutning 7). Ellers skulle QC kalde MusicCatalog synkront for at vise, hvad der skal reviewes.

**Visningsfelter:** Titel, EAN og artist i A1 hentes fra den seneste post i de tilsvarende properties med `$slice: -1`. De kopieres ikke til topniveau. Kun `type`, som ikke reviewes, ligger på topniveau.

**Afgrænsning:**
- **Cover og booklet** har sektioner på den eksisterende review-side, men MusicCatalog har ingen assets (`HasCover` og `HasBooklet` er sat til `false` i koden). De er ikke med på listen.
- **Review-siden** reviewer i dag alle tracks samlet med én godkendelse og én kommentar. Modellen kræver review pr. track og pr. property, fordi godkendelse pr. track er forudsætningen for genbrug (beslutning 1). Modellen er målet. Siden bygges kun om, hvis der er tid.

### 7. Indexes
Ud over `_id`, som altid er indekseret, er der to indexes:

| # | Forespørgsel | Index |
|---|---|---|
| A1 | `releases` filtreret på `status`, sorteret på `submittedAt` | `{ status: 1, submittedAt: 1 }` |
| A2 | Release på `_id`, tracks med `_id: { $in: [...] }` | `_id` |
| A3, A4, A5 | Opdatering og læsning på `_id` | `_id` |
| A6 | Inde i ét dokument | Intet |
| Outbox | Releases med ventende events | Partial index på `outbox.id` |

```js
db.releases.createIndex({ status: 1, submittedAt: 1 })

db.releases.createIndex(
  { "outbox.id": 1 },
  { partialFilterExpression: { "outbox.id": { $exists: true } } }
)
// publisher: db.releases.find({ "outbox.id": { $exists: true } })
```

**Begrundelse:**
- **A1:** Feltet med lighedsfilteret står først og sorteringsfeltet bagefter (ESR: Equality, Sort, Range). Køen for én status kan så læses i den rigtige rækkefølge direkte fra indexet uden sortering i hukommelsen. Et index på `status` alene har lav selektivitet, fordi der kun er fire værdier, og der skulle stadig sorteres.
- **Outbox:** Et partial index indeholder kun dokumenter, der matcher filteret. Det er næsten altid tomt og koster derfor næsten intet at vedligeholde. Publisherens forespørgsel skal gentage filteret, ellers kan MongoDB ikke bruge indexet.
- **Ingen ekstra indexes på `tracks`:** Alle opslag sker på `_id`.

**Pris:** Hvert index gør skrivninger (A3 og A4) dyrere. To ekstra indexes dækker alle læsninger, så der er ikke flere. Ved MVP'ens datamængder ville en fuld gennemgang af collectionen være lige så hurtig. Indexene er valgt efter adgangsmønstrene, ikke efter den nuværende datamængde.

### 8. `latestNote` gemmes som afledt værdi
Køen (A1) viser den seneste QC-kommentar for hver release. Den gemmes som `latestNote: { comment, at }` på releasen.

**Begrundelse:** Uden feltet skulle køen for hver release læse alle releasens properties, hente alle dens tracks fra `tracks` og finde den nyeste kommentar på tværs af dem. Med 40 releases á 12 tracks er det omkring 500 dokumenter for at vise 40 korte tekster i den hyppigste forespørgsel. Det er samme begrundelse som for `status` (beslutning 2, *computed pattern*).

**Hvordan:** `RecomputeReleaseStatus` læser allerede releasen og dens tracks efter hvert review. Den finder den nyeste kommentar og sætter `latestNote` i samme `updateOne` som `status` (se beslutning 5). Et færdigt review skifter altid status til `Approved` eller `ReturnedForFixes`, så filteret `status: { $ne: ... }` springer aldrig opdateringen over.

**Hvorfor ikke en samlet note pr. review:** Review-siden har kun kommentarer pr. property og intet felt til en samlet besked. En samlet note ville kræve et nyt felt i UI'et.

## Afvejninger og grænsetilfælde

- **Tidslinje på tværs af properties** ("hvad skete der i reviewet d. 25/11?") kræver, at alle properties' lister samles og sorteres på `reviewedAt`. Det accepteres, fordi A6 er sjældent.
- **Dokumentstørrelse (tænkt grænsetilfælde, bygges ikke):** MongoDB tillader højst 16 MB pr. dokument. Med ca. 300 bytes pr. post svarer det til ca. 50.000 poster på ét track eller én release. Skulle grænsen nås efter flere års konflikt, er løsningen *outlier pattern*: overflow-dokumenter med `parentId` til hoveddokumentet, som kan hentes i én forespørgsel.
- **Autorisation flytter til applikationen:** Postgres håndhævede rettigheder i databasen (`SET ROLE` og grants pr. rolle). I MongoDB logger QC ind som én app-bruger med `readWrite` på `QualityControl`. Rolle-tjek sker kun i QC's kode.
- **Låst under QC:** En release og dens tracks kan ikke redigeres fra indsendelse til QC's afgørelse (synopse-scope, beslutning 3). Den version, QC reviewer, er derfor altid den aktuelle. En ny `Revision` kommer først ved næste indsendelse.
- **Valideringen ligger i applikationen:** At `comment` er påkrævet ved afvisning, håndhæves i QC's kode. En `$jsonSchema`-validator på collectionen kunne håndhæve det i databasen, men det er fravalgt i MVP'en.

## Åbne punkter

- [ ] Repository i QC: opret, opdatér og hent.
