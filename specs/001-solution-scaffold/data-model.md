# Data Model: Solution Scaffold (S-001)

S-001 maps **no Ewan table** (S-002). Two artefacts only:

## SpikeProbe (test-only)

Lives only inside the provider spike's disposable MySQL container; never in the Ewan database; deleted with the container.

| Field | Type | Rules |
|---|---|---|
| Id | int, PK, auto-increment | |
| Name | varchar(50), nullable | |
| CreatedAt | datetime, nullable | used to store/read a zero date under the relaxed SQL mode |

Created by raw SQL in the test (no migrations, constitution III).

## LaravelSessionContract (value declaration)

Single declaration in `Ewan.Infrastructure.Persistence.Session`:

| Item | Value | Source |
|---|---|---|
| Charset / collation statement | `SET NAMES utf8 COLLATE utf8_unicode_ci` | Laravel `config/database.php` (`charset utf8`, `collation utf8_unicode_ci`) |
| SQL mode statement | `SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION'` | Laravel `MySqlConnector::setModes` with `strict=false` |
| Expected session read-back | `@@character_set_connection = utf8mb3`, `@@collation_connection = utf8mb3_unicode_ci`, `@@session.sql_mode = NO_ENGINE_SUBSTITUTION` | MySQL 8 naming |

Time zone: Laravel sets no session time zone for MySQL (it formats in PHP with `Asia/Riyadh`); S-002 verifies this against the Laravel connector before deciding whether a `time_zone` statement is part of the contract.
