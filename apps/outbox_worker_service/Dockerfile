# aspnet frem for runtime: referencen til Gateway (webprojekt) trækker Microsoft.AspNetCore.App med.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base
WORKDIR /app

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "./"]
# OutboxWorker refererer Gateway og MusicCatalogContext (midlertidig kobling, fjernes i 2d),
# så hele gateway_service/src skal med i build-konteksten.
COPY ["gateway_service/src/", "gateway_service/src/"]
COPY ["outbox_worker_service/src/", "outbox_worker_service/src/"]
# Referencen til Gateway (webprojekt) trækker dens appsettings.json med i publish-output,
# hvilket kolliderer med workerens egen (NETSDK1152). Fejlen slås fra, og workerens egne
# appsettings kopieres eksplicit ind bagefter, så det er dem, der gælder. Fjernes i 2d.
RUN dotnet publish "outbox_worker_service/src/OutboxWorker/OutboxWorker.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    /p:UseAppHost=false \
    /p:ErrorOnDuplicatePublishOutputFiles=false && \
    cp outbox_worker_service/src/OutboxWorker/appsettings*.json /app/publish/

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "OutboxWorker.dll"]
