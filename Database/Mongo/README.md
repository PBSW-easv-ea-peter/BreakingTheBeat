# Database (MongoDB)

MongoDB til QualityService: review-data og audit log i databasen `QualityControl`.

| Mappe | Indhold |
|---|---|
| `init/` | Init-script som Mongo-containeren kører ved første opstart. Opretter app-login (`readWrite` på `QualityControl`) |

Mongo kører som sit eget compose-projekt, så den kan nulstilles uden at røre Postgres eller RabbitMQ.

## Lokal database med Docker

Postgres skal køre først, fordi det er Postgres-projektet, der opretter netværket `breakingthebeat`.

```sh
cd Database/Mongo
cp .env.example .env          # sæt MONGO_ROOT_PASSWORD og MONGO_APP_PASSWORD
docker compose up -d
docker compose logs -f mongo  # følg init, stop med Ctrl+C
```

`MONGO_APP_USER` og `MONGO_APP_PASSWORD` skal have samme værdi her og i `apps/.env`.

Init kører kun, når volumen er tom. Ændres credentials eller init-scriptet, skal databasen genskabes (sletter alle dokumenter):

```sh
docker compose down -v && docker compose up -d
```

## Startrækkefølge

1. `Database/Postgres`: `docker compose up -d`
2. `Database/Mongo`: `docker compose up -d`
3. `apps`: `docker compose -f compose.dev.yaml up`

QualityService tjekker Mongo ved opstart. Er Mongo ikke klar, logges en warning, og servicen starter alligevel.
