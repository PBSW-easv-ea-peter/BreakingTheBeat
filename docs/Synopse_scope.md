# Synopse-scope: SI og DBD

Fælles udgangspunkt for gruppen: hvad vi bygger, og hvad vi undersøger i hver synopse. Problemformuleringerne er **forslag** og skal omskrives med egne ord.

Undervisningskommentar: hver synopse skal begrænses til **2-3 undersøgelsespunkter**.

## Fælles kontekst

**Udgangspunkt:** `master` med PR #4 (QualityService) og #5 (api-gateway). PR #3 (Flyway) mangler merge. PR #7-#9 (yderligere udskillelser) er uden for synopsernes scope.

**Arkitektur efter ændringen:**
```
Gateway (monolit, MusicCatalog-modul, SQL)
  └─ OutboxMessage (samme transaktion som ændringen)
        └─► OutboxWorker ──► RabbitMQ ──► QualityService (MongoDB)
                                               └─ outbox ──► RabbitMQ ──► consumer i MusicCatalog
                                                                          (Approved / ReturnedForFixes)
```

### Backend-flow
1. En content creator trykker "submit for review" i MusicCatalog. Releasen og dens tracks låses (`ReadyForQc`), og en outbox-række skrives i samme transaktion.
2. OutboxWorker læser outboxen og publicerer et event til RabbitMQ.
3. QC konsumerer eventet og opretter eller opdaterer dokumentet for det pågældende track eller den pågældende release.
4. Når en reviewer indsender et review, opdaterer QC dokumentet og tilføjer audit-poster (bruger, status, tidspunkt, kommentar pr. property).
5. Når QC har afgjort releasen, skriver QC et returevent til sin outbox. MusicCatalog konsumerer det og sætter status til `Approved` eller `Rejected`. Ved `Rejected` låses releasen op, så den kan rettes og indsendes igen.

### Frontend-flow
- **Oversigt:** QC-dokumenter med status *Awaiting QC*, *Ready for re-check* eller *Returned for fixes* vises i hver sin fane. Fra MusicCatalog: titel, artist, type, EAN. Fra QC: status, indsendt, seneste QC-note.
- **Review:** henter releasen/tracket og QC-dokumentet, markerer det, der ikke er godkendt eller er ændret siden sidste review, og viser den seneste kommentar. Revieweren godkender eller kommenterer og indsender.

### Dokumentmodel (besluttet)
Separate dokumenter for releases og tracks, fordi et track kan indgå i mange releases. Reviews og audit-poster indlejres i dokumentet.

## SI: Systemintegration

**Formål:** Udforske kommunikationen mellem services, når de trækkes ud af en monolit.

**Forslag til problemformulering:**
> Hvordan kan kommunikationen mellem en monolit og en udskilt service ændres fra synkron HTTP til asynkron, broker-baseret integration, og hvilke konsekvenser har det for robusthed og kobling?

**Undersøgelsespunkter (vælg 2-3):**
1. **Robusthed: synkron HTTP vs. broker.** Hvad sker der, når QC, RabbitMQ eller OutboxWorker er nede? Hvordan håndteres at-least-once-levering (idempotens, dubletter, rækkefølge)? *Forsøg:* stop containere under indsendelse, mål om events går tabt eller bliver behandlet to gange.
2. **Kontrakt og kobling.** Eventdesign: sender MusicCatalog et faktum ("release indsendt") eller en status til modtageren? Hvor meget data skal eventet bære (kun ID eller event-carried state transfer)? Hvordan versioneres kontrakten? I dag deler OutboxWorker kode med `Gateway`. Med returevents (beslutning 4) er der en kontrakt i hver retning. *Forsøg:* ændr eventet og se, hvad der går i stykker.
3. **Sikkerhed mellem services** *(kandidat til at skære fra).* Service-identitet over for broker og services. `X-Worker-Key` valideres ikke i dag og giver en anden DB-rolle.

## DBD: Databaser

**Formål:** CQRS, hvor MusicCatalog (SQL) er skrivesiden og QC's MongoDB-dokumenter er en projektion, der opdateres fra events.

**Forslag til problemformulering:**
> Hvordan kan en dokumentbaseret læsemodel i MongoDB, opdateret asynkront fra en relationel skrivemodel, understøtte QC-flowet, og hvilke konsekvenser har det for konsistens og datamodellering?

**Undersøgelsespunkter (vælg 2-3):**
1. **Dokumentmodellering.** Separate dokumenter for releases og tracks (mange-til-mange), indlejring vs. reference, modellering efter adgangsmønstre. Sammenlign med QC's nuværende relationelle model på de samme forespørgsler.
2. **Eventual consistency.** Hvor længe er projektionen forældet efter en ændring i MusicCatalog? Hvad ser brugeren i mellemtiden? *Forsøg:* mål forsinkelsen fra commit i SQL til opdateret dokument.
3. **Genopbygning og dobbeltrolle** *(kandidat til at skære fra).* Kan projektionen genopbygges fra events? Dokumentet er både projektion og QC's egen skrivemodel (reviews), og den del kan ikke genopbygges fra MusicCatalog.

## Grænsen mellem SI og DBD

| Emne | SI | DBD |
|---|---|---|
| Eventet | Kontrakt, levering, kobling | Hvilke data projektionen får |
| Outbox | Leveringsgaranti mellem services | Atomicitet i samme transaktion (kun som forudsætning) |
| MongoDB | Kun som modtager | Datamodel, konsistens, forespørgsler |

Eventet er det fælles berøringspunkt. Beslutningen om, hvad eventet bærer, påvirker begge synopser.

## Beslutninger (#10)

### 1. Release-status afhænger af tracks
En release kan kun godkendes, når releasens egne properties og alle dens tracks er godkendt. Et genbrugt, uændret track skal ikke reviewes igen. Det begrunder separate dokumenter for releases og tracks.

### 2. Ejerskab af status
- **QC** ejer review-processen: Awaiting QC, Returned for fixes, Ready for re-check og godkendelse pr. track og property.
- **MusicCatalog** ejer releasens livscyklus: `Draft → ReadyForQc → Approved → Distributed`, og `Rejected` tilbage til redigering.

MusicCatalog sender faktum-events, og QC afgør selv, hvad de betyder. MusicCatalog holder sin egen status, så kunstnerens oversigt og knapper ikke kræver synkrone kald til QC.

### 3. Låsning ved indsendelse
En release og dens tracks låses, når creatoren trykker "submit for review". De kan ikke rettes, før QC har godkendt dem eller sendt dem retur.

**Begrundelse:** QC er flaskehalsen. En reviewer må ikke bruge tid på en version, der bliver ændret undervejs.

- **Én status under QC.** Releasen står som `ReadyForQc` (vises som afventer review), indtil QC har afgjort den. Kataloget skal ikke vide, hvornår reviewet starter, så der er intet `ReviewStarted`-event, og `InQc` udgår af `ReleaseStatus`.
- **Ingen tilbagetrækning fra creatoren.** Vil creatoren have releasen tilbage, sker det ved henvendelse til QC, som sender den retur med `ReturnedForFixes`. Der er derfor intet `Withdrawn`-event.

**Konsekvens:** Kun QC sender events, mens releasen er låst. Der opstår ikke kapløb mellem en tilbagetrækning og en godkendelse.

### 4. Returevents (bygges)
QC skriver faktum-events til sin egen outbox. De publiceres til RabbitMQ og håndteres af en idempotent consumer i MusicCatalog:
```
ReleaseApproved          (ReleaseId, Revision, ApprovedAt)
ReleaseReturnedForFixes  (ReleaseId, Revision, ReturnedAt)
```
Kommentarer bliver i QC. `Revision` gør det muligt for consumeren at ignorere dubletter og events for en ældre indsendelse.

### 5. Godkendte tracks er låst
Et track oprettes på en release og reviewes sammen med den. Når releasen er godkendt, er tracket også godkendt, og derefter kan det ikke redigeres. Skal det ændres, oprettes et nyt track. Det passer med reglen om, at en ny version er et nyt track (beslutning 7).

- **Genbrug:** Et godkendt track kan genbruges på nye releases uden nyt review, fordi det aldrig ændrer sig.
- **`Revision`:** Indholdet kan kun ændres i `Draft` og `Rejected`. `Revision` er derfor en tæller på releases og tracks, der stiger ved hver indsendelse. QC bruger den til at markere, hvad der er ændret siden sidste review.

**Afgrænsning:** Det rigtige system gemmer godkendte versioner af tracks, så en release beholder den version, der blev godkendt, mens tracket redigeres til en ny release. QC's dokumentmodel understøtter det, fordi godkendelse er knyttet til (TrackId, Revision). Versionering i MusicCatalog er uden for MVP'ens scope. I stedet låses godkendte tracks.

### 6. Roller i QC
- **Quality controller:** reviewer releases og tracks. Ingen redigering.
- **Content creator:** læser reviews og kommentarer, retter i MusicCatalog og indsender igen. Rollen er en mock af hele brugertræet og ser derfor alle reviews. BTB har intet ejerskab.
- **Admin:** alt.

**Afgrænsning:** Modersystemets brugertræ (en bruger ser alt under sig) og tildeling af reviewere er uden for scope.

### 7. Eventets felter
Event-carried state transfer. Eventet bærer alle felter, der kan reviewes, så QC kan vise både køen og selve reviewet uden at kalde MusicCatalog:
```
ReleaseSubmittedToQc
  ReleaseId, Type, Revision, SubmittedAt
  Title, Version, EAN, ReleaseDate, Genre, Language
  Contributors: [ { Name, Role } ]
  Tracks: [ {
    TrackId, Revision, VolumeNumber, TrackNumber,
    Title, Version, ISRC, Duration, Genre, MetadataLanguage, AudioLanguage,
    Contributors: [ { Name, Role } ]
  } ]
```
- `Version` er domæne-versionen (radio edit osv.), og en ny version er et nyt track.
- `Revision` tælles op ved hver indsendelse (beslutning 5).
- `VolumeNumber` og `TrackNumber` beskriver releasens struktur. QC reviewer strukturen som én property på releasen (`trackList`).
- Genre og sprog sendes som navne, ikke ID'er. Artisten er en del af `Contributors`, og listen sorteres, så QC kan sammenligne den med sidst reviewede værdi.

QC sammenligner hvert felt med den seneste reviewede værdi og markerer kun de felter, der er ændret (se `docs/QC_dokumentmodel.md`).

### 8. Audit-log
QC er også audit-log. Hver property i dokumentet er en liste af poster med indholdet fra MusicCatalog, revision, tidspunkt for review, afgørelse og kommentar. Kommentaren er påkrævet ved afvisning. En post udfyldes én gang ved review og ændres eller slettes aldrig derefter. Historikken viser derfor både, hvad creatoren ændrede, og hvad QC besluttede, så en afløser for den QC-ansvarlige kan se hele forløbet.

**Dataminimering:** Posterne gemmer ikke, hvem der reviewede. Virksomheden har én QC-ansvarlig, og ingen proces kræver, at et review kan henføres til en person. Et bruger-ID kan tilføjes på nye poster senere uden migrering.

**Tænkt grænsetilfælde, bygges ikke:** MongoDB tillader højst 16 MB pr. dokument, hvilket svarer til ca. 50.000 audit-poster. Skulle grænsen nås, er løsningen *outlier pattern*: overflow-dokumenter med `parentId` til hoveddokumentet.

## Åbne spørgsmål
- **Undersøgelsespunkter:** hvilke 2-3 vælges i hver synopse? *Forslag:* SI 1 og 2, DBD 1 og 3.
