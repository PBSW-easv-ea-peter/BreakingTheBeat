# DBD-synopsis, udkast C: Begge sider af CQRS i QC-flowet

> **Status:** Udkast skrevet af Claude fre 18/12. Det kombinerer udkast A (outbox-tabellen) og B (dokumentmodellen). Det er ikke gruppens tekst endnu. Problemformuleringen er et forslag, og resultaterne til punkt 2 og 3 mangler (**[måles]**). Punkt 1 er målt 22/12. Det bygger på master efter merge af #35 (returevent-forbruger) og #37 (QC-review i MongoDB), commit: **[indsættes efter merge]**. Punkt 2 kræver, at der bygges en relationel QC-model at sammenligne med.

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · Databases for Developers · Aflevering 4. januar 2027

## 1. Indledning og motivation

I Breaking the Beat indsender en creator releases i MusicCatalog, og QC gennemgår dem felt for felt. De to dele har hver sin database. MusicCatalog (PostgreSQL) er **skrivesiden**: når en release indsendes, skrives releasen og en række i `OutboxMessage` i samme transaktion. OutboxWorker sender rækken via RabbitMQ, og QC opdaterer sin **læseside**, et dokument pr. release i MongoDB. Det er CQRS med to datalagre, hvor hvert lager kan formes efter sin egen brug [1].

De to sider bruges meget forskelligt. Skrivesiden har mange skrivninger og én fast forespørgsel: "giv mig de ældste rækker, der ikke er sendt". Læsesiden læses og opdateres samlet: quality controlleren ser releasens felter, afgør hvert felt og skal kunne se historikken. Synopsen undersøger, om hver databasetype passer til sin side, og hvad det koster at have to.

## 2. Problemformulering (forslag)

> Hvordan understøtter hver side af CQRS-løsningen i QC-flowet sit adgangsmønster, når skrivesiden er en relationel outbox i PostgreSQL og læsesiden en dokumentmodel i MongoDB, og hvad koster adskillelsen i form af forældede data?

**Undersøgelsespunkter:** (1) skrivesidens pollingforespørgsel på en voksende outbox, (2) læsesidens dokumentmodel sammenlignet med en relationel model, (3) hvor forældet læsesiden er, og hvem der mærker det.

**Antagelser og afgrænsning:** Docker Compose på én maskine (fælles ur), standalone MongoDB og ingen replikering. Kun releases og de tre felter, eventet bærer i dag (titel, version, EAN). Tracks er ikke bygget. Leveringsgarantier (ack, DLQ) er SYS-synopsens emne og forudsættes.

## 3. Teori

**CQRS og eventual consistency.** Når skrive- og læsemodel har hvert sit datalager, opdateres læsesiden med events. Transactional outbox sikrer, at ændring og event gemmes atomisk, og læsesiden kan bruge en anden databasetype med et skema, der passer til forespørgslerne [1]. Prisen er, at læsesiden er bagud. Ved asynkron opdatering vælges tilgængelighed frem for konsistens (CAP) [2]. Det er det samme som at læse fra en secondary i et replica set, der kan returnere forældede data [3].

**Relationel model, forespørgsler og index.** PostgreSQL vælger en plan for hver forespørgsel, og `EXPLAIN ANALYZE` viser, om hele tabellen scannes (seq scan), eller om et index bruges [5]. Et **partial index** indekserer kun rækker, der opfylder en betingelse. Det er beregnet til at finde en lille del af en stor tabel, fx ordrer, der ikke er faktureret [5].

**Dokumentmodel.** En relationel model normaliseres, og forespørgsler samler data med joins. En dokumentmodel formes efter adgangsmønstrene: det, der læses sammen, gemmes sammen (indlejring), og det, der deles, refereres. En skrivning til ét dokument er atomisk. Transaktioner over flere dokumenter kræver et replica set [3, 6], mens PostgreSQL giver ACID-transaktioner over flere tabeller [4]. At gemme en afledt værdi som `status` er bevidst denormalisering: den hyppigste forespørgsel kan bruge et index, men værdien skal holdes i sync [1].

## 4. Metode

**Punkt 1, skrivesiden.** Pollingforespørgslen (`OutboxRepository.GetPendingAsync`) er `WHERE "ProcessedOnUtc" IS NULL ORDER BY "OccurredOnUtc" LIMIT 20`. Tabellen har kun primærnøglen som index, og rækker stemples i stedet for at blive slettet. Outbox-tabellen fyldes med 10.000, 100.000 og 1.000.000 behandlede rækker (genererede data) og 20 ventende. Forespørgslen måles med `EXPLAIN ANALYZE` før og efter et partial index på `"OccurredOnUtc"` med `WHERE "ProcessedOnUtc" IS NULL` (PostgreSQL 17 i Docker, `VACUUM ANALYZE` før måling, median af 5 kørsler).

**Punkt 2, læsesiden.** Den relationelle QC-model (`releases`, `property_entries` med én række pr. felt og indsendelse) bygges i PostgreSQL med de samme genererede data som i MongoDB: 10.000 releases med 1–5 indsendelser hver. To adgangsmønstre sammenlignes:
- **A1, køen pr. status** (den hyppigste forespørgsel): forespørgsel, plan og svartid. I MongoDB er det `find({status})` med `$slice: -1` pr. felt og index på `{status, submittedAt}`. Relationelt kræver det et join til den seneste post pr. felt.
- **A3, et review:** Afgørelse pr. felt, ny status og returevent skal gemmes samlet. I MongoDB sker det i ét betinget `updateOne`. Relationelt kræver det en transaktion over flere tabeller. Antal skrivninger, og hvordan et tabt race håndteres, sammenlignes.

**Punkt 3, prisen.** Forsinkelsen måles som `submittedAt` i QC's dokument minus `OccurredOnUtc` i outboxen, parret på `ReleaseId`, for 50 indsendelser én ad gangen (median, p95, max). Begge tidsstempler findes allerede. `submittedAt` overskrives ved genindsendelse, så hver måling bruger en ny release.

**Hypoteser:**
- **H1 (skrivesiden):** Uden index vokser forespørgselstiden med antallet af *behandlede* rækker, selv om kun få venter. Med partial index er den næsten konstant.
- **H2 (læsesiden):** Med index på status og indsendelsestidspunkt er A1 lige hurtig i begge modeller ved denne datamængde. Forskellen er forespørgslens kompleksitet. A3 er én atomisk skrivning i MongoDB, men en transaktion over flere tabeller relationelt.
- **H3 (prisen):** Forsinkelsen bestemmes af OutboxWorkers pollinginterval på 10 s og er jævnt fordelt mellem 0 og 10 s.

**Afkræftes, hvis** planen ikke skifter til index scan, hvis A1 i MongoDB ikke bruger indexet (fx på grund af `$slice`), eller hvis forsinkelsen ikke følger intervallet.

## 5. Analyse og resultater

Måleresultaterne står i bilag A–C. [Analysen skrives efter målingerne.] Den forventede analyse er:

**Punkt 1 er målt, og H1 holder.** Uden index vokser tiden fra 2,08 ms ved 10.000 behandlede rækker til 76,8 ms ved 1 mio., selv om kun 20 rækker venter. Med partial index er den 0,11–0,12 ms ved alle tre størrelser, og planen skifter fra seq scan og sortering til index scan. Ved 1 mio. rækker falder antallet af læste sider fra 24.394 til 2, og indexet fylder 16 kB mod tabellens 191 MB. Data er syntetiske og målt på én maskine, så det er forholdet mellem tallene, der er resultatet.

**Skrivesiden** passer til en relationel database: én fast, smal forespørgsel, ACID sammen med releasen og et partial index, der holder forespørgslen billig, uanset hvor længe systemet har kørt. Indexet koster lidt ved hver skrivning, fordi rækken skal ind i indexet og ud igen, når den stemples, men det er lille, fordi kun ventende rækker er med.

**Læsesiden** passer til en dokumentmodel: det, quality controlleren læser og skriver samlet, ligger i ét dokument. Et review bliver én atomisk skrivning, og historikken pr. felt følger med uden en separat audit-tabel. Et review, der taber et race (releasen er afgjort eller indsendt igen, efter den blev læst), ændrer intet, fordi filteret kræver den rigtige revision og status. Prisen er afledte værdier, der skal holdes i sync, og at atomiciteten stopper ved dokumentets grænse. Med tracks vil et review ramme flere dokumenter.

**Prisen for adskillelsen** mærker quality controlleren næppe. Et review tager omkring en time, og QC er flaskehalsen, så køen er aldrig tom. Creatoren mærker den mere: trækker creatoren en release tilbage, er den tilbagetrukket i MusicCatalog med det samme, men QC viser den stadig som klar til review, til eventet er nået frem. En quality controller kan altså starte på en release, der ikke længere er aktuel: en **forældet læsning**.

**Afvejninger:**
- To databasetyper giver to teknologier at drive og to steder, data kan være uenige.
- Hver service har sin egen databasebruger med mindst mulige rettigheder (least privilege, `00_Roles.sql`), så en fejl i én service ikke kan ramme den andens data.
- Læsesiden er ikke en ren projektion. Withdraw sætter status til `Withdrawn` i stedet for at slette dokumentet, fordi afgørelser og kommentarer kun findes i QC og ikke kan genopbygges fra MusicCatalog.

**Det kan forsøget ikke sige noget om:** rigtig belastning (genererede data), netværkslatens og replikerede databaser. Flere OutboxWorkers kræver rækkelåse (`FOR UPDATE SKIP LOCKED`) og er næste skridt.

## 6. Konklusion

[Skrives efter målingerne.] Forventningen er, at hver side passer til sin databasetype: den relationelle outbox til én fast forespørgsel med ACID, når den får det rigtige index, og dokumentmodellen til QC's samlede læsninger og atomiske reviews. Prisen er en forsinkelse på op til ca. 10 s, som er acceptabel for quality controlleren, men skal gøres synlig for creatoren.

## Referencer

- [1] Microsoft: *CQRS pattern* (Azure Architecture Center). DBD W43.
- [2] E. Brewer: *CAP Twelve Years Later: How the "Rules" Have Changed*. DBD W46.
- [3] MongoDB: *Read Preference* og replica set-dokumentation. DBD W46.
- [4] PostgreSQL: kap. 13 *Concurrency Control*. DBD W45.
- [5] PostgreSQL: kap. 14.1 *Using EXPLAIN* og kap. 11.8 *Partial Indexes*. DBD W44.
- [6] MongoDB: *Write Concern*. DBD W46.

## Bilag

**A. Skrivesiden: pollingforespørgslen**

| Behandlede rækker | Uden index (plan / tid) | Med partial index (plan / tid) |
|---|---|---|
| 10.000 | Seq scan + sort / 2,08 ms | Index scan / 0,11 ms |
| 100.000 | Seq scan + sort / 21,2 ms | Index scan / 0,11 ms |
| 1.000.000 | Parallel seq scan + sort / 76,8 ms | Index scan / 0,12 ms |

**B. Læsesiden: MongoDB vs. PostgreSQL**

| Adgangsmønster | MongoDB | PostgreSQL |
|---|---|---|
| A1 plan / svartid | [måles] | [måles] |
| A3 antal skrivninger / tabt race | 1 `updateOne` / `ModifiedCount` = 0 | [måles] |

**C. Forsinkelse (50 indsendelser)**

| Median | p95 | Max |
|---|---|---|
| [måles] | [måles] | [måles] |

---

### Noter til gruppen (ikke en del af synopsen)

**Læringsmål (studieordningen, national del 2.2 Databaser):** ✅ dækket · 🟡 delvist · ❌ ikke dækket

| # | Læringsmål | | Hvordan |
|---|---|---|---|
| V1 | Forskellige databasetyper og de bagvedliggende modeller | ✅ | Relationel skriveside, dokumentbaseret læseside. |
| V2 | Et konkret databasesystems lagerorganisering og forespørgselsafvikling | ✅ | Punkt 1 (seq scan vs. index scan) og punkt 2 (planer i begge databaser). |
| V3 | Et konkret databasesystems optimeringsmuligheder, herunder fordele og ulemper | ✅ | Partial index (punkt 1), index på `{status, submittedAt}` og afledt værdi (punkt 2). |
| V4 | Databasespecifikke sikkerhedsproblemer og deres løsninger | 🟡 | Én linje under afvejninger: least privilege-bruger pr. service. Ikke undersøgt. |
| V5 | Begreber og problemstillinger vedrørende skalering og datakompleksitet | ✅ | Outboxen vokser (punkt 1), adskilte datalagre (CQRS). |
| V6 | Samtidige transaktioner, også i distribuerede databaser | ✅ | Eventual consistency mellem to databaser (punkt 3), atomicitet og tabt race (punkt 2). |
| V7 | Principper for at tilgå data fra applikationer | 🟡 | EF Core og MongoDB-driveren side om side, men ikke et selvstændigt punkt. |
| F1 | Analysere anvendelsesdomænet med henblik på valg af databasetype | ✅ | Hver side vælger databasetype efter sit adgangsmønster. Det er synopsens røde tråd. |
| F2 | Transformere logiske datamodeller til fysiske i forskellige databasetyper | ✅ | Punkt 2: QC-modellen i MongoDB og PostgreSQL. |
| F3 | Gennemføre optimeringen af databaser | ✅ | Punkt 1: partial index, målt før/efter. |
| F4 | Håndtere samtidige transaktioner i et konkret databasesystem | 🟡 | Betinget `updateOne` i punkt 2. `SKIP LOCKED` nævnes kun som næste skridt. |
| F5 | Anvende faciliteter og programmeringsmuligheder i et moderne DBMS | ✅ | Partial index (PostgreSQL), `arrayFilters` og `$slice` (MongoDB). |
| F6 | Anvende tidssvarende værktøjer til at tilgå data | 🟡 | EF Core, MongoDB-driver, `EXPLAIN ANALYZE`/`explain`. |
| K1 | Sætte sig ind i forskellige databaseteknologier | ✅ | To databasetyper, hver valgt med en begrundelse. |
| K2 | Facilitere samarbejde om dataunderstøttelse af forretningsmål | 🟡 | Forsinkelsen og modellen vurderes ud fra quality controller og creator. |

**Opsummering:** 10 ✅ · 5 🟡 · 0 ❌. Til sammenligning: A 7 ✅ / 5 🟡 / 3 ❌, B 10 ✅ / 5 🟡 / 0 ❌.

**Skåret fra i forhold til A og B:** samtidige workers og `SKIP LOCKED` (A: F4), burst (A: F3) og historikforespørgslen (B: A6). Det kan bruges som svar, hvis der spørges ind til eksamen.

**Hvis tiden bliver knap:** Punkt 1 er målt, og punkt 3 kan køres uden den relationelle QC-model. Punkt 2 kan skrives ud fra designet (`QC_dokumentmodel.md`) og blive en perspektivering, men så falder F2 og en del af V1/F1.
