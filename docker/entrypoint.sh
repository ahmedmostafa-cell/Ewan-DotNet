#!/bin/sh
set -e
# Map Railway's PORT onto Kestrel.
export ASPNETCORE_HTTP_PORTS="${PORT:-8080}"
exec dotnet Ewan.API.dll
