# Build context: ./apps, e.g. from ./apps:
#   docker build -f quality_service/Dockerfile .

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base

WORKDIR /app

# QualityService listens on 8081 (the aspnet image defaults to 8080).
ENV ASPNETCORE_HTTP_PORTS=8081
EXPOSE 8081

# libgssapi-krb5-2: Npgsql probes for it at start-up (Kerberos login, which we don't use) and
# logs "Cannot load library libgssapi_krb5.so.2" when it is missing.
RUN apt-get update && \
    apt-get upgrade -y && \
    apt-get install -y --no-install-recommends libgssapi-krb5-2 && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build

ARG BUILD_CONFIGURATION=Release

# global.json sits in /src, so it applies to every dotnet command below.
WORKDIR /src

COPY ["global.json", "./"]
COPY ["quality_service/src/QualityService/QualityService.csproj", "quality_service/src/QualityService/"]
COPY ["quality_service/src/MusicQualityControl/MusicQualityControl.csproj", "quality_service/src/MusicQualityControl/"]
COPY ["shared/src/RabbitMqMessaging/RabbitMqMessaging.csproj", "shared/src/RabbitMqMessaging/"]

RUN dotnet restore "quality_service/src/QualityService/QualityService.csproj"

COPY ["quality_service/src/", "quality_service/src/"]
COPY ["shared/src/RabbitMqMessaging/", "shared/src/RabbitMqMessaging/"]

RUN dotnet publish "quality_service/src/QualityService/QualityService.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final

WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "QualityService.dll"]
