# Tasks: Provisional Schema of Record & DB Session Contract (S-002)

Tests required; every test class `[Trait("Category","S002")]`.

## Phase 1: Setup
- [x] T001 Commit `db/schema/ewan-schema.provisional.sql` (from ground-check) with a `SET FOREIGN_KEY_CHECKS=0` / `=1` wrapper and `db/schema/README.md` (provenance, regeneration, S-015 replacement) (FR-001)
- [x] T002 [P] `tools/schema/regenerate-provisional-schema.sh`: runs Laravel migrations into a throw-away `mysql:8.0` and dumps the schema exactly as T001 (SC-004)
- [x] T003 [P] Central packages: `Microting.EntityFrameworkCore.MySql.NetTopologySuite` 10.0.14, `NetTopologySuite` (version resolved by the plugin); references: Domain → NetTopologySuite; Infrastructure → NTS plugin (Dapper stays pinned centrally and is referenced with the first registered raw query, D24)

## Phase 2: Foundational
- [x] T004 Move scaffolded entities to `src/Ewan.Domain/Entities/` (namespace `Ewan.Domain.Entities`) and the context to `src/Ewan.Infrastructure/Persistence/EwanDbContext.cs`; remove the database-level `UseCollation/HasCharSet` (server default of the recon container, not ours); keep table-level charsets (FR-002, FR-003)
- [x] T005 Update `ArchitectureFenceTests` only if needed (Domain must still reference no Ewan project); add `NetTopologySuite` to nothing else

## Phase 3: US1 — faithful map (P1)
- [x] T006 [P] [US1] `tests/Ewan.IntegrationTests/Infrastructure/SchemaDatabaseFixture.cs`: Testcontainers MySQL 8.0 → create database `ewan_test` → execute the schema file statement-by-statement (FR-007)
- [x] T007 [P] [US1] `SchemaDriftTests`: compare EF model ↔ `information_schema` (tables, columns, store type, nullability, max length, precision/scale, PK); ignore only `migrations` (FR-006, SC-001)
- [x] T008 [P] [US1] `EntityQueryTests`: query every entity set (`Take(1).ToListAsync()`) (SC-002); polygon round-trip on `districts.area` (US1-AS3)
- [x] T009 [P] [US1] `tests/Ewan.UnitTests/Domain/EntityConstructionTests.cs`: every `Ewan.Domain.Entities` type constructs; collection navigations are non-null empty (coverage of entity initialisers)

## Phase 4: US2 — Laravel session parity (P1)
- [x] T010 [US2] `src/Ewan.Infrastructure/Persistence/Connection/LaravelConnectionOptions.cs`: one declaration of the connection-string options (`TreatTinyAsBoolean=false`, `GuidFormat=None`, `ConvertZeroDateTime=true`) applied with `MySqlConnectionStringBuilder` (FR-003, FR-004)
- [x] T011 [US2] `IEwanConnectionFactory` (Application, `Persistence` folder) + `EwanConnectionFactory` (Infrastructure): `OpenAsync()` returns an open `DbConnection` with options + session statements applied; `AddInfrastructure` registers it and `EwanDbContext` (`UseMySql(..., MySqlServerVersion 8.0, o => o.UseNetTopologySuite())` + `LaravelSessionInterceptor`) from `ConnectionStrings:Ewan` (FR-004, FR-005)
- [x] T012 [US2] `tools/schema/session-parity-probe.php`: PDO with Laravel's `mysql` connection settings (charset utf8, collation utf8_unicode_ci, `sql_mode=NO_ENGINE_SUBSTITUTION`, `PDO::ATTR_EMULATE_PREPARES => false`, as Laravel's Connector defaults) runs the 7 cases against the T006 schema in a disposable container; writes `tests/Ewan.IntegrationTests/Persistence/session-parity.expected.json` (FR-008)
- [x] T013 [US2] `SessionParityTests`: run the 7 cases via EF (`EwanDbContext`) and via the factory (raw `DbCommand`); assert equality with the JSON (SC-003); raw tinyint (value 2) and non-GUID char(36) reads (US2-AS3/4)
- [x] T014 [US2] `ConnectionFactoryTests`: session state on fresh open and on pooled reuse after a mutation; `LaravelConnectionOptionsTests` (unit) for the option values

## Phase 5: Polish
- [x] T015 Red-first demos (quickstart §3): RD-1 drop a mapped column from the EF model → drift fails; RD-2 `TreatTinyAsBoolean=true` → raw tinyint test fails; RD-3 remove session statement from the factory → parity fails; RD-4 remove `UseNetTopologySuite` → polygon test fails
- [x] T016 Gates: build `--no-incremental`, full suite, coverage gate, format; verification-record.md
