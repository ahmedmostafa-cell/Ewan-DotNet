# Schema of record

`ewan-schema.provisional.sql` is the Ewan MySQL schema the .NET backend maps to (design D3/D4). **Schema only — no data.**

| | |
|---|---|
| Status | **Provisional** — reconstructed from Laravel migrations. Replaced by the production schema-only export in S-015 (design D4), which must pass the drift test before any production switch. |
| Source | `AppGenesis-EG/Ewan-Laravel` `origin/release` (9be73a5; application code identical to the analysed tree), 84 migrations (`php artisan migrate --force`, PHP 8.2) |
| Server | `mysql:8.0` (8.0.46), `--default-authentication-plugin=mysql_native_password` |
| Dump | `mysqldump --no-data --skip-comments --skip-add-drop-table --skip-set-charset --compact`, `AUTO_INCREMENT=n` stripped, wrapped in `SET FOREIGN_KEY_CHECKS=0/1` |
| Contents | 80 tables (79 Ewan + Laravel's `migrations`, which is not mapped), all `utf8mb3` / `utf8mb3_unicode_ci`, 121 foreign keys |
| Not included | `db-scripts/` (data-only, no DDL) |

Regenerate: `tools/schema/regenerate-provisional-schema.sh <path-to-Ewan-Laravel>` (needs Docker and PHP 8.2 with `pdo_mysql`).

This file is loaded **only** into disposable test containers. No DDL is ever run against an Ewan database (constitution III).
