# Synopsis: Pålidelig messaging mellem MusicCatalog og QC i BreakingTheBeat

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · System Integration · Aflevering 18. december 2026

Repository: <https://github.com/PBSW-easv-ea-peter/BreakingTheBeat>, commit [`82330ce`](https://github.com/PBSW-easv-ea-peter/BreakingTheBeat/tree/82330ce28aa4b1197c58a247474ce91d5226fbfa). Kørselsvejledning: bilag C, *Running the tests*.

## 1. Indledning og motivation

DMG er en musikdistributør, som ønskede at modernisere sin gamle monolit. På datamatikeruddannelsen lavede vi et proof of concept på, hvordan systemets arkitektur kunne moderniseres. Resultatet blev en modulær monolit, hvor påstanden var, at det skulle være let at skære moduler ud som microservices, hvis systemet fik brug for at skalere.

Nu tester vi påstanden: vi har skåret Quality Control (QC) ud som en selvstændig service og undersøger, hvad det kræver af integrationen mellem services. Som selvstændig service kan QC arbejde videre, selvom andre dele af systemet fejler, og skaleres for sig [1, kap. 3]. Vi har valgt QC, fordi kommunikationen mellem MusicCatalog og QC var den integration, der allerede var implementeret i den modulære monolit. Udskæringen følger Strangler Fig: QC flyttes ud, mens resten af monolitten kører videre, og der hvor OutboxWorker før kaldte monolittens web-API over HTTP, publicerer den nu til en broker. MusicCatalog mærker ikke ændringen [1, kap. 3].

## 2. Problemformulering

Hvordan kan asynkron messaging via en message broker sørge for, at en release fra MusicCatalog når pålideligt frem til QC, når QC, message brokeren eller databasen fejler, eller når beskeder bliver dubleret eller er ugyldige?

**Afgrænsning:** Vi undersøger kun vejen fra MusicCatalog til QC. Returevents fra QC, belastning, sikkerhed og klientens adgang til de udskårne services (API-gateway) er ikke en del af undersøgelsen.

## 3. Metode og valg

Vi har implementeret indsendelse og tilbagetrækning af en release til QC og fremkaldt fejlene manuelt i Docker Compose. En dublet fremkaldes ved at nulstille en sendt outbox-række (samme `EventId` og `ReleaseId`; QC genkender den på `ReleaseId`), og ugyldige beskeder sendes via RabbitMQ’s management-API (trin i bilag C).

**Hypotese:** Løsningen er pålidelig, hvis ingen release går tabt, og ingen release optræder mere end én gang på QC’s gennemgangsliste (de releases, der venter på manuel kontrol) i nogen af scenarierne.

Vi valgte RabbitMQ frem for HTTP med retry, et delt kontraktbibliotek (`RabbitMqMessaging`) frem for egne typer i hver service og Strangler Fig frem for big bang. Alternativer og begrundelser står i bilag E.

## 4. Analyse og resultater

I monolitten (v1) havde QC-modulet egen tabel, refererede kun SharedKernel og fik data via outboxen, så grænsen var allerede ren (bilag A). Nu publicerer OutboxWorker ventende rækker til en exchange, og QC læser fra sin egen kø (bilag B). To valg bærer pålideligheden:

- **Rækken stemples først efter broker-bekræftelse (publisher confirm):** et nedbrud mellem gem og publicering mister intet. Prisen er **at-least-once**: et nedbrud efter publicering, men før stemplet, sender beskeden igen.
- **Idempotent handler:** handleren tjekker, om releasen allerede ligger i QC (`ReleaseId`), så en dublet springes over, og en tilbagetrækning af noget, der ikke findes, tæller som succes. Det gør at-least-once til effectively-once [1, kap. 12].

Derudover er køen durable og beskederne persistente, QC ack’er først, når beskeden er gemt, og forbigående fejl sættes i kø igen, mens permanente fejl (ugyldig JSON, `null`, ukendt routing key) går til en dead-letter-kø [5].

**Resultater:** I alle seks scenarier (QC nede, RabbitMQ genstartet, RabbitMQ nede ved publicering, QC’s database nede, dubleret event og ugyldige beskeder) gik ingen release tabt, og ingen optrådte to gange. De tre ugyldige beskeder endte i dead-letter-køen, og forbrugeren kørte videre (tabel i bilag F, testlog i bilag C).

**Analyse:** Da QC var nede, og da RabbitMQ genstartede, lå beskeden i den durable kø: brokeren afkobler afsender og modtager i tid [1, kap. 4]. Da RabbitMQ var nede, kunne OutboxWorker ikke publicere, så rækken blev ikke stemplet og blev sendt, da brokeren var tilbage. Outboxen dækker dermed det hul, brokeren ikke kan dække. Dubletten lå to gange i RabbitMQ-køen, men gav stadig ét element på gennemgangslisten, fordi handleren genkender releasen. Uden den ville at-least-once give to reviews af samme release. At DLQ var tom, da QC’s database var nede, viser, at skellet mellem forbigående og permanente fejl virker for de testede fejltyper: en database, der kommer igen, er ikke en poison message. Andre permanente fejl prøves igen uden ende (se afvejninger). Ingen release gik tabt, og ingen optrådte to gange, så hypotesen holder for de testede scenarier. Forbehold: fejlene er fremkaldt manuelt og én ad gangen, og hverken et rigtigt nedbrud af OutboxWorker eller den dublet, det ville give, er testet. At intet går tabt dér, bygger på designet: rækken stemples først efter publisher confirm.

**Hvad vandt vi i forhold til HTTP?** Leveringsgarantien var allerede at-least-once i v1, fordi rækken ventede, til kaldet lykkedes. Gevinsten er afkoblingen: QC henter i sit eget tempo, nye forbrugere kan lytte med uden ændringer i afsenderen, og fejlhåndteringen ligger hos broker og forbruger.

**Afvejninger:**

- Ingen grænse for retries: en besked, der bliver ved med at fejle, prøves i det uendelige og forsinker beskederne bag sig (5 sek. pr. forsøg, dispatch concurrency 1).
- Polling hvert 10. sek. giver forsinkelse og eventual consistency: releasen er `ReadyForQc` i MusicCatalog, før den er på QC’s gennemgangsliste. Det er acceptabelt, når et menneske gennemgår listen.
- Rækkefølgen er ikke garanteret: sættes en tilbagetrækning i kø igen, mens releasen indsendes på ny, kan den slette den nye indsendelse. Tjekket på `ReleaseId` fanger kun gentagne beskeder; rækkefølge kræver fx et sekvensnummer pr. release, der også stiger ved tilbagetrækning.

## 5. Konklusion

Hypotesen holder: ingen release gik tabt eller kom dobbelt, uanset om QC, brokeren eller QC’s database var nede, og dubletter og ugyldige beskeder blev håndteret. Det skyldes outboxen, en durable broker og en idempotent forbruger med dead-letter-kø. Prisen er eventual consistency mellem MusicCatalog og QC. Usikkert er rækkefølgen: idempotensen beskytter mod dubletter, men ikke mod en tilbagetrækning, der kommer efter en ny indsendelse. Testene er manuelle og siger intet om belastning eller langsomme downstream-services.

**Perspektiv:** Var det let at skære QC ud? Modulgrænsen holdt. Det svære var det, der lå mellem modulerne: transport, kontrakter og fejlhåndtering. Næste integrationsproblem er klienten: den skal nu nå to services, hvilket peger mod en API-gateway (bilag D).

## Referencer

1.  Newman, S. (2021). *Building Microservices*, 2. udg. O’Reilly. Kap. 3, 4–5 og 12.
2.  System Integration, uge 37: Implementation Labs, “Implement a message client”.
3.  System Integration, uge 38: Inter-service Communication.
4.  System Integration, uge 40: First Feature & Testing, “A Note on Contracts”.
5.  System Integration, uge 44: Identify failure points / Implement reliability measures.

## Bilag

- A. Flow i monolitten (HTTP): `docs/qc-flow.md`
- B. Flow med RabbitMQ: `docs/qc-flow-rabbitmq.md`
- C. Testlog for messaging: `docs/rabbitmq-tests.md`
- D. Testlog for API-gatewayen: `docs/api-gateway-tests.md`
- E. Valg og alternativer (nedenfor)
- F. Resultater (nedenfor)

### Bilag E: Valg og alternativer

| Valg                        | Valgt                              | Alternativ                   | Begrundelse                                                                                       |
|-----------------------------|------------------------------------|------------------------------|---------------------------------------------------------------------------------------------------|
| Transport OutboxWorker → QC | RabbitMQ                           | HTTP med retry/QoS           | HTTP kræver, at QC kører og kendes af afsenderen; en broker opbevarer beskeden [1, kap. 4–5; 3] |
| Kontrakter                  | Delt `RabbitMqMessaging`-bibliotek | Hver service sine egne typer | Kun eventene deles, så formændringer mellem OutboxWorker og QC fanges ved kompilering (MusicCatalogs outbox-payload er utypet JSON); QC mapper til egne typer og beholder sit eget sprog. Prisen er koblede deploys [1, kap. 5; 2; 4] |
| Opsplitning                 | Strangler Fig                      | Big bang                     | Ét modul ad gangen, kan rulles tilbage [1, kap. 3]                                              |

### Bilag F: Resultater

| Scenarie                      | Resultat                                                                     |
|-------------------------------|------------------------------------------------------------------------------|
| QC nede                       | Eventen ventede i køen og blev håndteret inden for 1 sek., efter QC startede |
| RabbitMQ genstartet           | Beskeden overlevede, begge services genoprettede forbindelsen selv           |
| RabbitMQ nede ved publicering | Rækken forblev ventende og blev sendt 12 sek., efter brokeren var tilbage    |
| QC’s database nede            | Sat i kø igen 5 gange, lykkedes efter genopretning, DLQ tom                  |
| Dubleret event                | Stadig præcis 1 element på gennemgangslisten                                 |
| Ugyldige beskeder             | 3 i DLQ, consumeren kørte videre                                             |
