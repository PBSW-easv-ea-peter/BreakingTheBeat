FROM mcr.microsoft.com/dotnet/runtime:10.0-noble AS base
WORKDIR /app

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "./"]
COPY ["outbox_worker_service/src/OutboxWorker/OutboxWorker.csproj", "outbox_worker_service/src/OutboxWorker/"]
# OutboxWorker læser outbox-tabellen via music-catalogs modul (MusicCatalogDbContext).
COPY ["music_catalog_service/src/MusicCatalog/MusicCatalogContext.csproj", "music_catalog_service/src/MusicCatalog/"]
RUN dotnet restore "outbox_worker_service/src/OutboxWorker/OutboxWorker.csproj"

COPY ["music_catalog_service/src/MusicCatalog/", "music_catalog_service/src/MusicCatalog/"]
COPY ["outbox_worker_service/src/", "outbox_worker_service/src/"]
RUN dotnet publish "outbox_worker_service/src/OutboxWorker/OutboxWorker.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "OutboxWorker.dll"]
