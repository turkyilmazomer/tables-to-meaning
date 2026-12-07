# syntax=docker/dockerfile:1

# ---------- 1. Web build (React + Vite) ----------
# The build stages run on the build machine's platform; their output is platform-independent (portable .NET publish).
FROM --platform=$BUILDPLATFORM node:22.23.5-alpine AS web-build
WORKDIR /web
COPY web/package.json web/package-lock.json web/.npmrc ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# ---------- 2. API build (.NET) ----------
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.301 AS api-build
WORKDIR /src
# Restore first (cached unless project files or build settings change).
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/TablesToMeaning.Domain/TablesToMeaning.Domain.csproj src/TablesToMeaning.Domain/
COPY src/TablesToMeaning.Application/TablesToMeaning.Application.csproj src/TablesToMeaning.Application/
COPY src/TablesToMeaning.Infrastructure/TablesToMeaning.Infrastructure.csproj src/TablesToMeaning.Infrastructure/
COPY src/TablesToMeaning.Infrastructure.Semantics/TablesToMeaning.Infrastructure.Semantics.csproj src/TablesToMeaning.Infrastructure.Semantics/
COPY src/TablesToMeaning.ServiceDefaults/TablesToMeaning.ServiceDefaults.csproj src/TablesToMeaning.ServiceDefaults/
COPY src/TablesToMeaning.Api/TablesToMeaning.Api.csproj src/TablesToMeaning.Api/
RUN dotnet restore src/TablesToMeaning.Api/TablesToMeaning.Api.csproj
COPY src/ src/
RUN dotnet publish src/TablesToMeaning.Api/TablesToMeaning.Api.csproj \
    --configuration Release --no-restore --output /app/publish -p:UseAppHost=false

# ---------- 3. Runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_NOLOGO=true \
    Sessions__Root=/tmp/sessions
COPY --from=api-build /app/publish ./
COPY --from=web-build /web/dist ./wwwroot
# Bundled sample databases with their licenses (read from /app/samples; sessions go to /tmp).
COPY samples/ ./samples/
# The sessions folder for a volume (docker-compose.yml mounts one at /data); the default without it is /tmp/sessions.
RUN mkdir -p /data && chown $APP_UID /data
EXPOSE 8080
# Non-root user shipped with the .NET images. docker-compose.yml also makes the filesystem read-only except /tmp.
USER $APP_UID
ENTRYPOINT ["dotnet", "TablesToMeaning.Api.dll"]
