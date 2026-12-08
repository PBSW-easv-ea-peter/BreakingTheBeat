FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS base
WORKDIR /app
EXPOSE 8082

RUN apt-get update && \
    apt-get upgrade -y && \
    rm -rf /var/lib/apt/lists/*

USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["global.json", "./"]
COPY ["user_management_service/src/UserManagementService/UserManagementService.csproj", "user_management_service/src/UserManagementService/"]
COPY ["user_management_service/src/UserManagement/UserManagement.csproj", "user_management_service/src/UserManagement/"]
RUN dotnet restore "user_management_service/src/UserManagementService/UserManagementService.csproj"

COPY ["user_management_service/src/", "user_management_service/src/"]
RUN dotnet publish "user_management_service/src/UserManagementService/UserManagementService.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "UserManagementService.dll"]
