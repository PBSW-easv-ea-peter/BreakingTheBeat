FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base
WORKDIR /app
EXPOSE 8083

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "./"]
COPY ["podcast_catalog_service/src/PodcastCatalogService/PodcastCatalogService.csproj", "podcast_catalog_service/src/PodcastCatalogService/"]
COPY ["podcast_catalog_service/src/PodcastCatalog/PodcastCatalog.csproj", "podcast_catalog_service/src/PodcastCatalog/"]
RUN dotnet restore "podcast_catalog_service/src/PodcastCatalogService/PodcastCatalogService.csproj"

COPY ["podcast_catalog_service/src/", "podcast_catalog_service/src/"]
RUN dotnet publish "podcast_catalog_service/src/PodcastCatalogService/PodcastCatalogService.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "PodcastCatalogService.dll"]
