# Build context: ./apps, e.g. from ./apps:
#   docker build -f gateway_service/Dockerfile .

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base

WORKDIR /app
EXPOSE 8080

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build

ARG BUILD_CONFIGURATION=Release

# global.json sits in /src, so it applies to every dotnet command below.
WORKDIR /src

COPY ["global.json", "./"]
COPY ["gateway_service/src/Gateway/Gateway.csproj", "gateway_service/src/Gateway/"]
COPY ["gateway_service/src/Modules/PodcastCatalog/PodcastCatalog.csproj", "gateway_service/src/Modules/PodcastCatalog/"]
COPY ["gateway_service/src/Modules/MusicCatalog/MusicCatalogContext.csproj", "gateway_service/src/Modules/MusicCatalog/"]
COPY ["gateway_service/src/Modules/UserManagement/UserManagement.csproj", "gateway_service/src/Modules/UserManagement/"]
COPY ["gateway_service/src/SharedKernel/SharedKernel.csproj", "gateway_service/src/SharedKernel/"]
COPY ["shared/src/RabbitMqMessaging/RabbitMqMessaging.csproj", "shared/src/RabbitMqMessaging/"]

RUN dotnet restore "gateway_service/src/Gateway/Gateway.csproj"

COPY ["gateway_service/src/", "gateway_service/src/"]
COPY ["shared/src/RabbitMqMessaging/", "shared/src/RabbitMqMessaging/"]

RUN dotnet publish "gateway_service/src/Gateway/Gateway.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final

WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "Gateway.dll"]
