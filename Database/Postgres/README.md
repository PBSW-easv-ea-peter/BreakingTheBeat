# Database (Postgres)

Skemaet ejes af SQL-filerne her, ikke af EF Core-migrations.

| Mappe | Indhold |
|---|---|
| `baseline/` | Fuldt skema pr. database: `NN_<Database>.sql`. `00_Roles.sql` er cluster-niveau |
| `seed/` | Testdata pr. database, samme navnekonvention som baseline |
| `migrations/<Database>/` | Flyway-migrations pr. database, efter baseline (`V2__...sql` og frem) |
| `experiments/` | Afprøvning, køres aldrig automatisk |
| `init/` | Init-script som Postgres-containeren kører ved første opstart |

Filnavnet bestemmer målet: `02_PodcastCatalog.sql` køres mod databasen `PodcastCatalog`. Tallet bestemmer rækkefølgen.

## Lokal database med Docker

```sh
cd Database/Postgres
cp .env.example .env          # sæt POSTGRES_PASSWORD og APP_DB_PASSWORD
docker compose up -d
docker compose logs -f postgres   # følg init, stop med Ctrl+C
```

Init kører kun, når volumen er tom. Når baseline eller seed er ændret, skal databasen genskabes:

```sh
docker compose down -v && docker compose up -d
```

Fejler en SQL-fil, stopper init (`ON_ERROR_STOP`). Fejlen står i loggen.

## Migrations (Flyway)

`docker compose up -d` starter også én Flyway-container pr. database (`migrate-musiccatalog` osv.). De venter, til Postgres er klar, kører `flyway migrate` mod deres database og stopper igen.

- Baseline tæller som version 1. Første gang Flyway møder en database, registrerer den baseline i `flyway_schema_history` uden at køre noget (`baselineOnMigrate`).
- Nye ændringer lægges i `migrations/<Database>/` som `V2__beskrivelse.sql`, `V3__...` osv. Filen køres kun mod den database, hvis mappe den ligger i.
- Skriv ikke `BEGIN`/`COMMIT` i migrations. Flyway kører hver fil i sin egen transaktion.
- En migration, der er kørt, må ikke ændres. Flyway tjekker checksummen og fejler. Ret i stedet med en ny migration.
- Kør migrations igen mod en kørende database (fx efter en ny fil):

```sh
docker compose up migrate-musiccatalog          # én database
docker compose logs migrate-musiccatalog        # se resultatet
```

Flyway logger ind som `POSTGRES_USER` fra `.env`.

## Forbind applikationerne

Appsene forbinder med login-roller, ikke som `postgres`. Sæt connection strings med user-secrets (de ligger ikke i repoet):

```sh
# Gateway: app_gateway (skifter rolle med SET ROLE pr. request)
cd apps/gateway_service/src/Gateway
dotnet user-secrets set "ConnectionStrings:MusicCatalogDb"        "Host=localhost;Port=5432;Database=MusicCatalog;Username=app_gateway;Password=<APP_DB_PASSWORD>"
dotnet user-secrets set "ConnectionStrings:PodcastCatalogDb"      "Host=localhost;Port=5432;Database=PodcastCatalog;Username=app_gateway;Password=<APP_DB_PASSWORD>"
dotnet user-secrets set "ConnectionStrings:UserManagementDb"      "Host=localhost;Port=5432;Database=UserManagement;Username=app_gateway;Password=<APP_DB_PASSWORD>"
dotnet user-secrets set "ConnectionStrings:MusicQualityControlDb" "Host=localhost;Port=5432;Database=MusicQualityControl;Username=app_gateway;Password=<APP_DB_PASSWORD>"
dotnet user-secrets set "Jwt:Key"        "<mindst 32 tilfældige tegn>"
dotnet user-secrets set "WorkerAuth:Key" "<delt nøgle med OutboxWorker>"

# OutboxWorker: app_outbox_worker
cd ../../../outbox_worker_service/src/OutboxWorker
dotnet user-secrets set "ConnectionStrings:MusicCatalogDb" "Host=localhost;Port=5432;Database=MusicCatalog;Username=app_outbox_worker;Password=<APP_DB_PASSWORD>"
dotnet user-secrets set "WorkerAuth:Key" "<samme nøgle som i Gateway>"
```

## Roller

| Rolle | Bruges af | Rettigheder (kort) |
|---|---|---|
| `app_gateway` (LOGIN) | Gateway | Ingen i sig selv. Skal altid `SET ROLE` til en af nedenstående |
| `app_outbox_worker` (LOGIN) | OutboxWorker | Arver `app_background_worker` |
| `app_anon` | Login-flowet | Læse Identity-tabeller, opdatere `AspNetUsers` |
| `app_admin` | Identity-rollen Admin | Alt i alle fire databaser |
| `app_content_creator` | Content creator | Læse og skrive i Music- og PodcastCatalog |
| `app_quality_controller` | Quality controller | Læse Music- og PodcastCatalog og QC-køen, oprette podcast-contributors |
| `app_background_worker` | OutboxWorker og QualityServices RabbitMQ-consumer | Læse og opdatere `OutboxMessage`, tilføje og fjerne i QC-køen |

Rollerne er udledt af `PostgresRoleService` og `[Authorize]`-attributterne. GRANTs ligger i bunden af hver baseline-fil.

## Seed-data

Fiktive data. ID'er er deterministiske (`md5('<type>:<nøgle>')::uuid`), så de er ens ved hver genopbygning.

- **MusicCatalog:** 12 releases (én dobbelt-LP), 112 tracks, 15 contributors og 5 labels. De 3 releases med status `ReadyForQc` har en ubehandlet `OutboxMessage`, så QC-køen fyldes, når OutboxWorker kører.
- **PodcastCatalog:** 12 podcasts, 21 sæsoner og 129 afsnit. Værterne står både på podcasten og på hvert afsnit, og gæster kun på afsnit.
- **UserManagement:** én testbruger pr. rolle. **Kun til lokal udvikling.**

| E-mail | Rolle | Password |
|---|---|---|
| `admin@btb.test` | Admin | `Test1234!` |
| `creator@btb.test` | Content creator | `Test1234!` |
| `qc@btb.test` | Quality controller | `Test1234!` |

## Overvejelser (ikke implementeret)

- **Unik ISRC og EAN (MusicCatalog).** I praksis er ISRC unik pr. optagelse og EAN unik pr. udgivelse. Domænet håndhæver det ikke i dag, så det ville være en ny regel og ikke en spejling af eksisterende kode. Kandidat til en migration.
- **Unikt index på `ReleaseQcQueueItem.ReleaseId`.** Events leveres "mindst én gang". `SubmitReleaseToQcHandler` springer en udgivelse over, hvis den allerede ligger i QC-køen, så en gensendt besked giver ikke en dublet, så længe QualityService kører som én instans. Kører den som flere instanser, kan to beskeder nå forbi tjekket samtidig, og så bør indexet gøres unikt.
- **Podcast-endpoints uden rollekrav.** `PodcastController` kræver kun et gyldigt token, ikke en bestemt rolle. Databasen giver kun Admin og Content creator skriveadgang, så en Quality controller, der prøver at oprette en podcast, bliver afvist i databasen i stedet for i API'et. Bør strammes med `[Authorize(Roles = ...)]`.
