# Synopsis: Messaging og en API-gateway i BreakingTheBeat

Gruppe: Ea Overvad, Peter Ilsted Bech, Sander Elgaard Andersen · System Integration · Aflevering 18. december 2026
Repository: https://github.com/PBSW-easv-ea-peter/BreakingTheBeat

## 1. Indledning / Motivation

BreakingTheBeat (BTB) er en platform til distribution af musik og podcasts. En kunstner uploader et release, og en medarbejder fra BTB gennemgår det, før det sendes videre til streamingtjenester. Udgangspunktet for systemet - se commit (`0f79c9a`), var at det var modulær monolit, med moduler bygget op omkring vertical slice arkitektur. Ét projekt, `Gateway`, indeholdt alle moduler (MusicCatalog, PodcastCatalog, UserManagement og MusicQualityControl) som det dirigerede REST-api kald til.

MusicCatalog og MusickQualityControl brugte allerede en transactional outbox til at kommunikere: når en release gemmes som `ReadyForQc`, indsættes der også en `OutboxMessage` i samme transaktion. `OutboxWorker` leverede derefter beskeden med et synkront HTTP-kald tilbage ind i monolitten (`POST /api/qc/releases`) se eventuelt bilag A (`qc-flow.md`).

Det gav mulighed for at udskille QualityService som en selvstænding service, for at medarbejdere fra BTB kan fortsætte arbejdet, selvom en anden del af systemet skulle fejle [1, kap. 3; 3]. Med udskillelsen af QualityService som en selvstændig service, vil BTB også have nemmere ved at skallere de individuelle dele af systemet.
Ved at splitte den modulærer monolit op i selvstændige services, vil det betyde at frontenden (klienten) skulle lave kald til flere forskellige services. Derfor ville en api-gateway foran servicene her give mening, men også for at aggregere kald til den oprendelige `Gateway`, og samle authentificering [1, kap. 5; 5].

Vi udskilte QualityService som en selvstændig service og brugte den til at undersøge to emner fra faget: **messaging** (RabbitMQ) til kommunikation mellem services og en **API-gateway** (Ocelot) til kommunikation mellem klient og services.

## 2. Problemformulering

> Hvordan kan asynkron messaging via en message broker, sørge for at en release fra MusicCatalog til QualityService er pålidelig, når en af servicene, message brokeren eller en database fejler? Og hvordan kan en API-gateway give klienten ét sikret indgangspunkt?

## 3. Metode

**Implementeret workflow:** release indsendt eller trukket tilbage ender i QC-køen via en message broker.

**Overvejede alternativer:**

| Valg | Valgt | Alternativ | Begrundelse |
|---|---|---|---|
| Transport OutboxWorker → QC | RabbitMQ (broker) | Async REST og tilføj QoS | REST kræver stadig, at QC kører; en broker queuer beskederne [1, kap. 4–5; 3] |
| Kontrakter | Delt `RabbitMqMessaging`-bibliotek, mappet til QualityServices egne typer | Hver service definerer sine egne | For at sikre at producer og consumer genbygges ved ændringer [1, kap. 5; 4] |
| Gateway | Ocelot | Opsætning af controllers | Nemt at lave ændringer til konfigurationen [5; 8] |
| Opsplitning | Strangler Fig | Big bang-opsplitning | Det er nemmere at rulle ændringer tilbage/test i produktion [1, kap. 3] |
| Auth | JWT valideres i gatewayen *og* i servicene | Kun i gatewayen | Zero-trust; servicene beholder deres rolletjek [1, kap. 11; 5; 7] |


## 4. Analyse og resultater

### 4.1 Messaging

`OutboxWorker` poller ventende outbox-rækker hvert 10. sekund og publicerer dem til exchange'en `btb.music-catalog` med routing keys `music-catalog.release.submitted-to-qc` og `music-catalog.release.withdrawn-from-qc`. Først når brokeren har bekræftet beskeden (ack), markerer OutboxWorkeren rækken som behandlet. QualityService henter beskederne fra sin egen durable kø, `quality-service.music-catalog` (se bilag B, `qc-flow-rabbitmq.md`).

Vigtige valg og de fejl, de håndterer:

- **OutboxWorker plus publisher confirms:** rækken markeres først som behandlet, når brokeren har beskeden, så et nedbrud mellem gem og publicering ikke mister noget. Prisen er **at-least-once**-levering: et nedbrud efter publicering, men før rækken markeres, sender den igen.
- **Durable kø og persistente beskeder:** ventende events overlever en genstart af brokeren.
- **`MessageId` = event-id og en idempotent handler:** en dubleret indsendelse finder det eksisterende køelement og springer indsættelsen over, og en tilbagetrækning af et element, der ikke findes, tæller som succes. Det gør at-least-once til effectively-once [1, kap. 12].
- **Manuel ack, prefetch 10:** en besked fjernes først, når handleren er lykkedes.
- **Retry over for reject:** en forbigående fejl (f.eks. at databasen er nede) sættes i kø igen efter 5 sekunder, mens en permanent fejl (ugyldig JSON, en `null`-body eller en ukendt routing key) afvises til en dead-letter-kø (DQL), så én besked ikke kan blokere QualityService [1, kap. 12; 6].
- **`mandatory: true`:** en event uden matchende binding sendes tilbage til afsenderen i stedet for at forsvinde i stilhed.

**Resultater** (se bilag C, `rabbitmq-tests.md`)

| Scenarie | Resultat |
|---|---|
| QualityService nede | Eventen ventede i køen (1 ready, 0 consumers) og blev håndteret inden for 1 sekund, efter servicen startede |
| RabbitMQ genstartet | Beskeden overlevede. Begge services genoprettede forbindelsen uden genstart |
| RabbitMQ nede ved publicering | Rækken forblev ventende med en fejl og blev sendt 12 sekunder efter, at brokeren var tilbage |
| Database nede | Sat i kø igen 5 gange med 5 sekunders mellemrum. Lykkedes ved første forsøg efter genopretning. DLQ tom |
| Dubleret event | Stadig præcis 1 køelement |
| Ugyldige, `null`- og ukendte beskeder | 3 beskeder i DLQ med en `x-death`-header. Consumeren kørte videre |

**Afvejninger og begrænsninger:**

- Der er ingen grænse for antal retries. En besked, der bliver ved med at fejle af egne årsager, prøves igen i det uendelige, og mens den venter i de 5 sekunder, blokerer den beskederne bag sig (dispatch concurrency 1).
- Polling-intervallet giver op til 10 sekunders forsinkelse. Det er acceptabelt for en kø, som et menneske gennemgår, men ville ikke være det for noget interaktivt, hvor to personer kommunikerer.
- Eventual consistency: et øjeblik er udgivelsen `ReadyForQc` i MusicCatalog, men endnu ikke i QC-køen.

### 4.2 API-gateway

En ny `ApiGateway`-service (Ocelot) er den eneste service klienten skal kende [5]. Den gamle `Gateway`-monolit og QualityService publicerer ikke længere porte, så klienten kan kun nå dem gennem gatewayen.

| Route | Downstream | Auth |
|---|---|---|
| `POST /api/auth/login` | monolit | ingen |
| `/api/qc/{everything}` (prioritet 1) | QualityService | JWT |
| `/api/{everything}` (prioritet 0, catch-all) | monolit | JWT |

- **Strangler Fig:** hvert modul, der udskilles senere, bliver en ny, mere specifik route foran catch-all-routen i Ocelot konfigurationen. Klienten bruger nu kun relative stier mod én base-adresse (`http://localhost:8080`).
- **Tværgående logik samlet et sted:** JWT-validering: issuer, audience, levetid og signerings-nøgle, samt CORS [5].
- **Inter-service trafik mellem services går uden om gatewayen:** gatewayen er til ind- og udgående trafik, mens OutboxWorkeren taler med RabbitMQ [7].

**Resultater** (se bilag D, `api-gateway-tests.md`)

| Scenarie | Resultat |
|---|---|
| Kald uden token | 401 fra gatewayen. Hverken monolitten eller QualityService loggede kaldet |
| Ugyldig token (ændret signatur, forkert issuer, udløbet, forkert nøgle) | Alle 8 kald fik 401 i gatewayen. |
| QualityService og monolitten nås fra hosten | Ingen publicerede porte, så de kan ikke nås fra andre klienten. |
| OutboxWorker til QualityService | De 3 seedede releases nåede QC-køen via RabbitMQ. |

**Afvejninger:**

- ApiGatewayen er et nyt single point of failure.
- Catch-all-routen betyder, at ethvert nyt endpoint i monolitten straks bliver offentligt.
- JWT valideres to gange. En delt signeringsnøgle skal holdes synkroniseret mellem udstederen (monolitten), gatewayen og servicene.
- Ingen QoS: en langsom QualityService holder requests åbne i gatewayen. Retry, timeout og circuit breaker kan med fordel implementeres [1, kap. 12; 6].

## 5. Konklusion

Med OutboxWorkeren, message brokeren og en idempotent QualityService kom alle releases frem til QualityService, uanset om QualityService, brokeren eller databasen, var nede. Til gengæld, er der nu opstået eventuel consistency mellem MusicCatalog og QualityService.

API-gatewayen giver klienten ét sikret indgangspunkt, men den bliver også et punkt, som hele systemet afhænger af. Vores tests er manuelle, men viser, at løsningen virker, dog ikke hvordan API-gatewayen klarer sig under belastning, eller hvis en downstream service er langsom.

## Referencer

- [1] Newman, S. (2021). *Building Microservices*, 2. udg. O'Reilly. Kap. 3 (Strangler Fig), 4–5 (kommunikation, message brokers, schemas og API-gateways), 11 (defense in depth) og 12 (retries og idempotens).
- [2] System Integration, uge 37: *Implementation Labs*, lab 3 "Implement a message client" (EasyNetQ bag et `IMessageClient`) (`bizcord-docs/weeks/uge-37-labs.md`).
- [3] System Integration, uge 38: *Inter-service Communication*: events via en delt RabbitMQ-broker, og ét bounded context ad gangen for at undgå en distribueret monolit (`bizcord-docs/weeks/uge-38–Inter-service-Communication-(MessageService).md`).
- [4] System Integration, uge 40: *First Feature & Testing*, "A Note on Contracts": et delt kontraktprojekt fanger ændringer i beskedens form ved kompilering (`bizcord-docs/weeks/uge-40-testing-microservices.md`).
- [5] System Integration, uge 43: *Labs (API Gateway)*: Ocelot som ét indgangspunkt og JWT-autentificering i gatewayen (`bizcord-docs/weeks/uge-43-labs.md`).
- [6] System Integration, uge 44: *Identify failure points* og *Implement reliability measures* (retry, timeout, circuit breaker, bulkhead, fallback) (`bizcord-docs/weeks/uge-44-labs.md`).
- [7] System Integration, uge 45: *East / West Security*: JWT med roller og claims til at beskytte interne endpoints (`bizcord-docs/weeks/uge-45-east-west_security.md`).
- [8] Ocelot-dokumentation: routing og autentificering. https://ocelot.readthedocs.io/ (henvist fra [5]).

## Bilag

- **A.** Udgivelsesflow før forken (HTTP): `docs/qc-flow.md`
- **B.** Udgivelsesflow med RabbitMQ (diagram og fejltabel): `docs/qc-flow-rabbitmq.md`
- **C.** Fuld testlog: `docs/rabbitmq-tests.md`
- **D.** Testlog for API-gatewayen: `docs/api-gateway-tests.md`
