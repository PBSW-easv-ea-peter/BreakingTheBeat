# Plan: Udskil API-gateway og nedlæg `Gateway`-projektet

## Context
Det nuværende `Gateway`-projekt er ikke en gateway, men monolittens API-lag: 17 controllers fordelt på MusicCatalog, PodcastCatalog og UserManagement, MediatR, EF/DbContexts, Identity/JWT-udstedelse, rollebaseret adgang, Postgres-rollemapping (`PostgresRoleService`/`PostgresRoleInterceptor`) og Serilog-logging. QualityService er allerede udskilt (PR #4, `feature/Create_QualityService`), og frontend kalder den direkte på `http://localhost:8081`.

Mål (SI-faget): en reel, "dum" API-gateway som eneste entrypoint, og hver service serverer selv sine egne endpoints. **`Gateway`-projektet nedlægges** — vi ender ikke med to gateways. Rammes ind som Strangler Fig: gatewayen sættes foran først, derefter skæres én service ud ad gangen ved at ændre routing.

**Succeskriterium:** frontend kender kun gatewayens adresse, og der findes intet `Gateway`-projekt.

### Slutarkitektur
```
frontend ──► api-gateway (Ocelot, :8080) ──► user-management-service   (Auth, Role, User — udsteder JWT)
                                         ├─► podcast-catalog-service   (Category, Contributor, ContributorRole, Language, Podcast)
                                         ├─► music-catalog-service     (Contributor, ContributorRole, Country, Genre, Label, Language, Release, Track)
                                         └─► quality-service           (findes)
OutboxWorker ──► services direkte (service-til-service går ikke gennem gatewayen)
```
Controllerne er allerede rent opdelt pr. modul (ingen controller importerer fra mere end ét modul), så udskillelserne kan ske uafhængigt.

## Beslutninger
- **Base:** `feature/Create_QualityService` (PR #4). Api-gateway-PR'en åbnes som *stacked PR* med base `feature/Create_QualityService`; GitHub skifter base til `master`, når PR #4 er merget. Pusher Sander mere til PR #4: `git rebase origin/feature/Create_QualityService`.
- **Rækkefølge:** gateway først. Derefter er hver udskillelse kun en ny route i `ocelot.json` — frontend røres ikke igen.
- **Teknologi:** Ocelot (se trin 1).
- **Auth begge steder:** gatewayen validerer JWT; services beholder rolle-tjek og Postgres-rollemapping. `Authorization`-headeren videresendes uændret.
- **Tværgående kode** (`PostgresRoleService`/`Interceptor`, logging behaviors, exception middleware) **kopieres** ind i hver service, som QualityService gjorde. Begrundelse: service-autonomi frem for delt bibliotek-kobling.
- **`SharedKernel` nedlægges:** de 6 generiske repository-interfaces flyttes ind i hvert modul, der bruger dem (PodcastCatalog i 2c, MusicCatalog i 2d), og projektet slettes i 2e. Begrundelse: Shared Kernel (DDD) giver mening, mens kontekster deployes samlet; efter opsplitning koster det mere at holde en delt kerne synkron end at eje sine egne interfaces.
- **DB-rolle:** `app_gateway` beholdes for nu i alle services. *Kendt gæld:* hver service bør have sin egen rolle.
- **Navngivning:** compose-service/container i kebab-case (`api-gateway`), mappe `apps/<navn>_service`, C#-projekt/namespace PascalCase (`ApiGateway`).
- **Udgået:** omdøbning `Gateway` → `MonolithApi` (projektet nedlægges i stedet).
- Hver udskillelse (2a–2e) er sin egen PR.

## Trin
0. **Forudsætning — udført 2026-12-08.** PR #4 fejlede build pga. manglende `ProjectReference`s i `OutboxWorker.csproj`. `feature/api-gateway` er oprettet fra `feature/Create_QualityService` med quick-fixet som første commit (`96fc994`); samme fix er foreslået i PR #4, så det merger uden konflikt, når blokken indsættes uændret.

1. **Spike — udført 2026-12-08, valg: Ocelot.** Ocelot 25.0.3 har native `net10.0`-target. Verificeret i engangsprojekt: route-prioritet (`/api/qc/*` før catch-all), JWT pr. route (401 uden/ugyldig token, 200 med gyldig), public `POST /api/auth/login` uden auth, `Authorization` videresendes uændret, `X-Correlation-Id` videresendes via `RequestIdKey` (genereres hvis den mangler), nede downstream → 502. Bemærk: nyere Ocelot bruger `AuthenticationProviderKeys` (array) — ældre tutorials bruger `AuthenticationProviderKey`.

2a. **API-gateway foran nuværende `Gateway`** *(udført 2026-12-08 — stacked PR på #4)*
   1. **Nyt projekt `apps/api_gateway_service/src/ApiGateway`** — tyndt, ingen referencer til domænemoduler. Pakker: `Ocelot`, `Microsoft.AspNetCore.Authentication.JwtBearer`, Serilog.
   2. **Routes (`ocelot.json`):**
      - `POST /api/auth/login` → `gateway:8080`, ingen auth (eneste public endpoint; alle 17 controllers har `[Authorize]`, login er undtagelsen).
      - `/api/qc/{everything}` → `quality:8081`, JWT påkrævet.
      - `/api/{everything}` → `gateway:8080`, JWT påkrævet, laveste prioritet (catch-all). Erstattes gradvist af specifikke routes i 2b–2d.
   3. **JWT-validering:** samme `Jwt:Key/Issuer/Audience` som `Gateway` (via `Jwt__Key` fra `apps/.env`).
   4. **CORS** for frontend-origin `http://localhost:8000`. Browseren taler kun med gatewayen, så CORS hører hjemme her. (Der er i dag ingen CORS-konfiguration i `Gateway` eller QualityService — se Åbne punkter.)
   5. **Logging:** Serilog request logging + `X-Correlation-Id` via Ocelots `RequestIdKey`.
   6. **Dockerfile** efter samme mønster som `gateway_service/Dockerfile` (SDK-build → aspnet-runtime, `USER $APP_UID`). Tilføj projektet til `BreakingTheBeat.slnx`.
   7. **Compose (`apps/compose.dev.yaml`):** ny `api-gateway` på host-port `8080`. `gateway` og `quality` mister `ports:` (kun interne på `breakingthebeat`-netværket). Frontendens `API_BASE_URL` er allerede `http://localhost:8080/` og ændres ikke.
   8. **Frontend:** erstat hardcodede `http://localhost:8081/...` med relative stier via `Http.BaseAddress` (samme mønster som `LoginUser.razor`):
      - `Components/Pages/MusicQualityControl/MusicQualityControl.razor:89`
      - `Components/Pages/MusicQualityControl/ReleaseQcReview.razor:361` og `:370`
   9. **OutboxWorker:** `QcApi:BaseUrl` peger i dag på `http://localhost:8080` (forkert). Sæt til `http://quality:8081` i compose/appsettings — direkte, ikke via gatewayen.

2b. **Udskil `user-management-service`** *(udført 2026-12-08 — PR #7, stacked på #5)*
   1. **Flyt modulet** `gateway_service/src/Modules/UserManagement` → `user_management_service/src/UserManagement` (`git mv`, historik bevares). Identity, `JwtService` og de 6 features følger med.
   2. **Ny host `user_management_service/src/UserManagementService`:** `AuthController`, `RoleController`, `UserController` og `Contracts/UserManagement/*` flyttes fra `Gateway`. `PostgresRole*`, logging behaviors og exception middleware **kopieres**. Dockerfile efter samme mønster.
   3. **Skræl `Gateway`:** fjern Identity, `UserManagementDbContext`, `JwtService`, `UserManagementDb`-connection string og MediatR-registreringen af UserManagement. JWT-*validering* bliver (Gateway har stadig `[Authorize]`).
   4. **Tests:** `AuthControllerTests`, `LoginUserHandlerTests`, `RegisterUserHandlerTests` flyttes fra `Gateway.Tests` til nyt `UserManagementService.Tests`.
   5. **Ocelot:** `POST /api/auth/login` (public), `/api/auth/{everything}`, `/api/role`, `/api/users` og `/api/users/{everything}` → `user-management:8082`. Bemærk: `{everything}` matcher ikke den tomme sti, så `/api/users` skal have egen route.
   6. **Compose:** `user-management` (intern port 8082) med `UserManagementDb` (`app_gateway`) og `Jwt__Key`. `gateway` mister `UserManagementDb`.
   - **Verifikation:** login i browser, register (admin), brugerliste, roller; katalog og QC virker med token udstedt af den nye service; `dotnet build` + `dotnet test` grønne.

2c. **Udskil `podcast-catalog-service`** *(udført 2026-12-08 — PR #8, stacked på #7)*
   Ingen krydskobling til MusicCatalog. Alle 5 controllers ligger under `api/podcasts/...`, så én route dækker servicen.
   1. **Flyt modulet** `gateway_service/src/Modules/PodcastCatalog` → `podcast_catalog_service/src/PodcastCatalog` (`git mv`). `SharedKernel`-interfaces kopieres ind i `PodcastCatalog/Shared/Interfaces`, og `using SharedKernel…` rettes i modulet; referencen til `SharedKernel.csproj` fjernes.
   2. **Ny host `podcast_catalog_service/src/PodcastCatalogService`:** de 5 controllers og `Contracts/Podcast/*` flyttes fra `Gateway`. Tværgående kode kopieres. DI flyttes fra Gateway: `PodcastCatalogDbContext`, 6 repositories, FluentValidation-validators, MediatR.
   3. **Skræl `Gateway`:** fjern podcast-DI, connection string, projektreference, Dockerfile-linje og appsettings. Slet død kode `Gateway/Models/Podcast/PodcastDTO.cs` (ubrugt; modulet har sin egen).
   4. **Ocelot:** `/api/podcasts/{everything}` → `podcast-catalog:8083`.
   5. **Compose:** `podcast-catalog` (intern port 8083) med `PodcastCatalogDb` (`app_gateway`) og `Jwt__Key`. `gateway` mister `PodcastCatalogDb`.
   - **Bemærk:** der findes ingen podcast-tests; verifikation sker via API.
   - **Verifikation:** podcast-liste, detaljer, opret/opdatér/slet inkl. sæsoner og afsnit (testdata ryddes op); kategorier, sprog, bidragydere; `podcast-catalog` stoppet → katalog og login virker; build + test grønne (59).

2d + 2e. **Udskil `music-catalog-service` og nedlæg `Gateway`** *(detaljeret — én PR, branch `feature/music-catalog-service`, stacked på #8)*
   Gatewayen fjernes i samme omgang, som den sidste logik flyttes ud — så der ikke står en tom service tilbage.
   1. **Flyt modulet** `gateway_service/src/Modules/MusicCatalog` → `music_catalog_service/src/MusicCatalog` (projektnavnet `MusicCatalogContext.csproj` bevares). De 4 `SharedKernel`-interfaces, music bruger (inkl. `IUnitOfWork`), flyttes ind i `MusicCatalog/Shared/Interfaces`.
   2. **Ny host `music_catalog_service/src/MusicCatalogService`:** de 8 controllers og `Contracts/Music/*` flyttes fra `Gateway`. Tværgående kode kopieres. DI flyttes fra Gateway (DbContext, 10 repositories, unit of work, MediatR). Tests (Domain, MusicCatalog, `PostgresRoleServiceTests`) flyttes til nyt `MusicCatalogService.Tests`.
   3. **Afkobl OutboxWorker:** `Gateway.Contracts.MusicQC`-DTO'erne flyttes ind i OutboxWorker; referencen til `Gateway.csproj` fjernes; referencen til modulet peger på ny placering. Workaround for `appsettings`-kollision i workerens Dockerfile fjernes.
   4. **Routing (eksplicit, frontendens stier bevares):** 8 controllers × (eksakt + `{everything}`) → `music-catalog:8084`. Catch-all `/api/{everything}` fjernes, så ukendte stier giver 404 i gatewayen. Frontend røres ikke.
   5. **Compose:** `music-catalog` (intern port 8084) med `MusicCatalogDb` (`app_gateway`) og `Jwt__Key`; `gateway`-servicen fjernes.
   6. **Nedlæg `Gateway`:** `gateway_service/` slettes (inkl. `SharedKernel`, døde `QcReleaseController` og reference til `MusicQualityControl`). `ENDPOINTS.md` flyttes til `docs/` (opdateres i trin 3).
   - **Verifikation:** musikkatalog i browser (releases, tracks, opslag), OutboxWorker leverer til QC, alle services svarer, ukendt sti → 404; build + test grønne (59).

2f. **Rent upstream-API (facade)** *(overordnet — egen PR efter 2d+2e)*
   Gatewayen skal give frontend et konsistent API, selvom servicenes egne stier er uensartede. Ocelot omskriver stier, så controllerne ikke ændres. Fx `/api/music/releases/…` → `music-catalog /api/release/…`. Kræver API-designbeslutninger (prefikser, flertal, `role` vs. `roles`, versionering) og ændring af frontendens kald.

3. **Dokumentation:** opdatér README/ENDPOINTS med ny arkitektur og begrundelse til synopsen (Strangler Fig, gateway som eneste entrypoint, auth begge steder, kopiering frem for delt bibliotek).
   - `docs/ENDPOINTS.md` (flyttet fra Gateway i 2d+2e) beskriver stadig den gamle struktur.
   - `Database/Postgres/README.md` henviser til `apps/gateway_service/src/Gateway` (user-secrets) og `ToDo.md` til `SharedKernel`.
   - Kommentaren i `Database/Postgres/baseline/00_Roles.sql` nævner også Gateway, men **baseline-filer ændres ikke** — det kan give checksum-fejl, når Flyway (PR #3) tages i brug.

Uden for scope: RabbitMQ, QoS/circuit breaker, rate limiting, aggregation, Kubernetes, egne DB-roller pr. service.

## Åbne punkter
- **CQRS (databasefaget) — SKAL tages stilling til; afklares efter 2d+2e, før DB-synopsen (drøftes 2026-12-09).** Blokerer ikke udskillelsen: A og C bygges inde i den færdige service, og B påvirker outboxen, som alligevel skal skiftes ud senere.
  - **Midlertidig løsning (indtil beslutning):** read-siden bruger write-modellen via `IReleaseRepository` m.fl. Ingen ekstra kode — udskiftningspunktet findes allerede: query-handlerne (`GetAllReleasesHandler`, `GetReleaseByIdHandler`, tilsvarende for tracks) er separate MediatR-handlers, så kun de skal pege på en ny read-kilde. Command-siden røres ikke.
  - **Hvor hver kandidat sættes ind:** A → nyt read-repository mod view/denormaliseret tabel, brugt af query-handlerne. B → read-repository mod MongoDB, opdateret af en event-consumer. C → cache-decorator omkring det eksisterende repository (handlerne uændrede).
  - Kommando/query-adskillelse findes allerede via MediatR; spørgsmålet er en separat read-side. Alle kandidater handler om musikkataloget, så read-modellen bygges i `music-catalog-service` efter udskillelsen (DB-synopsen afleveres efter SI-synopsen, så rækkefølgen passer). Kandidater fra DB-synopsen:
  - **A. Read-model i SQL** (denormaliseret tabel/view, triggers/stored procedures vs. applikation) — mest kontrollerede undersøgelse, ingen ny infrastruktur.
  - **B. Read-model i MongoDB** (release som ét dokument, opdateret fra events) — passer bedst med SI, men kræver at "RabbitMQ uden for scope" revurderes.
  - **C. Redis cache-aside** — lettest, men tyndest som CQRS.
- **CORS:** hverken `Gateway` eller QualityService har CORS, og frontendens nginx proxyer ikke API-kald. WASM på `:8000` → API på `:8080` er cross-origin. **Baseline 2026-12-08 bekræfter det:** login, katalog og QC-kø svarer 200 via curl, men ingen svar har `Access-Control-Allow-Origin`, og preflight (`OPTIONS`) giver 405 på både `:8080` og `:8081`. Frontenden i compose kan altså ikke kalde API'et fra browseren i dag — det er en eksisterende fejl, ikke en regression fra 2a. Løses af 2a.4 (CORS i api-gateway). Bemærk: Ocelot skal håndtere preflight, før auth-middleware afviser `OPTIONS` uden token.
- **Eksisterende fejl fundet under 2c (2026-12-08) — løses som separat opgave, ikke som del af udskillelsen.** Begge er verificeret til at findes i `Gateway` *før* 2c, så de er ikke regressioner.
  - **`ExceptionHandlingMiddleware` returnerer 200 ved fejl (alle services).** Den sætter ikke `StatusCode`, så validering, not found og crashes svarer `200 {"Message":"An unexpected error occurred."}`. Findes i Gateway, quality, user-management og podcast-catalog (kopieret). Maskerer fejl for frontend.
  - **Sikkerhed: `PostgresRoleService` validerer ikke `X-Worker-Key` (fundet under 2d, findes i alle kopier).** Den tjekker kun, om headeren *findes* og er ikke-tom — værdien sammenlignes ikke med `WorkerAuth:Key` (kommentaren i koden stoler på, at controlleren har valideret; det gør kun quality's worker-endpoints). Ocelot videresender headers, så en bruger med gyldig JWT kan sende `X-Worker-Key: x` gennem api-gatewayen og få DB-rollen `app_background_worker` i stedet for sin egen. Rollen er snæver (SELECT/UPDATE på `OutboxMessage`, SELECT/INSERT/DELETE på `ReleaseQcQueueItem`), men giver andre rettigheder end brugerens — fx DELETE i QC-køen. Mulige løsninger: valider nøglen i `PostgresRoleService`, og/eller fjern headeren for indgående requests i api-gatewayen.
  - **Løses efter 2d+2e**, når `Gateway` er væk (så kun quality, user-management, podcast-catalog og music-catalog skal rettes).
  - **Afsnit kan ikke oprettes (PodcastCatalog):** `CreateEpisode` sender ikke `Contributions` med i kommandoen, og det giver `ArgumentNullException` i handleren.
  - Ingen tests fanger nogen af dem.
- **`MusicQcOutboxProcessor`** er ikke registreret i DI og kalder `api/catalog/releases/...`-endpoints, der ikke findes. Død kode i dag — påvirker ikke 2a, men skal afklares i 2d.

## Verifikation (2a)
- `grep -rn "localhost:808" apps/frontend_service --include=*.razor --include=*.cs` → kun `API_BASE_URL`-fallbacks (8080).
- `docker compose -f apps/compose.dev.yaml up` → login, katalog og QC-kø virker via frontend.
- `curl localhost:8081` fejler (quality ikke eksponeret); direkte kald til `gateway` fra host fejler.
- Kald uden/med ugyldig token → 401 fra gatewayen (ses i api-gateway-log, ikke i service-log).
- `docker compose stop quality` → katalog virker stadig; `/api/qc/...` giver 502 fra gatewayen (input til synopsens testscenarie).
- OutboxWorker leverer en release til QC-køen via `quality:8081`.
- `dotnet build` + `dotnet test` på `apps/BreakingTheBeat.slnx` er grønne.
