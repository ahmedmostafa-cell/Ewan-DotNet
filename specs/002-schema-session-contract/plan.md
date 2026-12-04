# Implementation Plan: Provisional Schema of Record & DB Session Contract (S-002)

**Branch**: `002-schema-session-contract` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

## Clarifications (answered by the loop, `docs/STORY-LOOP.md` §1 — technical, not owner-class)

- Q: Where do the 79 entity classes live, given `districts.area` needs a geometry type? → A: `Ewan.Domain/Entities` (plain classes, fluent mapping only); `Ewan.Domain` takes a dependency on **NetTopologySuite** (a pure geometry library, no EF/ORM coupling). Reason: design D6 puts entities in Domain; the alternative (a value converter to a home-grown type) adds an abstraction for one column.
- Q: How are raw values preserved? → A: connection options `Treat Tiny As Boolean=false`, `GuidFormat=None`, `Convert Zero Datetime=true` are part of the D28 contract, declared once in `LaravelConnectionOptions`. Reason: Laravel reads raw integers/strings; strict mode is off, so non-0/1 tinyints and non-GUID strings may exist in production.
- Q: How is Laravel's session behaviour proven? → A: a PHP/PDO probe using Laravel's exact `mysql` connection settings records the expected values once (committed JSON); .NET asserts them. Reason: proves parity against the real client stack, keeps CI PHP-free.

## Summary

Commit the reconstructed schema (80 tables) with a regeneration script; scaffold the 79 tables database-first (done in ground-check with Microting 10.0.14 + NetTopologySuite plugin, raw tinyint/char(36)); move entities to Domain and the context to Infrastructure; add `LaravelConnectionOptions` + `EwanConnectionFactory` (one declaration of connection options and session statements for EF and Dapper); register `EwanDbContext`; add a schema-load test fixture, a drift test, an all-entities query test, and PDO-recorded session-parity cases on both paths.

## Technical Context

**New packages**: `Microting.EntityFrameworkCore.MySql.NetTopologySuite` 10.0.14 (Infrastructure), `NetTopologySuite` 2.6.0 (Domain; the plugin's dependency, pinned centrally). Dapper stays centrally pinned only until the first registered raw query (D24).
**Schema source**: Laravel `origin/release` (application code identical to the analysed tree), `php artisan migrate --force` into `mysql:8.0` (8.0.46), `mysqldump --no-data --skip-comments --skip-add-drop-table --skip-set-charset --compact`, `AUTO_INCREMENT=n` stripped.
**Testing**: Testcontainers MySQL 8.0; `SchemaDatabaseFixture` creates the DB from the schema file (`SET FOREIGN_KEY_CHECKS=0` during load).

## Constitution Check
| Principle | Check | Result |
|---|---|---|
| I contract | No route; data-layer only | PASS |
| II proven vs Laravel | Parity values recorded from PHP/PDO with Laravel's settings | PASS |
| III schema | DDL only in `db/schema/` + test fixture; no migrations; scaffolding is a dev-time tool, not run in the product | PASS |
| IV architecture | Entities Domain, context Infrastructure; Domain gains NetTopologySuite (pure lib) — fence allow-list updated | PASS (justified) |
| V tests/coverage | Domain entities covered by an all-entities construction test; factory/options covered by integration + unit tests | PASS |
| VII coexistence | One declaration of connection + session contract for EF and Dapper | PASS |

## Project Structure

```text
db/schema/ewan-schema.provisional.sql        # schema of record (provisional)
db/schema/README.md                          # provenance, regeneration, S-015 replacement
tools/schema/regenerate-provisional-schema.sh
tools/schema/session-parity-probe.php        # PDO with Laravel's mysql connection settings → JSON
tests/Ewan.IntegrationTests/Persistence/session-parity.expected.json
src/Ewan.Domain/Entities/*.cs                # 79 scaffolded entities
src/Ewan.Infrastructure/Persistence/EwanDbContext.cs
src/Ewan.Infrastructure/Persistence/Connection/LaravelConnectionOptions.cs
src/Ewan.Infrastructure/Persistence/Connection/EwanConnectionFactory.cs   # IEwanConnectionFactory in Application
tests/Ewan.IntegrationTests/Infrastructure/SchemaDatabaseFixture.cs
tests/Ewan.IntegrationTests/Persistence/{SchemaDriftTests,EntityQueryTests,SessionParityTests,ConnectionFactoryTests}.cs
tests/Ewan.UnitTests/Domain/EntityConstructionTests.cs
tests/Ewan.UnitTests/Persistence/LaravelConnectionOptionsTests.cs
```

## Deviations
- **Test containers**: each integration test class takes its own `SchemaDatabaseFixture` (one MySQL container per class) instead of D17's one container per run with a Respawn reset per class. Acceptable for S-002's five classes; the shared container + Respawn reset moves into **S-004**, which builds the seed snapshot Respawn must reload (design §6.1 row S-004 updated).

## Complexity Tracking
None.
