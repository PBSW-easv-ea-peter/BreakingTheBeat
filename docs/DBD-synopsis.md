# Synopsis: QC's reviews og historik som dokumenter i BreakingTheBeat

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · Databases for Developers · Aflevering 4. januar 2027

Repository: <https://github.com/PBSW-easv-ea-peter/BreakingTheBeat>, commit [`2862705`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/tree/2862705f3233d14d4352792c5c6404c39787dd01). Forsøget ligger i commit [`f2da592`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/tree/f2da592af92ee4c2b653b3b03a3735d1dd03956a/experiments/dbd). Kørselsvejledning: bilag B.

## 1. Indledning og motivation

DMG er en musikdistributør, hvis gamle monolit vi har moderniseret i et proof of concept, BreakingTheBeat. Før en release distribueres, gennemgår Quality Control (QC) den felt for felt. Bliver et felt afvist, retter creatoren det og indsender igen. QC skal derfor gemme både, hvad releasen indeholder nu, og **historikken**: hvad hvert felt har indeholdt, og hvad QC har sagt om det hvornår. Historikken er også en audit-log, så en ny quality controller kan se hele forløbet.

Tidligere havde QC én flad, relationel tabel uden status og historik. Nu ligger data i MongoDB med ét dokument pr. release, hvor hvert felt er en liste af poster. Vi undersøger, hvad dokumentmodellen giver og koster i forhold til en relationel model for de samme adgangsmønstre.

## 2. Problemformulering

Hvordan kan QC's reviews og historik modelleres som dokumenter i MongoDB ud fra QC's adgangsmønstre, og hvad giver og koster det i forhold til en relationel model med en append-only historiktabel?

**Afgrænsning:** Vi undersøger kun releases og de tre felter, QC modtager i dag (titel, version og EAN). Tracks er ikke bygget og indgår kun som perspektiv. Levering af events mellem services, adgangskontrol og skrivehastighed er ikke en del af undersøgelsen.

## 3. Metode og valg

**Teori:** En relationel model normaliseres for at undgå redundans, og forespørgslerne samler data med joins. En dokumentmodel formes efter adgangsmønstrene: det, der læses sammen, gemmes sammen [4]. I MongoDB er en skrivning til ét dokument atomisk, mens transaktioner over flere dokumenter kræver et replica set [2; 4]. Relationelt sikrer en ACID-transaktion atomicitet over flere tabeller [3].

**Audit-log:** Historik kan gemmes i en separat audit-tabel, som en trigger udfylder, hver gang en række ændres (DBD W37). Så logges ændringen, uanset hvilken kode der laver den, men historikken ligger adskilt fra de data, QC arbejder på. Vi valgte i stedet en append-only historik i begge modeller: hver indsendelse giver en ny post, som udfyldes én gang, når QC afgør den, og derefter ikke ændres. Posterne er både QC's arbejdsdata og audit-log, så intet gemmes to gange. Til gengæld er det vores egen opdatering, der skal beskytte historikken.

**Model:** Vi tager udgangspunkt i QC's tre vigtigste adgangsmønstre: hente køen for en status (A1, meget ofte), indsende et review (A3, ofte) og læse historikken for en release (A6, sjældent). `status` gemmes som afledt værdi, så køen kan læses fra et index på `{status, submittedAt}`. Modellen står i bilag A, og alternativerne i bilag E.

**Forsøg:** Vi byggede en tilsvarende relationel model i PostgreSQL (bilag C) og lagde de samme genererede data i begge databaser, 10.000 og 100.000 releases med 1–5 indsendelser hver. Forsøget er et selvstændigt program, der bruger samme dokumentform og opdateringer som QC-servicen. For A1 og A6 sammenligner vi svartid og execution plan. For A3 afbryder vi et review undervejs, sender to reviews samtidig og sender en sen afvisning til releases, der allerede er afgjort eller trukket tilbage.

**Hypoteser**, formuleret før målingerne:

- **H1:** Med index er A1 lige hurtig i begge modeller. Forskellen ligger i forespørgslens kompleksitet, ikke i tiden. Den afkræftes, hvis MongoDB ikke bruger indexet.
- **H2:** Dokumentmodellen gør A3 atomisk uden transaktion, fordi afgørelse, historik og returevent ligger i samme dokument. Den afkræftes, hvis A3 kræver flere skrivninger.
- **H3:** Opdateringen beskytter selv historikken, fordi den kun rammer poster, der afventer review. En afgørelse kan derfor ikke overskrives.

Efter hypoteserne tilføjede vi en forespørgsel på tværs af releases (afvisninger pr. felt), hvor vi forventede, at dokumentmodellen stod svagt.

## 4. Analyse og resultater

I MongoDB er et review ét `updateOne`, der udfylder de afventende poster, sætter status og lægger retureventet i dokumentets outbox. I PostgreSQL er det tre skrivninger i én transaktion. Begge databaser gav samme svar på forespørgslerne. Tallene nedenfor er medianer ved 100.000 releases (tabeller i bilag F, rå resultater i bilag D).

**H1 holder.** Med index tog køen 1,66 ms i MongoDB og 1,54 ms i PostgreSQL, og tiden voksede ikke fra 10.000 til 100.000 releases. Begge læser kun de 20 releases, der skal vises, men PostgreSQL laver også 60 opslag for at finde seneste post for hvert felt. Historikken var også lige hurtig (1,10 og 1,04 ms).

**H2 holder, men fordelen er mindre end ventet.** Et afbrudt review efterlod ingen halve data i MongoDB, men det gjorde det heller ikke i PostgreSQL med en transaktion. Blev reviewet delt i to skrivninger, blev data inkonsistente i begge. Ved to samtidige reviews var der præcis én vinder i 200 af 200 tilfælde i begge databaser. Det afgørende er, at reviewet er én atomisk enhed, ikke hvilken database der bruges.

**H3 holder kun for historikken.** Da opdateringen kun tjekkede, om posten afventede review, blev ingen afgørelser overskrevet, men status blev ændret, og der blev lagt et forkert returevent i outboxen. Filteret på revision og status er derfor også nødvendigt, og med det blev intet ændret. Resultatet var det samme i PostgreSQL. Databasens egne regler (constraints og en validator i MongoDB) afviste ændringer af tilbagetrukne releases, men ikke at en godkendelse blev til en afvisning, fordi de kun ser den nye værdi. En trigger kan sammenligne den gamle og den nye værdi og kunne derfor fange det, men det har vi ikke testet.

**Afvejninger:**

- **På tværs af releases:** Afvisninger pr. felt tog 743 ms i MongoDB mod 34 ms i PostgreSQL, ca. 22 gange så lang tid (ca. 9 gange ved 10.000), fordi alle dokumenter skal foldes ud.
- **Afledt status:** `status` skal holdes i sync med posterne. Det sker i samme `updateOne` som afgørelsen [1].
- **Dokumentet vokser** med hver indsendelse. Det er ufarligt ved få indsendelser, men data uden øvre grænse bør ligge for sig selv [4].

**Forbehold:** Data er syntetiske og ligger i hukommelsen, og ca. 1 ms af hver svartid er driver og netværk, så små forskelle betyder intet. Fejlene er fremkaldt af klienten eller ved en ugyldig opdatering. Nedbrud i selve databaserne er ikke testet.

## 5. Konklusion

QC's reviews og historik kan modelleres som ét dokument pr. release, hvor hvert felt er en liste af poster. Det giver enkelhed: et review er én atomisk skrivning, hvor PostgreSQL kræver tre skrivninger i en transaktion. Det giver hverken bedre svartid eller bedre dataintegritet: med index er køen og historikken lige hurtige, og i begge databaser afhænger beskyttelsen af afgørelserne af vores egen opdatering. Prisen er langsommere forespørgsler på tværs af releases og en afledt status, der skal holdes i sync. H1 og H2 holder, mens H3 kun holder for historikken.

Vi beholder MongoDB, fordi QC reviewer én release ad gangen, og det er den arbejdsgang, dokumentet er formet efter. PostgreSQL ville have været et lige så gyldigt valg.

**Perspektiv:** Næste skridt er tracks. I designet har hvert track sit eget dokument, så et review kan ramme flere dokumenter og er ikke længere atomisk med ét `updateOne`. Der viser det sig, om enkelheden holder.

## Referencer

1.  Microsoft. *CQRS pattern* (Azure Architecture Center). Databases for Developers, uge 43.
2.  MongoDB. *Replica set*-dokumentation. Databases for Developers, uge 46.
3.  Databases for Developers, uge 45: *Transactions og locking* (samlet PDF).
4.  MongoDB. *Best Practices for Data Modeling in MongoDB* (Database Manual). <https://www.mongodb.com/docs/manual/data-modeling/concepts/embedding-vs-references/>, læst 28. december 2026.

## Bilag

- A. Dokumentmodel: [`docs/QC_dokumentmodel.md`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/blob/2862705f3233d14d4352792c5c6404c39787dd01/docs/QC_dokumentmodel.md)
- B. Kørselsvejledning til forsøget: [`experiments/dbd/README.md`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/blob/f2da592af92ee4c2b653b3b03a3735d1dd03956a/experiments/dbd/README.md)
- C. Relationel model: [`experiments/dbd/sql/schema.sql`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/blob/f2da592af92ee4c2b653b3b03a3735d1dd03956a/experiments/dbd/sql/schema.sql)
- D. Rå resultater: [`results.md`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/blob/f2da592af92ee4c2b653b3b03a3735d1dd03956a/experiments/dbd/results/results.md) og [`overwrite.md`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/blob/f2da592af92ee4c2b653b3b03a3735d1dd03956a/experiments/dbd/results/overwrite.md)
- E. Valg og alternativer (nedenfor)
- F. Resultater (nedenfor)

### Bilag E: Valg og alternativer

| Valg | Valgt | Alternativ | Begrundelse |
|---|---|---|---|
| Placering af historik | Indlejret i release-dokumentet | Egen collection med reference | Læses og skrives sammen med releasen, så et review er én atomisk skrivning. Prisen er, at dokumentet vokser [4] |
| Audit-log | Append-only poster | Audit-tabel udfyldt af en trigger | Posterne er både arbejdsdata og audit-log. Prisen er, at opdateringen selv skal beskytte dem (DBD W37) |
| Status | Gemt som afledt værdi | Beregnes ved hver læsning | Køen er den hyppigste forespørgsel og kan bruge et index. Prisen er, at status skal holdes i sync [1] |
| Atomicitet | Ét `updateOne` | Transaktion over flere dokumenter | Kræver ikke et replica set, og vores opsætning kører standalone [2] |

### Bilag F: Resultater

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
