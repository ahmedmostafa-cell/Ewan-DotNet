# Tasks: Solution Scaffold (S-001)

**Input**: `specs/001-solution-scaffold/` — plan.md, spec.md, research.md, data-model.md, contracts/health.md, quickstart.md
**Tests**: REQUIRED (constitution V). Every test class carries `[Trait("Category","S001")]`. Write each test first and see it fail for the right reason before the implementation task that satisfies it.
**Paths**: repository root `D:\Ewan-DotNet\Ewan-DotNet`.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup (shared)

- [x] T001 Create `global.json` pinning SDK `10.0.401` with `"rollForward": "latestPatch"` (FR-005)
- [x] T002 Create `Directory.Build.props`: `TargetFramework net10.0`, `Nullable enable`, `ImplicitUsings enable`, `LangVersion latest`, `TreatWarningsAsErrors true`, `AnalysisLevel latest-recommended`, `EnforceCodeStyleInBuild true` (FR-006)
- [x] T003 Create `Directory.Packages.props` with `ManagePackageVersionsCentrally=true`, `CentralPackageTransitivePinningEnabled=true` and the `PackageVersion` entries listed in research.md R1 (FR-006, FR-007)
- [x] T004 [P] Create `.editorconfig` (C# conventions, 4-space indent, file-scoped namespaces, `dotnet_diagnostic` severities aligned with `latest-recommended`) and extend `.gitignore` with `TestResults/`, `coverage/`, `.env`
- [x] T005 [P] Create `.config/dotnet-tools.json` with `dotnet-reportgenerator-globaltool` pinned to the latest 5.x stable (research R4)
- [x] T006 Create the 8 projects and `Ewan.sln`: `src/Ewan.Domain` (classlib), `src/Ewan.Application` (classlib), `src/Ewan.Infrastructure` (classlib), `src/Ewan.API` (web, Minimal API, no controllers, no Swagger yet), `src/Ewan.Gateway` (web), `tests/Ewan.UnitTests`, `tests/Ewan.IntegrationTests`, `tests/Ewan.ContractTests` (xUnit v3); remove template sample files (FR-001)
- [x] T007 Wire project references exactly: Application→Domain; Infrastructure→Application; API→Application+Infrastructure; Gateway none; each test project→the production projects it tests (FR-002)
- [x] T008 Add `PackageReference`s (no versions): Domain → Microsoft.Extensions.DependencyInjection.Abstractions; Application → Mediator.Abstractions, Mediator.SourceGenerator (PrivateAssets all), FluentValidation.DependencyInjectionExtensions; Infrastructure → Microsoft.EntityFrameworkCore.Relational, Microsoft.Extensions.Configuration.Abstractions, the chosen provider (T036); Gateway → Yarp.ReverseProxy; test projects → xunit.v3, AwesomeAssertions, Moq, Microsoft.Testing.Extensions.CodeCoverage (MTP runner; replaces xunit.runner.visualstudio / Microsoft.NET.Test.Sdk / coverlet.collector — research.md "Deviation"); IntegrationTests additionally → Testcontainers.MySql, Microsoft.AspNetCore.Mvc.Testing and, during the spike only, both provider candidates
- [x] T009 Run `dotnet build Ewan.sln --no-incremental`; record baseline (0 warnings, 0 errors) in `specs/001-solution-scaffold/verification-record.md` §Baseline

**Checkpoint**: solution builds empty.

---

## Phase 2: Foundational (blocking)

- [x] T010 [P] Create `tests/Ewan.IntegrationTests/Infrastructure/DockerRequirement.cs`: static `EnsureAvailable()` that runs a Docker probe (Testcontainers `DockerCli`/client ping) and throws `InvalidOperationException("Docker is required for integration tests (design D17). Start Docker Desktop.")` when unreachable; never skips (FR-019)
- [x] T011 [P] Create `tests/Ewan.IntegrationTests/Infrastructure/MySqlContainerFixture.cs`: `IAsyncLifetime` fixture starting `mysql:8.0` with command `--default-authentication-plugin=mysql_native_password`, calls `DockerRequirement.EnsureAvailable()` first; exposes `ConnectionString`
- [x] T012 [P] Create `tests/Ewan.UnitTests/Infrastructure/RepoPaths.cs`: locate repository root by walking up to `Ewan.sln`; helpers for `src/`, `tests/`, `Directory.Packages.props`

---

## Phase 3: User Story 1 — Build and test a correctly layered solution (P1) 🎯 MVP

**Goal**: layered solution with fences. **Independent test**: build + test green; RD-1…RD-5 red.

### Tests (write first)

- [x] T013 [P] [US1] `tests/Ewan.UnitTests/Architecture/ArchitectureFenceTests.cs`: (a) parse every `src/*/*.csproj` `ProjectReference` and compare with the FR-002 allow-list; (b) load each built `Ewan.*` assembly and assert `GetReferencedAssemblies()` contains no forbidden `Ewan.*`; (c) fail on any `src/*/` folder containing a `.csproj` not in {Domain, Application, Infrastructure, API, Gateway} (FR-003)
- [x] T014 [P] [US1] `tests/Ewan.UnitTests/Architecture/PackageFenceTests.cs`: parse `Directory.Packages.props`; assert no `MediatR*`, no `AutoMapper*`, no `FluentAssertions` with major ≥ 8; assert every `src`/`tests` `.csproj` `PackageReference` has no `Version`/`VersionOverride` attribute (FR-006, FR-007)
- [x] T015 [P] [US1] `tests/Ewan.UnitTests/Architecture/NoMigrationsFenceTests.cs`: assert no `Migrations` folder under `src/` and no type deriving from `Microsoft.EntityFrameworkCore.Migrations.Migration` in production assemblies (constitution III)
- [x] T016 [P] [US1] `tests/Ewan.UnitTests/DependencyInjection/LayerRegistrationTests.cs`: `AddDomain`, `AddApplication`, `AddInfrastructure`, `AddApi` each return the same `IServiceCollection` and are idempotent when called twice; `AddApplication` registers `IMediator` (FR-004)

### Implementation

- [x] T017 [P] [US1] `src/Ewan.Domain/DependencyInjection.cs`: `public static IServiceCollection AddDomain(this IServiceCollection services)` (returns services)
- [x] T018 [P] [US1] `src/Ewan.Application/DependencyInjection.cs`: `AddApplication` → `services.AddMediator(o => o.ServiceLifetime = ServiceLifetime.Scoped)` (source-gen) + `AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true)`; idempotent guard
- [x] T019 [P] [US1] `src/Ewan.Infrastructure/DependencyInjection.cs`: `AddInfrastructure(this IServiceCollection, IConfiguration)` registering `LaravelSessionInterceptor` as singleton (implemented in T035; until then T019 registers nothing and T035 adds the registration)
- [x] T020 [US1] `src/Ewan.API/DependencyInjection.cs`: `AddApi`; `src/Ewan.API/Compat/CompatNamespace.cs` empty `internal static class` marker (no executable lines; keeps the gated namespace stable for the coverage gate)
- [x] T021 [US1] Run the US1 tests; capture RD-1, RD-2, RD-3, RD-4, RD-5 per quickstart §3 into `specs/001-solution-scaffold/evidence/red/`

**Checkpoint**: US1 independently green.

---

## Phase 4: User Story 2 — Service starts and reports healthy (P1)

**Goal**: `/health` parity + containers + no secrets. **Independent test**: HealthEndpointTests, compose up, RD-6, RD-9.

### Tests (write first)

- [x] T022 [P] [US2] `tests/Ewan.IntegrationTests/Api/HealthEndpointTests.cs` (WebApplicationFactory<Program>): `GET /health` → 200, `Content-Type` media type exactly `text/plain` with **no charset parameter**, body bytes exactly `ok`; `GET /anything-else` → 404 (contracts/health.md)
- [x] T023 [P] [US2] `tests/Ewan.IntegrationTests/Gateway/GatewayStartupTests.cs` (WebApplicationFactory for Ewan.Gateway): host starts; YARP `IProxyStateLookup` reports 0 routes and 0 clusters (FR-009)
- [x] T024 [P] [US2] `tests/Ewan.UnitTests/Security/SecretScanTests.cs`: scan tracked `*.json`, `*.yml`, `*.yaml`, `*.props`, `.env.example` (via `git ls-files`) for `password=`/`pwd=`/`"Password":` with non-placeholder values, `-----BEGIN`, `AKIA[0-9A-Z]{16}`, `sk_live_`, three-segment base64url JWT shapes; placeholders are `<...>` tokens or empty (FR-010)

### Implementation

- [x] T025 [US2] `src/Ewan.API/Program.cs`: `WebApplication.CreateBuilder` → `AddDomain/AddApplication/AddInfrastructure(config)/AddApi` → `app.MapHealth()`; `public partial class Program;` for tests; no other endpoint, no HTTPS redirection, no developer exception page in non-Development
- [x] T026 [US2] `src/Ewan.API/Endpoints/HealthEndpoint.cs`: `MapHealth` writing status 200, `Content-Type: text/plain` (set explicitly so no charset is appended, research R6) and body `ok`
- [x] T027 [P] [US2] `src/Ewan.Gateway/Program.cs` + `appsettings.json` with `"ReverseProxy": { "Routes": {}, "Clusters": {} }`; `builder.Services.AddReverseProxy().LoadFromConfig(...)`; `app.MapReverseProxy()`; `public partial class Program;`
- [x] T028 [P] [US2] `src/Ewan.API/appsettings.json` / `appsettings.Development.json` with no credentials (connection strings come from env `ConnectionStrings__Ewan`, user-secrets in dev)
- [x] T029 [P] [US2] `Dockerfile` (multi-stage sdk:10.0 → aspnet:10.0, `USER app`, `ENV ASPNETCORE_HTTP_PORTS=8080`, shell entrypoint exporting `ASPNETCORE_HTTP_PORTS=${PORT:-8080}`), `.dockerignore`, `docker-compose.yml` (api, `mysql:8.0` with `mysql_native_password`, `redis:7-alpine`, values from `.env`), `.env.example` with `<placeholder>` values (FR-011, FR-012; research R7)
- [x] T030 [US2] Verify: run API locally and `curl -i /health` ×3 cold starts; `docker compose up -d --build` then `/health`; check container user is non-root (`docker compose exec api id -u` ≠ 0); record in verification-record.md; capture RD-6 and RD-9

**Checkpoint**: US2 independently green.

---

## Phase 5: User Story 3 — Provider choice decided by evidence (P1)

**Goal**: D28 session component + spike for both candidates. **Independent test**: `ProviderSpike` tests; RD-7.

### Tests (write first)

- [x] T031 [P] [US3] `tests/Ewan.UnitTests/Persistence/LaravelSessionContractTests.cs`: the contract exposes exactly the two statements from data-model.md, in order (FR-014)
- [x] T032 [P] [US3] `tests/Ewan.IntegrationTests/Spike/MicrotingProviderSpikeTests.cs` (uses `MySqlContainerFixture`): C1 EF 10 compat, C2 session on open, C3 pooled reuse (`MaxPoolSize=1`, mutate session, close, reopen, assert restored), C4 zero date read — per research R8
- [x] T033 [P] [US3] `tests/Ewan.IntegrationTests/Spike/OracleProviderSpikeTests.cs`: same C1–C4 for `MySql.EntityFrameworkCore`

### Implementation

- [x] T034 [P] [US3] `src/Ewan.Infrastructure/Persistence/Session/LaravelSessionContract.cs`: `public static IReadOnlyList<string> Statements` = `SET NAMES utf8 COLLATE utf8_unicode_ci`, `SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION'` with XML doc citing Laravel sources
- [x] T035 [US3] `src/Ewan.Infrastructure/Persistence/Session/LaravelSessionInterceptor.cs`: `DbConnectionInterceptor` overriding `ConnectionOpened` / `ConnectionOpenedAsync`, executing each statement with a `DbCommand` on the opened connection
- [x] T036 [US3] Add the Infrastructure package reference for the provider chosen by the spike (Candidate A preferred per research R8 decision rule); keep both candidates referenced only from `Ewan.IntegrationTests` until the decision
- [x] T037 [US3] Run spike tests; fill research.md "Spike results" (8 results with evidence, versions, zero-date option used, choice, rejected candidate reason); if both fail a criterion STOP and escalate (FR-015)
- [x] T038 [US3] After the decision: delete the rejected candidate's spike test class and remove its `PackageVersion`/`PackageReference` (FR-016); keep the chosen candidate's spike class as a permanent regression test of D28; capture RD-7

**Checkpoint**: US3 green; provider decided.

---

## Phase 6: User Story 4 — Every change is gated (P2)

**Goal**: CI with all gates. **Independent test**: RD-8, RD-10, RD-11; green CI run on the PR.

### Tests / gate tooling (write first)

- [x] T039 [US4] `tools/coverage-gate.ps1`: params `-ResultsDirectory`; run `dotnet tool run reportgenerator -reports:**/coverage.cobertura.xml -targetdir:coverage -reporttypes:Cobertura`; parse merged XML; scope = packages `Ewan.Domain`, `Ewan.Application`, classes named `Ewan.API.Compat*`; fail (exit 1, list classes) when any `line-rate` or `branch-rate` < 1; zero classes → pass with notice (FR-018, research R4)
- [x] T040 [US4] Capture RD-8 (temporary uncovered public method in `Ewan.Application` → gate fails naming it) and RD-10 (Docker stopped → explicit failure)

### Implementation

- [x] T041 [US4] `.github/workflows/ci.yml`: on push to main + pull_request, `permissions: contents: read`; `ubuntu-latest`; `actions/setup-dotnet` from `global.json`; `dotnet tool restore`; `dotnet restore`; `dotnet build Ewan.sln --no-incremental --no-restore`; `dotnet test Ewan.sln --no-build --collect:"XPlat Code Coverage" --results-directory TestResults`; `pwsh tools/coverage-gate.ps1 -ResultsDirectory TestResults`; `dotnet format Ewan.sln --verify-no-changes`; each a named step (FR-017)
- [x] T042 [US4] Capture RD-11 (formatting violation → format step fails); run `dotnet format Ewan.sln` to clean

**Checkpoint**: all four stories green locally.

---

## Phase 7: Polish & cross-cutting

- [x] T043 Run full gate sequence from quickstart §1 twice from a clean `git clean -xdf` state (except `.env`); record results in verification-record.md
- [x] T044 [P] Update `README.md` (Build/Test/Run section mirroring quickstart §1) and `CLAUDE.md` Commands if anything changed
- [x] T045 Record in verification-record.md the untested edge case "pinned SDK missing" as verified manually (rename global.json version to 10.0.999 → `dotnet build` fails with SDK-resolution error), then restore
- [x] T046 Write `specs/001-solution-scaffold/verification-record.md`: baseline, every gate with command + result, red demos RD-1…RD-11 with file names, SC-001…SC-006 coverage map, deviations

---

## Dependencies & order

- Phase 1 → Phase 2 → US1 → (US2, US3 in parallel) → US4 → Polish.
- US3's T036 adds the provider to Infrastructure; US4's coverage gate depends on the final project set.
- Within each story: tests first (must fail), then implementation, then red demos.

## Parallel examples

- US1: T013, T014, T015, T016 together; then T017, T018, T019 together.
- US2: T022, T023, T024 together; T027, T028, T029 together.
- US3: T031, T032, T033 together.

## Implementation strategy

MVP = Phase 1–3 (US1). Then US2 + US3 (both P1), then US4. Commit per phase on `001-solution-scaffold`; ship via speckit-fix after deep-review.

## Summary

| | Count |
|---|---|
| Total tasks | 46 |
| Setup / Foundational | 9 / 3 |
| US1 / US2 / US3 / US4 | 9 / 9 / 8 / 4 |
| Polish | 4 |
