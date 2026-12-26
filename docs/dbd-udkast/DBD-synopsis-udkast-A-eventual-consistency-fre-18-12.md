# DBD-synopsis, udkast A: Outbox-tabellen og forældede data i QC

> **Status:** Udkast skrevet af Claude fre 18/12. Det er ikke gruppens tekst endnu. Problemformuleringen er et forslag, og alle resultater mangler (**[måles]**). Udkastet bygger på master efter merge af #35 (returevent-forbruger) og #37 (QC-review i MongoDB), commit: **[indsættes efter merge]**. F1–F3 kan køres uden kodeændringer, mens F4 kræver en lille ændring i OutboxWorker på en branch.

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · Databases for Developers · Aflevering 4. januar 2027

## 1. Indledning og motivation

I Breaking the Beat er MusicCatalog skrivemodellen (PostgreSQL). Når en creator indsender en release, skriver MusicCatalog releasen og en række i `OutboxMessage` i samme transaktion. OutboxWorker henter rækkerne, sender dem via RabbitMQ, og QC gemmer releasen i sin egen database. QC's data er altså en **projektion**, der opdateres asynkront: CQRS med to datalagre [1]. Prisen er **eventual consistency**, for QC er altid lidt bagud.

SYS-synopsen viste, at intet går tabt. Denne synopsis ser på **databasen** i kæden: outbox-tabellen. Rækkerne slettes aldrig, de stemples kun med `ProcessedOnUtc`, og tabellen har intet index ud over primærnøglen. OutboxWorker spørger hvert 10. sekund efter de 20 ældste rækker, der ikke er sendt. Spørgsmålet er, hvad det koster, når tabellen vokser, og hvad der sker, når man prøver at gøre QC mindre forældet ved at køre flere workers.

## 2. Problemformulering (forslag)

> Hvordan påvirker outbox-tabellens design (forespørgsel, index og låsning) hvor længe QC's data er forældet, når mængden af data og antallet af samtidige OutboxWorkers vokser?

**Undersøgelsespunkter:** (1) forsinkelsen og dens betydning for brugerne, (2) pollingforespørgslen og et partial index, (3) samtidige workers og rækkelåse.

**Antagelser og afgrænsning:** Docker Compose på én maskine (fælles ur). Leveringsgarantier (ack, DLQ) er SYS-synopsens emne og forudsættes her. Ingen replikering.

## 3. Teori

**CQRS og eventual consistency.** Med separate datalagre holdes læsesiden opdateret med events, og transactional outbox sikrer, at ændring og event gemmes atomisk [1]. Asynkron opdatering vælger tilgængelighed frem for konsistens (CAP) [2]: MusicCatalog tager imod indsendelser, selv om QC er nede. Det svarer til at læse fra en secondary i et replica set, som kan returnere forældede data (`maxStalenessSeconds`) [3].

**Forespørgselsafvikling og index.** PostgreSQL vælger en plan for hver forespørgsel, og `EXPLAIN ANALYZE` viser, om den scanner hele tabellen (seq scan) eller bruger et index [5]. Et **partial index** indekserer kun de rækker, der opfylder en betingelse. Det er beregnet til netop det tilfælde, hvor man ofte spørger efter en lille del af en stor tabel, fx ordrer, der ikke er faktureret [5]. Her er det rækker med `ProcessedOnUtc IS NULL`.

**Samtidighed og låse.** PostgreSQL bruger MVCC: to transaktioner kan læse den samme række uden at vente på hinanden. To workers, der læser samtidig, får derfor de samme rækker og sender dem begge (dubletter). `SELECT … FOR UPDATE` låser rækkerne [4], og `SKIP LOCKED` lader den anden worker springe de låste over i stedet for at vente. Så kan workers dele arbejdet uden dubletter.

## 4. Metode

**Kæden (fra koden):** commit (`OccurredOnUtc`) → OutboxWorker poller hvert 10. s, `WHERE "ProcessedOnUtc" IS NULL ORDER BY "OccurredOnUtc" LIMIT 20` → RabbitMQ → QC gemmer dokumentet i MongoDB med `submittedAt`.

**Måling af forsinkelse:** `submittedAt` (QC's dokument, sat når eventet behandles) − `OccurredOnUtc` (outbox), parret på `ReleaseId`. Begge tidsstempler findes allerede. `submittedAt` overskrives ved genindsendelse, så hver måling bruger en ny release.

| # | Opsætning | Undersøgelsespunkt |
|---|---|---|
| F1 | 50 indsendelser, én ad gangen | (1) fordelingen: median, p95, max |
| F2 | Outbox-tabellen fyldes med 10.000, 100.000 og 1.000.000 behandlede rækker (genererede data). `EXPLAIN ANALYZE` af pollingforespørgslen før og efter et partial index | (2) |
| F3 | 200 indsendelser på én gang | (1) + (3) hvad sker der under en burst? |
| F4 | F3 med to workers: (a) som i dag, (b) med `FOR UPDATE SKIP LOCKED` i en transaktion | (3) dubletter og gennemløb |

**Hypoteser:**
- **H1:** Forsinkelsen bestemmes af pollingintervallet: jævnt fordelt mellem 0 og 10 s.
- **H2:** Uden index scanner pollingforespørgslen hele tabellen, så tiden vokser med antallet af *behandlede* rækker, selv om kun få venter. Med et partial index (`ON "OutboxMessage" ("OccurredOnUtc") WHERE "ProcessedOnUtc" IS NULL`) er tiden næsten konstant.
- **H3:** Ved en burst er én worker flaskehalsen: 20 rækker pr. 10 s er højst 2 events/s, så den sidste af 200 venter ca. 100 s.
- **H4:** To workers uden lås sender de samme rækker (dubletter, intet vundet). Med `SKIP LOCKED` deler de rækkerne, og gennemløbet fordobles uden dubletter.

**Afkræftes, hvis:** planen ikke skifter til index scan (fx fordi planneren vurderer tabellen som lille [5]), hvis forsinkelsen i F3 ikke vokser lineært, eller hvis F4b stadig giver dubletter.

## 5. Analyse og resultater

| Forsøg | Resultat |
|---|---|
| F1 median / p95 / max | [måles] |
| F2 forespørgselstid uden / med partial index (10k / 100k / 1M rækker) | [måles] |
| F3 forsinkelse for den sidste af 200 | [måles] |
| F4 dubletter og gennemløb (a / b) | [måles] |

**Hvad betyder forsinkelsen for brugerne?** For **quality controlleren** betyder 10 s intet. Et review tager omkring en time, og QC er flaskehalsen, så køen er aldrig tom. For **creatoren** betyder den mere: trækker creatoren en release tilbage, er den tilbagetrukket i MusicCatalog med det samme, men QC viser den stadig som klar til review, til eventet er nået frem. En quality controller kan altså nå at starte på en release, der ikke længere er aktuel: en **forældet læsning**. Under en burst (F3) er vinduet meget længere. Hvis withdraw bliver en anmodning, som QC afgør (gruppens beslutning, ikke bygget), venter creatoren på en rundtur over to outboxe. En brugerflade, der straks viser "anmodning sendt", gør ventetiden synlig.

**Afvejninger:**
- Et partial index koster lidt ved hver skrivning (rækken skal ind i indexet og ud igen, når den stemples). Til gengæld er det lille, fordi kun ventende rækker er med.
- Alternativt kan behandlede rækker slettes eller arkiveres. Så forsvinder sporet af, hvad der er sendt hvornår.
- Et kortere interval giver mindre forsinkelse, men flere forespørgsler. Uden index ville hver af dem være en fuld scanning.
- `SKIP LOCKED` opgiver den strenge rækkefølge (to workers sender på samme tid). Det passer med synopsens afvejning om rækkefølge.

**Det kan forsøget ikke sige noget om:** netværkslatens mellem maskiner, replikerede databaser og rigtig belastning (data er genererede).

## 6. Konklusion

[Skrives efter målingerne.] Forventningen er: forsinkelsen er acceptabel for quality controlleren, men skal synliggøres for creatoren. Uden index bliver pollingforespørgslen dyrere, jo længere systemet har kørt, og flere workers hjælper kun, hvis rækkerne låses med `SKIP LOCKED`.

## Referencer

- [1] Microsoft: *CQRS pattern* (Azure Architecture Center). DBD W43.
- [2] E. Brewer: *CAP Twelve Years Later: How the "Rules" Have Changed*. DBD W46.
- [3] MongoDB: *Read Preference* (`maxStalenessSeconds`). DBD W46.
- [4] PostgreSQL: kap. 13 *Concurrency Control* (13.2 isolationsniveauer, 13.3 *Explicit Locking*). DBD W45. (`SKIP LOCKED` står i PostgreSQL-dokumentationen for `SELECT`, ikke i W45-PDF'en.)
- [5] PostgreSQL: kap. 14.1 *Using EXPLAIN* og kap. 11.8 *Partial Indexes*. DBD W44.

---

### Noter til gruppen (ikke en del af synopsen)

**Læringsmål (studieordningen, national del 2.2 Databaser):** ✅ dækket · 🟡 delvist · ❌ ikke dækket

| # | Læringsmål | | Hvordan |
|---|---|---|---|
| V1 | Forskellige databasetyper og de bagvedliggende modeller | 🟡 | Kun i teorien: CQRS med to datalagre. Forsøgene er kun PostgreSQL. |
| V2 | Et konkret databasesystems lagerorganisering og forespørgselsafvikling | ✅ | F2: seq scan vs. index scan i `EXPLAIN ANALYZE`, og en tabel, der vokser, fordi rækker stemples og ikke slettes. |
| V3 | Et konkret databasesystems optimeringsmuligheder, herunder fordele og ulemper | ✅ | Partial index og prisen ved hver skrivning, og alternativet sletning/arkivering. |
| V4 | Databasespecifikke sikkerhedsproblemer og deres løsninger | ❌ | Idé: OutboxWorkers DB-rolle med least privilege (kun SELECT/UPDATE på `OutboxMessage`, jf. `00_Roles.sql`). |
| V5 | Begreber og problemstillinger vedrørende skalering og datakompleksitet | ✅ | F2 (datamængde), F3 (burst) og F4 (flere workers). |
| V6 | Samtidige transaktioner, også i distribuerede databaser | ✅ | F4: MVCC giver dubletter, `FOR UPDATE SKIP LOCKED` løser det. Eventual consistency mellem to databaser. |
| V7 | Principper for at tilgå data fra applikationer | 🟡 | EF Core-LINQ → SQL i `GetPendingAsync`. `SKIP LOCKED` kan ikke udtrykkes i LINQ og kræver rå SQL (`FromSql`). |
| F1 | Analysere anvendelsesdomænet med henblik på valg af databasetype | ❌ | Det er udkast B. |
| F2 | Transformere logiske datamodeller til fysiske i forskellige databasetyper | ❌ | Det er udkast B. |
| F3 | Gennemføre optimeringen af databaser | ✅ | F2: indexet laves og måles før/efter. |
| F4 | Håndtere samtidige transaktioner i et konkret databasesystem | ✅ | F4: rækkelåse i PostgreSQL. |
| F5 | Anvende faciliteter og programmeringsmuligheder i et moderne DBMS | ✅ | Partial index og `SKIP LOCKED`. |
| F6 | Anvende tidssvarende værktøjer til at tilgå data | 🟡 | EF Core og `EXPLAIN ANALYZE`, men intet nyt værktøj. |
| K1 | Sætte sig ind i forskellige databaseteknologier | 🟡 | Kun PostgreSQL i praksis. |
| K2 | Facilitere samarbejde om dataunderstøttelse af forretningsmål | 🟡 | Forsinkelsen vurderes ud fra brugerne (quality controller og creator), ikke kun som tal. |

**Opsummering:** 7 ✅ · 5 🟡 · 3 ❌.

**Fakta fra koden (efter #35 og #37):** `OutboxMessage` har kun PK på `Id` (`Database/Postgres/baseline/01_MusicCatalog.sql`). Forespørgslen er i `OutboxRepository.GetPendingAsync`. Interval 10 s i `appsettings.json`, `BatchSize = 20` i `MusicCatalogOutboxProcessor`. QC har `submittedAt` på dokumentet i `releases` (`ReleaseReview`). Den tidligere tabel `ReleaseQcQueueItem` får ikke længere data.

**Risiko:** Kæden er den samme som i SYS-synopsen. Hold fokus på tabellen, planen og låsene, ikke på levering.
