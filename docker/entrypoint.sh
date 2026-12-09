#!/bin/sh
set -e
# Map Railway's PORT onto Kestrel.
export ASPNETCORE_HTTP_PORTS="${PORT:-8080}"
# R-05: check the settings and apply pending migrations before serving. A refusal or an unreachable database stops
# the container (the deploy fails visibly) instead of serving a broken API. Set EWAN_MIGRATE_ON_START=false only
# when migrations are applied by another step.
if [ "${EWAN_MIGRATE_ON_START:-true}" = "true" ]; then
  dotnet Ewan.API.dll migrate
fi
exec dotnet Ewan.API.dll
