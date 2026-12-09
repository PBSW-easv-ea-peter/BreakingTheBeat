# Build context: ./apps, e.g. from ./apps:
#   docker build -f frontend_service/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build

# global.json sits in /src, so it applies to every dotnet command below.
WORKDIR /src

COPY ["global.json", "./"]
COPY ["frontend_service/src/Frontend/Frontend.csproj", "frontend_service/src/Frontend/"]
COPY ["frontend_service/src/Frontend.Wasm/Frontend.Wasm.csproj", "frontend_service/src/Frontend.Wasm/"]
RUN dotnet restore "frontend_service/src/Frontend.Wasm/Frontend.Wasm.csproj"

COPY ["frontend_service/src/Frontend/", "frontend_service/src/Frontend/"]
COPY ["frontend_service/src/Frontend.Wasm/", "frontend_service/src/Frontend.Wasm/"]

RUN dotnet publish "frontend_service/src/Frontend.Wasm/Frontend.Wasm.csproj" -c Release -o /app/publish --no-restore

# The published app is static files only, so nginx serves it.
FROM nginx:alpine AS final

COPY ["frontend_service/nginx.conf", "/etc/nginx/conf.d/default.conf"]

COPY --from=build /app/publish/wwwroot /usr/share/nginx/html

EXPOSE 8000
