# Feature Specification: Provisional Schema of Record & DB Session Contract (S-002)

**Feature Branch**: `002-schema-session-contract`
**Created**: 2026-12-04
**Status**: Draft
**Input**: Design §6.1 row 2 — "Provisional schema + DB session contract (D28): reconstruction (D4), database-first EF mapping of all 79 tables, connection factory shared by EF/Dapper, drift test, synthetic session-parity cases". Decisions D2, D3, D4, D7, D24, D28; constitution III, VII.

## Context

Every later story reads and writes the **shared production MySQL database** that Laravel also uses, without ever changing its schema (D3). This story gives the .NET backend an exact, tested map of that database and guarantees that every .NET connection behaves like a Laravel connection at the session level, so the two runtimes see and write identical data.

**Ground-check (2026-12-04, measured)**
| Item | State |
|---|---|
| `LaravelSessionContract` + `LaravelSessionInterceptor` (S-001) | Exists — 2 statements, applied on every EF open |
| Provider `Microting.EntityFrameworkCore.MySql` 10.0.14 | Exists in Ewan.Infrastructure |
| Production schema export | **Missing** (Railway access pending, design §10 B/C) → provisional reconstruction (D4) |
| Reconstructed schema | Produced in ground-check: Laravel `origin/release` migrations (84) run by PHP 8.2 into `mysql:8.0` (8.0.46) → **80 tables** (79 + `migrations`), all `utf8mb3`/`utf8mb3_unicode_ci`, 121 FKs; `db-scripts/` is data-only (no DDL) |
| EF mapping / DbContext / connection factory / drift test | Missing |
| Spatial column | `districts.area` is `polygon` (needs a spatial type mapping) |
| Numeric columns | No `FLOAT` columns; money/coords are `double`/`double(p,s)` (corrects analysis 03/06 hedge on "FLOAT lat/lng") |

**Scope**: greenfield (mapping, factory, tests) + extend-only (session contract).

## User Scenarios & Testing *(mandatory)*

Actors: implementing agent (later stories), reviewer, operator.

### User Story 1 — Later stories query and write any Ewan table through a faithful map (P1)

A developer writing a route handler can read and write any of the 79 Ewan tables through the data context, with names, types, nullability, keys and relationships exactly as in the database, and without the schema ever being modified.

**Independent Test**: load the schema of record into a disposable MySQL; for every mapped entity, query it; compare the mapped model to the live catalogue.

**Acceptance Scenarios**:
1. **Given** the schema of record loaded in a disposable MySQL 8.0, **When** the drift check compares every mapped table/column (name, store type, nullability, max length, precision/scale, key) with the live catalogue, **Then** there are zero differences and zero unmapped tables (except Laravel's `migrations`).
2. **Given** the context, **When** each of the 79 entity sets is queried, **Then** every query succeeds.
3. **Given** a polygon stored in `districts.area`, **When** it is read through the context, **Then** its coordinates round-trip unchanged.
4. **Given** the production schema export becomes available, **When** it replaces the provisional file, **Then** the same drift check reports any difference (S-015 gate).

### User Story 2 — .NET connections behave like Laravel connections (P1)

Any connection the backend opens — through the data context or the raw-SQL path — has Laravel's session state, so the server treats .NET's statements exactly as Laravel's: lenient SQL mode, `utf8` charset.

**Independent Test**: run the session-parity cases on both paths and compare against values recorded from a real Laravel/PDO connection.

**Acceptance Scenarios**:
1. **Given** a raw-SQL connection from the factory, **When** it is opened (fresh or pooled reuse after a session change), **Then** it reports the contract's SQL mode, charset and collation.
2. **Given** the parity cases (zero date, invalid enum value, over-length string, Arabic text, 4-byte emoji into a `utf8` column, double round-trip, non-aggregated `GROUP BY`), **When** executed through .NET, **Then** the stored/returned values equal those recorded from Laravel's PDO connection with Laravel's settings, case by case.
3. **Given** a tinyint column holding a value other than 0/1, **When** read through the context, **Then** the raw value is preserved (not coerced to a boolean).
4. **Given** a `char(36)` UUID column holding a non-GUID string, **When** read, **Then** the raw string is returned without error.

### Edge Cases
- Laravel's `migrations` table exists in the database but is not mapped (never used by the API); the drift check ignores exactly that table.
- A column the provider cannot map would be silently skipped by scaffolding → the drift check must fail on any missing column.
- The schema file must load into an empty database regardless of table order (FK checks disabled during load).

## Requirements *(mandatory)*

- **FR-001**: The repository MUST contain the provisional schema of record `db/schema/ewan-schema.provisional.sql` (schema only, no data, no AUTO_INCREMENT counters) and a reproducible regeneration script documenting its source (Laravel `origin/release` migrations, MySQL 8.0).
- **FR-002**: The 79 Ewan tables MUST be mapped database-first: entity classes in `Ewan.Domain` (no EF dependency; spatial values use the NetTopologySuite geometry type), the context and all fluent mappings (legacy table/column names, keys, indexes, relationships, charsets) in `Ewan.Infrastructure`. The `migrations` table MUST NOT be mapped.
- **FR-003**: Column mapping MUST preserve raw database values: `tinyint` as integers (no boolean coercion), `char(36)` as strings (no GUID coercion), zero dates readable without error, `polygon` as a geometry value.
- **FR-004**: A single connection factory in Infrastructure MUST produce connections for both EF and raw SQL (Dapper, D24), with the connection-string options of FR-003 and the D28 session statements applied on every open, including pooled reuse.
- **FR-005**: The context MUST be registered through `AddInfrastructure` from configuration key `ConnectionStrings:Ewan`, with the session interceptor and the spatial plugin, and a fixed server version (no startup round-trip).
- **FR-006**: A drift test MUST load `db/schema/ewan-schema.provisional.sql` into a disposable MySQL 8.0 and fail on any difference between the EF model and the live catalogue (tables, columns, store types, nullability, lengths, precision/scale, primary keys).
- **FR-007**: A schema-load helper for tests MUST create a fresh database from the schema file (shared by later stories' integration tests).
- **FR-008**: The session-parity cases of US2-AS2 MUST be recorded once from a real PHP/PDO connection configured exactly like Laravel's `mysql` connection (`tools/schema/session-parity-probe.php` → committed expected-values JSON) and asserted by .NET tests on both the EF and the raw-SQL path.
- **FR-009**: No DDL may run against any Ewan database; DDL appears only in the schema file loaded into disposable test containers (constitution III). The S-001 no-migrations fence stays green.

### Key Entities
- **Schema of record**: the DDL file describing the 80 tables; provisional until S-015 reconciles the production export.
- **Ewan entities (79)**: one per table, legacy names mapped.
- **Session-parity case**: SQL input → value Laravel/PDO stores/returns → value .NET must produce.

## Success Criteria *(mandatory)*
- **SC-001**: 79/79 tables and 100% of their columns mapped; drift check reports 0 differences.
- **SC-002**: 79/79 entity sets queryable on the loaded schema.
- **SC-003**: 7/7 session-parity cases equal Laravel's recorded values on both connection paths.
- **SC-004**: The regeneration script reproduces the schema file byte-identically from the same Laravel commit.
- **SC-005**: Zero DDL statements outside `db/schema/` and test fixtures (fence).

## Assumptions
- Until S-015, the reconstruction from migrations is the schema of record (D4); known production hotfixes are unknown and will surface in S-015's drift run.
- MySQL 8.0 server defaults (container) stand in for production server settings until S-015.
- PHP 8.2 with `pdo_mysql` is available locally to record parity values; CI asserts against the committed JSON and does not need PHP.
