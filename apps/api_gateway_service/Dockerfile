FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base
WORKDIR /app
EXPOSE 8080

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "./"]
COPY ["api_gateway_service/src/ApiGateway/ApiGateway.csproj", "api_gateway_service/src/ApiGateway/"]
RUN dotnet restore "api_gateway_service/src/ApiGateway/ApiGateway.csproj"

COPY ["api_gateway_service/src/", "api_gateway_service/src/"]
RUN dotnet publish "api_gateway_service/src/ApiGateway/ApiGateway.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ApiGateway.dll"]
