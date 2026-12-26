# DBD-synopsis, udkast B: QC's reviews og historik som dokumenter

> **Status:** Udkast skrevet af Claude fre 18/12. Det er ikke gruppens tekst endnu. Problemformuleringen er et forslag, og alle resultater mangler (**[måles]**). Udkastet bygger på master efter merge af #35 (returevent-forbruger) og #37 (QC-review i MongoDB), commit: **[indsættes efter merge]**, og på `docs/QC_dokumentmodel.md` (Peter).

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · Databases for Developers · Aflevering 4. januar 2027

## 1. Indledning og motivation

I Breaking the Beat gennemgår QC hver release, felt for felt. Bliver et felt afvist, retter creatoren det og indsender igen. QC skal derfor gemme to ting: hvad releasen indeholder nu, og **historikken**: hvad hvert felt har indeholdt, og hvad QC har sagt om det hvornår. Historikken er også en audit-log: en ny quality controller skal kunne se hele forløbet.

Tidligere havde QC én flad, relationel tabel (`ReleaseQcQueueItem`: titel, version, EAN, modtaget) uden status og uden historik. Nu ligger QC's data i MongoDB med ét dokument pr. release, hvor hvert felt er sin egen liste af poster. Synopsen undersøger, hvad dokumentmodellen giver og koster i forhold til en relationel model for de samme adgangsmønstre.

## 2. Problemformulering (forslag)

> Hvordan kan QC's reviews og historik modelleres som dokumenter i MongoDB ud fra QC's adgangsmønstre, og hvad giver og koster det i forhold til en relationel model med en audit-tabel?

**Afgrænsning:** Kun `releases`-collectionen og de tre felter, eventet bærer i dag (titel, version, EAN). Tracks og referencen release → track (beslutning 1 i dokumentmodellen) er ikke bygget og nævnes kun. Leveringen af events er SYS-synopsens emne.

## 3. Teori

**Modellering efter adgangsmønstre.** En relationel model normaliseres for at undgå redundans, og forespørgslerne må så samle data med joins. En dokumentmodel formes efter, hvordan data læses og skrives: det, der læses sammen, gemmes sammen (indlejring), og det, der deles mellem mange, refereres [5]. Et fleksibelt skema betyder også, at et dokument kun har de felter, det bruger, og ikke en række `NULL`-kolonner.

**Atomicitet.** I MongoDB er en skrivning til ét dokument atomisk. Transaktioner over flere dokumenter kræver et replica set [3, 6], og vores compose-opsætning kører standalone. Relationelt får man atomicitet over flere tabeller med en ACID-transaktion [4].

**Audit-log.** Historik kan gemmes i en separat audit-tabel (fx udfyldt af en trigger, W37) eller som en append-only model, hvor tidligere poster aldrig ændres. Det er Patricks emneforslag 13 ("Who changed the wiki page?").

**Afledte værdier.** At gemme en afledt værdi (her `status`) er bevidst denormalisering: den hyppigste forespørgsel kan bruge et index i stedet for at beregne status ved hver læsning [1].

## 4. Metode

**Adgangsmønstre (fra `QC_dokumentmodel.md`):** A1 kø pr. status (meget ofte), A2 hent én release (ofte), A3 indsend review (ofte), A6 historik for et felt (sjældent).

**Sammenligning:** Den relationelle model findes ikke ud over den tidligere, flade tabel. Den designes derfor på papir (`releases`, `property_entries`, `audit` eller append-only `property_entries` med `revision`) og bygges i PostgreSQL med de samme data.

| Adgangsmønster | MongoDB | Relationelt |
|---|---|---|
| A1 kø pr. status | `find({status})` + `$slice: -1` pr. felt, index på `{status, submittedAt}` | join `releases` → seneste `property_entries` pr. felt |
| A3 review + returevent | ét `updateOne` med `arrayFilters` (`$[p]` = posten, der afventer) | transaktion over 2–3 tabeller |
| A6 historik | dokumentet *er* historikken | `ORDER BY revision` på entries/audit |

**Data og målinger:** Genererede data, fx 10.000 releases med 1–5 indsendelser hver. For A1 og A6 sammenlignes forespørgslen, execution plan (`EXPLAIN ANALYZE` / `explain("executionStats")`), om indexet bruges, og svartiden. For A3 sammenlignes antal skrivninger, og hvordan atomiciteten sikres.

**Hypoteser:**
- **H1:** Med et index på status og indsendelsestidspunkt er A1 lige hurtig i begge modeller ved denne datamængde. Forskellen ligger i forespørgslens kompleksitet (joins), ikke i tiden.
- **H2:** Dokumentmodellen gør A3 atomisk uden transaktion, fordi afgørelse, historik og returevent ligger i samme dokument.
- **H3:** Append-only-historikken håndhæves af selve opdateringen: `$[p]` rammer kun poster, hvor både `reviewedAt` og `withdrawnAt` er `null`. En afgørelse kan derfor ikke overskrives, og en tilbagetrukket post kan ikke afgøres.

**Afkræftes, hvis:** A1 i MongoDB ikke bruger indexet (fx på grund af `$slice`-projektionen), eller hvis A3 alligevel kræver flere skrivninger.

## 5. Analyse og resultater

| Måling | MongoDB | PostgreSQL |
|---|---|---|
| A1 svartid / plan | [måles] | [måles] |
| A6 svartid / plan | [måles] | [måles] |
| A3 antal skrivninger | 1 (`updateOne`) | [måles] |

**Fund i koden, der skal med i analysen:**
- **Withdraw er en statusændring, ikke en sletning.** Status bliver `Withdrawn`, og poster, der stadig afventede, lukkes med `withdrawnAt` uden afgørelse. Var QC kun en projektion, kunne dokumentet slettes og bygges igen fra MusicCatalog. Det kan det ikke, fordi det også er en audit-log: afgørelser og kommentarer findes kun i QC.
- **Status er en afledt værdi**, der skal holdes i sync. Det sker i samme `updateOne` som afgørelsen, så den ikke kan glide fra historikken.
- **Dokumentet vokser** med hver indsendelse. Ved få indsendelser pr. release er det ufarligt, men det er værd at nævne.
- Kun 3 felter og ingen tracks er bygget, så modellens svære del (mange-til-mange mellem releases og tracks og et review, der rammer flere dokumenter) er ikke afprøvet.

## 6. Konklusion

[Skrives efter målingerne.] Forventningen er, at dokumentmodellen passer godt til QC, fordi det, der læses og skrives sammen, ligger i ét dokument, og fordi historikken følger med gratis. Prisen er afledte værdier, der skal holdes i sync, og at atomiciteten stopper ved dokumentets grænse (tracks).

## Referencer

- [1] Microsoft: *CQRS pattern* (Azure Architecture Center). DBD W43.
- [2] (bruges ikke i B. Nummeret er beholdt, så det passer med udkast A)
- [3] MongoDB: *Replica set*-dokumentation. DBD W46.
- [4] DBD W45: *Transactions og locking* (samlet PDF).
- [5] DBD W40: NoSQL-databaser. **[Kilden skal findes: W40-mappen har kun vores labresultater]**
- [6] MongoDB: *Write Concern*. DBD W46.

---

### Noter til gruppen (ikke en del af synopsen)

**Læringsmål (studieordningen, national del 2.2 Databaser):** ✅ dækket · 🟡 delvist · ❌ ikke dækket

| # | Læringsmål | | Hvordan |
|---|---|---|---|
| V1 | Forskellige databasetyper og de bagvedliggende modeller | ✅ | Dokumentmodel vs. relationel model for de samme data. |
| V2 | Et konkret databasesystems lagerorganisering og forespørgselsafvikling | ✅ | Indlejring vs. reference, dokumentet vokser. Planer i `EXPLAIN ANALYZE` og `explain("executionStats")`. |
| V3 | Et konkret databasesystems optimeringsmuligheder, herunder fordele og ulemper | ✅ | Index på `{status, submittedAt}`, status som afledt værdi (denormalisering), og prisen: den skal holdes i sync. |
| V4 | Databasespecifikke sikkerhedsproblemer og deres løsninger | 🟡 | Audit-loggen viser, hvad der blev besluttet hvornår. Bruger-ID er bevidst fravalgt (dataminimering), og egentlig sikkerhed (adgang, roller) er ikke med. Idé: QC's egen DB-bruger med least privilege. |
| V5 | Begreber og problemstillinger vedrørende skalering og datakompleksitet | 🟡 | Mange-til-mange (tracks) og dokumentvækst nævnes, men tracks er ikke bygget. |
| V6 | Samtidige transaktioner, også i distribuerede databaser | ✅ | Atomisk `updateOne` vs. ACID-transaktion. Et review, der taber et race, ændrer intet (filter på revision + status). Multi-dokument-transaktioner kræver replica set. |
| V7 | Principper for at tilgå data fra applikationer | 🟡 | MongoDB C#-driveren (repository) vs. EF Core, men det er ikke et selvstændigt punkt. |
| F1 | Analysere anvendelsesdomænet med henblik på valg af databasetype | ✅ | Adgangsmønstre A1–A6 → dokumentmodel. |
| F2 | Transformere logiske datamodeller til fysiske i forskellige databasetyper | ✅ | Samme logiske model som dokumenter i Mongo og tabeller i PostgreSQL. |
| F3 | Gennemføre optimeringen af databaser | ✅ | Index på `{status, submittedAt}`, målt før/efter. |
| F4 | Håndtere samtidige transaktioner i et konkret databasesystem | ✅ | Betinget `updateOne` (`ModifiedCount` = 0 ved et tabt race) og duplicate key ved dobbelt levering. |
| F5 | Anvende faciliteter og programmeringsmuligheder i et moderne DBMS | ✅ | `arrayFilters` (`$[p]`), `$slice`, `$push`, partial index på outbox. Relationelt evt. trigger til audit-tabellen (W37). |
| F6 | Anvende tidssvarende værktøjer til at tilgå data | 🟡 | MongoDB-driver og `explain`. Evt. MongoDB Compass. |
| K1 | Sætte sig ind i forskellige databaseteknologier | ✅ | MongoDB er ny for gruppen og sammenlignes med PostgreSQL. |
| K2 | Facilitere samarbejde om dataunderstøttelse af forretningsmål | 🟡 | Modellen er formet efter QC's arbejdsgang, og historikken er til en afløser for den QC-ansvarlige. |

**Opsummering:** 10 ✅ · 5 🟡 · 0 ❌.

- Fordelen ved B: det er det, gruppen har designet (beslutning 1–8), og det er punkt 1 i `docs/Synopse_scope.md` + den anden halvdel af #24.
- Risiko: der skal bygges en relationel model at sammenligne med. Det er mere arbejde end A.
- Withdraw slettede tidligere dokumentet. Det er rettet i #37 (`e2a2b0c`).
