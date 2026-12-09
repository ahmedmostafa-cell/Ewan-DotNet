# syntax=docker/dockerfile:1
# Ewan API — multi-stage build, non-root runtime (spec FR-011, design D19; R-05 deployment).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json NuGet.config Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Ewan.Domain/Ewan.Domain.csproj src/Ewan.Domain/
COPY src/Ewan.Application/Ewan.Application.csproj src/Ewan.Application/
COPY src/Ewan.Infrastructure/Ewan.Infrastructure.csproj src/Ewan.Infrastructure/
COPY src/Ewan.API/Ewan.API.csproj src/Ewan.API/
COPY tools/Ewan.Seeder/Ewan.Seeder.csproj tools/Ewan.Seeder/
RUN dotnet restore src/Ewan.API/Ewan.API.csproj && dotnet restore tools/Ewan.Seeder/Ewan.Seeder.csproj
COPY src/ src/
COPY tools/Ewan.Seeder/ tools/Ewan.Seeder/
RUN dotnet publish src/Ewan.API/Ewan.API.csproj -c Release -o /app --no-restore \
 && dotnet publish tools/Ewan.Seeder/Ewan.Seeder.csproj -c Release -o /seeder --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
# The simulation seeder (R-02) ships for dev servers; it refuses ASPNETCORE_ENVIRONMENT=Production by itself.
COPY --from=build /seeder /seeder
COPY docker/entrypoint.sh /usr/local/bin/entrypoint.sh
# Uploads live on a volume mounted here (Laravel:StorageRoot); created owned by the runtime user so a fresh named
# volume inherits writable ownership.
RUN mkdir -p /data/storage/public && chown -R app:app /data/storage
ENV PORT=8080 \
    Laravel__StorageRoot=/data/storage \
    Laravel__FilesystemDriver=public
EXPOSE 8080
USER app
# Container health = `ready` (settings, database reachable with no pending migration, Redis answers). The consumer
# /health stays Laravel's static answer; no new HTTP route.
HEALTHCHECK --interval=30s --timeout=10s --start-period=60s --retries=3 CMD ["dotnet", "/app/Ewan.API.dll", "ready"]
ENTRYPOINT ["/bin/sh", "/usr/local/bin/entrypoint.sh"]
