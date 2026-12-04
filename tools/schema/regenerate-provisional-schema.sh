#!/usr/bin/env bash
# Regenerates db/schema/ewan-schema.provisional.sql from the Laravel migrations (design D4).
# Usage: tools/schema/regenerate-provisional-schema.sh <path-to-Ewan-Laravel-checkout-at-origin/release>
# Needs: Docker, PHP 8.2 with pdo_mysql. Uses a throw-away container; never touches a real database.
set -euo pipefail
laravel="${1:?path to Ewan-Laravel}"
repo="$(cd "$(dirname "$0")/../.." && pwd)"
out="$repo/db/schema/ewan-schema.provisional.sql"
name="ewan-schema-regen-$$"
pw="$(head -c 16 /dev/urandom | od -An -tx1 | tr -d ' \n')"
port="${SCHEMA_REGEN_PORT:-3311}"

cleanup() { docker rm -f "$name" >/dev/null 2>&1 || true; }
trap cleanup EXIT

docker run -d --name "$name" -e MYSQL_ROOT_PASSWORD="$pw" -e MYSQL_DATABASE=ewan_recon -p "$port:3306" \
  mysql:8.0 --default-authentication-plugin=mysql_native_password >/dev/null
until docker exec "$name" mysql -uroot -p"$pw" -e "select 1" >/dev/null 2>&1; do sleep 2; done

(cd "$laravel" && DB_CONNECTION=mysql DB_HOST=127.0.0.1 DB_PORT="$port" DB_DATABASE=ewan_recon \
  DB_USERNAME=root DB_PASSWORD="$pw" php artisan migrate --force)

{
  echo "-- Ewan schema of record (PROVISIONAL, design D4). Schema only - no data. See db/schema/README.md."
  echo "SET FOREIGN_KEY_CHECKS=0;"
  docker exec "$name" mysqldump -uroot -p"$pw" --no-data --skip-comments --skip-add-drop-table \
    --skip-set-charset --compact ewan_recon 2>/dev/null | sed -E 's/ AUTO_INCREMENT=[0-9]+//'
  echo "SET FOREIGN_KEY_CHECKS=1;"
} > "$out"
echo "wrote $out ($(grep -c 'CREATE TABLE' "$out") tables)"
