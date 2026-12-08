FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base
WORKDIR /app
EXPOSE 8084

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "./"]
COPY ["music_catalog_service/src/MusicCatalogService/MusicCatalogService.csproj", "music_catalog_service/src/MusicCatalogService/"]
COPY ["music_catalog_service/src/MusicCatalog/MusicCatalogContext.csproj", "music_catalog_service/src/MusicCatalog/"]
RUN dotnet restore "music_catalog_service/src/MusicCatalogService/MusicCatalogService.csproj"

COPY ["music_catalog_service/src/", "music_catalog_service/src/"]
RUN dotnet publish "music_catalog_service/src/MusicCatalogService/MusicCatalogService.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "MusicCatalogService.dll"]
