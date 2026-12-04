# syntax=docker/dockerfile:1
# Ewan API — multi-stage build, non-root runtime (spec FR-011, design D19).
# The combined gateway + Laravel + API image for Railway is S-013's scope (design D25).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json NuGet.config Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Ewan.Domain/Ewan.Domain.csproj src/Ewan.Domain/
COPY src/Ewan.Application/Ewan.Application.csproj src/Ewan.Application/
COPY src/Ewan.Infrastructure/Ewan.Infrastructure.csproj src/Ewan.Infrastructure/
COPY src/Ewan.API/Ewan.API.csproj src/Ewan.API/
RUN dotnet restore src/Ewan.API/Ewan.API.csproj
COPY src/ src/
RUN dotnet publish src/Ewan.API/Ewan.API.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
COPY docker/entrypoint.sh /usr/local/bin/entrypoint.sh
# Railway assigns PORT at runtime; 8080 is the local default.
ENV PORT=8080
EXPOSE 8080
USER app
ENTRYPOINT ["/bin/sh", "/usr/local/bin/entrypoint.sh"]
