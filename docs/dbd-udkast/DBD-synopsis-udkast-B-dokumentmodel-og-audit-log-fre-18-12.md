# DBD-synopsis, udkast B: QC's reviews og historik som dokumenter

> **Status:** Udkast skrevet af Claude fre 18/12. Det er ikke gruppens tekst endnu. Problemformuleringen er et forslag. Resultaterne i afsnit 5 er målt og indsat man 28/12, og hypoteserne er uændrede fra 18/12. Konklusionen bygger på Peters udkast og skal godkendes af gruppen. Udkastet bygger på master efter merge af #35 (returevent-forbruger) og #37 (QC-review i MongoDB), commit `2862705`, og på `docs/QC_dokumentmodel.md` (Peter).

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · Databases for Developers · Aflevering 4. januar 2027

## 1. Indledning og motivation

I Breaking the Beat gennemgår QC hver release, felt for felt. Bliver et felt afvist, retter creatoren det og indsender igen. QC skal derfor gemme to ting: hvad releasen indeholder nu, og **historikken**: hvad hvert felt har indeholdt, og hvad QC har sagt om det hvornår. Historikken er også en audit-log: en ny quality controller skal kunne se hele forløbet.

Tidligere havde QC én flad, relationel tabel (`ReleaseQcQueueItem`: titel, version, EAN, modtaget) uden status og uden historik. Nu ligger QC's data i MongoDB med ét dokument pr. release, hvor hvert felt er sin egen liste af poster. Synopsen undersøger, hvad dokumentmodellen giver og koster i forhold til en relationel model for de samme adgangsmønstre.

## 2. Problemformulering (forslag)

> Hvordan kan QC's reviews og historik modelleres som dokumenter i MongoDB ud fra QC's adgangsmønstre, og hvad giver og koster det i forhold til en relationel model med en audit-tabel?

**Afgrænsning:** Kun `releases`-collectionen og de tre felter, eventet bærer i dag (titel, version, EAN). Tracks og referencen release → track (beslutning 1 i dokumentmodellen) er ikke bygget og nævnes kun. Leveringen af events er SYS-synopsens emne.

## 3. Teori

**Modellering efter adgangsmønstre.** En relationel model normaliseres for at undgå redundans, og forespørgslerne må så samle data med joins. En dokumentmodel formes efter, hvordan data læses og skrives: det, der læses sammen, gemmes sammen (indlejring), og det, der kan eksistere uden sin forælder, kan refereres [5]. Et fleksibelt skema betyder også, at et dokument kun har de felter, det bruger, og ikke en række `NULL`-kolonner.

**Atomicitet.** I MongoDB er en skrivning til ét dokument atomisk [5]. Transaktioner over flere dokumenter kræver et replica set [3, 6], og vores compose-opsætning kører standalone. Relationelt får man atomicitet over flere tabeller med en ACID-transaktion [4].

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

Den relationelle model blev `releases`, append-only `property_entries` med `revision` og en `outbox`-tabel. De samme genererede data blev lagt i PostgreSQL 17 og MongoDB 8.0 med 10.000 og 100.000 releases (49.254 og 493.112 poster), og begge gav samme svar på forespørgslerne. Afvisninger pr. felt er tilføjet efter hypoteserne for at få et spørgsmål på tværs af releases, hvor dokumentmodellen forventes at stå svagt.

**Svartid og plan ved 100.000 releases** (median, målt i klienten):

| Måling | MongoDB | PostgreSQL |
|---|---|---|
| A1 kø uden index | 43,94 ms, `COLLSCAN` af alle dokumenter | 10,23 ms, `Seq Scan` af alle releases |
| A1 kø med index | 1,66 ms, 20 dokumenter læst | 1,54 ms, 20 releases + 60 opslag i `property_entries` |
| A6 historik for én release | 1,10 ms, 1 dokument læst | 1,04 ms, 5 rækker læst |
| Afvisninger pr. felt, alle releases | 743,32 ms, alle dokumenter foldes ud | 33,82 ms, parallel `Seq Scan` af alle poster |

**Atomicitet og samtidighed (A3):**

| Måling | MongoDB | PostgreSQL |
|---|---|---|
| Antal skrivninger | 1 (`updateOne`) | 3 i én transaktion |
| Fejl midt i et samlet review | Konsistent | Konsistent (rollback) |
| Fejl midt i et opdelt review | Inkonsistent | Inkonsistent |
| To samtidige reviews | 200 af 200 med præcis én vinder | 200 af 200 med præcis én vinder |

**Sen afvisning af 100 godkendte og 100 tilbagetrukne releases (H3).** Hvad blev ændret, når betingelserne i opdateringen blev fjernet?

| Betingelser | MongoDB | PostgreSQL |
|---|---|---|
| Revision, status og afventende post (som bygget) | Intet | Intet |
| Kun afventende post (`$[p]`) | Status og event, ikke historikken | Status og event, ikke historikken |
| Ingen | Alt | Alt på de godkendte. De tilbagetrukne blev afvist af en constraint |
| Ingen, men med validator i MongoDB | Alt på de godkendte. De tilbagetrukne blev afvist | – |

**Hypoteserne holdt op mod resultatet:**
- **H1 holder.** Med index er A1 lige hurtig, og svartiden vokser ikke fra 10.000 til 100.000 releases. `$slice` forhindrer ikke, at indexet bruges. Forskellen ligger i forespørgslen, hvor PostgreSQL skal slå tre felter op pr. release.
- **H2 holder, men fordelen er mindre end forventet.** PostgreSQL er lige så konsistent med en transaktion, og MongoDB bliver inkonsistent, så snart reviewet deles i to skrivninger. Det afgørende er, om reviewet er én atomisk enhed, ikke hvilken database der bruges.
- **H3 holder kun for historikken.** `$[p]` beskyttede alle afgjorte og tilbagetrukne poster, men status blev overskrevet, og outboxen fik et forkert returevent. Filteret på revision og status er derfor også nødvendigt. Beskyttelsen er ikke en fordel ved dokumentmodellen, for samme betingelse i SQL gav samme resultat. Hverken en `CHECK`-constraint eller en validator opdager, at en godkendelse ændres til en afvisning, fordi de kun ser den nye værdi.

**Prisen, som hypoteserne ikke dækkede:** Afvisninger pr. felt var ca. 9 gange langsommere i MongoDB ved 10.000 releases og ca. 22 gange ved 100.000.

**Modellens grænser:**
- **`status` er en afledt værdi**, der skal holdes i sync. Det sker i samme `updateOne` som afgørelsen.
- **Dokumentet kan ikke genskabes fra MusicCatalog**, fordi afgørelser og kommentarer kun findes i QC. Withdraw er derfor en statusændring og ikke en sletning.
- **Dokumentet vokser** med hver indsendelse. Det er ufarligt ved få indsendelser, men data uden øvre grænse bør ligge for sig selv [5].
- **Tracks er ikke bygget.** I designet har hvert track sit eget dokument, så et review af en release med tracks rammer flere dokumenter og er ikke længere atomisk med ét `updateOne`.

**Forbehold:** Ca. 1 ms af hver svartid er driver og netværk, så små forskelle betyder intet. Data er syntetiske og ligger i hukommelsen. MongoDB's samlede review fejlede ved, at serveren afviste opdateringen, og de øvrige ved, at klienten afbrød mellem to skrivninger. Nedbrud i databaserne og skrivehastighed er ikke målt.

## 6. Konklusion

Vi forventede, at ét dokument pr. release ville samle data og audit-log atomisk og give hurtigere opslag, bedre dataintegritet og en enkel måde at genbruge tracks på.

Målingerne viste noget andet. Med index er køen og historikken lige hurtige i de to databaser, og på tværs af releases er MongoDB ca. 22 gange langsommere. Dataintegriteten er heller ikke bedre: Begge kan håndhæve de samme regler, og i begge afhænger beskyttelsen af afgørelserne af vores egen opdatering. Tracks er ikke bygget, så den forventning er ikke afprøvet.

Tilbage står enkelheden: Et review er ét dokument og én skrivning, hvor PostgreSQL kræver tre skrivninger i en transaktion. **Vi beholder MongoDB**, fordi QC reviewer én release ad gangen, og det er netop den arbejdsgang, dokumentet er formet efter. Hastighed og sikkerhed er ikke grunden, og PostgreSQL ville have været et lige så gyldigt valg.

Spørgsmål på tværs af releases er rapporter og ikke en del af et review. Ved 100.000 releases tager rapporten under et sekund. Bliver det for langsomt, kan afvisninger tælles løbende, men det er ikke afprøvet og giver endnu en afledt værdi at holde i sync. Næste skridt er tracks, for der viser det sig, om enkelheden holder, når et review rammer flere dokumenter.

## Referencer

- [1] Microsoft: *CQRS pattern* (Azure Architecture Center). DBD W43.
- [2] (bruges ikke i B. Nummeret er beholdt, så det passer med udkast A)
- [3] MongoDB: *Replica set*-dokumentation. DBD W46.
- [4] DBD W45: *Transactions og locking* (samlet PDF).
- [5] MongoDB: *Best Practices for Data Modeling in MongoDB* (Database Manual). https://www.mongodb.com/docs/manual/data-modeling/concepts/embedding-vs-references/, læst 28/12-2026.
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
