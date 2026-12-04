# Implementation Plan: Solution Scaffold (S-001)

**Branch**: `001-solution-scaffold` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/001-solution-scaffold/spec.md`

## Summary

Create the empty, layered .NET 10 solution that the remaining 55 stories build into, with every quality gate live from day one: centrally managed packages, compiler-enforced layering plus an architecture fence, a `/health`-only API host, an empty YARP gateway host, container build and local compose, a CI workflow (non-incremental build, tests with Docker, format, 100% coverage gate on the gated scope), a secret-scan fence, and an evidence-based choice of MySQL EF Core provider proven able to apply Laravel's DB session contract (D28) on every pooled connection and read zero dates.

## Technical Context

**Language/Version**: C# (latest for .NET 10), .NET SDK 10.0.401 pinned via `global.json` (`rollForward: latestPatch`)
**Primary Dependencies** (central, `Directory.Packages.props`; versions verified on nuget.org 2026-12-04, see research.md R1): Mediator.SourceGenerator / Mediator.Abstractions 3.0.2 · FluentValidation(.DependencyInjectionExtensions) 12.2.0 · Microsoft.EntityFrameworkCore(.Relational) 10.0.15 · provider candidates Microting.EntityFrameworkCore.MySql 10.0.14 and MySql.EntityFrameworkCore 10.0.12 · Dapper 2.1.100 · Yarp.ReverseProxy 2.3.0 · StackExchange.Redis 3.5.0
**Storage**: MySQL 8.0 (provisional, D4) — only a disposable Testcontainers instance in this story; Redis 7 in compose only
**Testing**: xUnit v3 4.0.3 on the Microsoft.Testing.Platform runner (`global.json` `"test": {"runner": "Microsoft.Testing.Platform"}`) · AwesomeAssertions 9.6.0 · Moq 4.21.0 · Testcontainers.MySql 4.17.0 · Microsoft.AspNetCore.Mvc.Testing 10.0.15 · Microsoft.Testing.Extensions.CodeCoverage 18.12.0 (Cobertura) + ReportGenerator 5.6.2 (`.config/dotnet-tools.json`). *Changed during implementation from xunit.runner.visualstudio / Microsoft.NET.Test.Sdk / coverlet.collector — see research.md "Deviation".* Respawn / Testcontainers.Redis are pinned centrally and referenced from S-002/S-009 onward.
**Target Platform**: Linux containers (Railway), dev on Windows; GitHub Actions `ubuntu-latest` (Docker available)
**Project Type**: web service (API host + gateway host) with class-library layers
**Performance Goals**: N/A for this story (health endpoint only)
**Constraints**: zero warnings (`TreatWarningsAsErrors`); no secrets committed (D19); no DDL against the Ewan DB (D3) — the spike creates its probe table only inside its own disposable container
**Scale/Scope**: 8 projects, ~25 source files, ~12 tests

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-checked after Phase 1 design.*

| Principle | Check | Result |
|---|---|---|
| I. Consumer contract sacred | Only `GET /health` is exposed and it reproduces Laravel's nginx response byte-for-byte (`200`, `text/plain`, `ok`). No other route. | PASS |
| II. Proven against Laravel | No business route in this story; `/health` evidence is `origin/release:docker/nginx.conf.template` (`return 200 "ok"; add_header Content-Type text/plain`). Golden harness is S-003. | PASS (N/A beyond `/health`) |
| III. Schema not ours | Spike DDL runs only inside a throw-away Testcontainers MySQL; a fence asserts no `Migrations` folder / `Migration` type exists. | PASS |
| IV. Clean Architecture, one route ↔ one folder | Layer references exactly per FR-002, architecture fence; Mediator (source-gen); no AutoMapper/MediatR (package fence). | PASS |
| V. Test-first, 100% coverage, real DB | Coverage gate on Domain/Application/API.Compat at 100% line+branch from day one; spike on real MySQL container; red-first demos for every fence. | PASS |
| VI. Bug policy | N/A (no ported behaviour). | N/A |
| VII. Coexistence safety | The D28 session component is introduced here as the single declaration S-002 builds on. | PASS |

No violations → Complexity Tracking empty.

## Project Structure

### Documentation (this feature)

```text
specs/001-solution-scaffold/
├── spec.md
├── plan.md              # this file
├── research.md          # Phase 0 (+ spike results filled during implementation, FR-016)
├── data-model.md        # Phase 1 (spike probe + session contract)
├── quickstart.md        # Phase 1 (filters, commands, red-first demos)
├── contracts/
│   └── health.md        # the only HTTP contract of this story
├── checklists/requirements.md
├── tasks.md             # Phase 2 (/speckit-tasks)
├── verification-record.md  # written during implementation
└── evidence/red/        # red-first demo outputs
```

### Source Code (repository root)

```text
global.json
Directory.Build.props            # Nullable, TreatWarningsAsErrors, AnalysisLevel latest-recommended, ImplicitUsings, LangVersion latest
Directory.Packages.props         # ManagePackageVersionsCentrally=true, CentralPackageTransitivePinningEnabled=true
.config/dotnet-tools.json        # reportgenerator (pinned)
.editorconfig                    # formatting rules used by dotnet format
Ewan.sln
src/
  Ewan.Domain/                   # no references; DependencyInjection.cs (AddDomain)
  Ewan.Application/              # → Domain; AddApplication (Mediator source-gen registration, FluentValidation scan)
  Ewan.Infrastructure/           # → Application; AddInfrastructure;
                                 #   Persistence/Session/LaravelSessionContract.cs   (the D28 statements, one declaration)
                                 #   Persistence/Session/LaravelSessionInterceptor.cs (DbConnectionInterceptor: applies on every ConnectionOpened/Async)
  Ewan.API/                      # → Application + Infrastructure; Program.cs (Minimal API), AddApi;
                                 #   Endpoints/HealthEndpoint.cs  (GET /health → Results.Text("ok","text/plain"))
                                 #   Compat/  (empty namespace marker; gated scope)
  Ewan.Gateway/                  # standalone; Program.cs with YARP, empty routes/clusters from config
tests/
  Ewan.UnitTests/                # ArchitectureFenceTests, PackageFenceTests, SecretScanTests, NoMigrationsFenceTests, DI extension tests
  Ewan.IntegrationTests/         # HealthEndpointTests (WebApplicationFactory), ProviderSpikeTests (Testcontainers MySQL), DockerPrerequisite
  Ewan.ContractTests/            # placeholder project (S-003), one sanity test so the project is exercised
tools/
  coverage-gate.ps1              # merges cobertura via reportgenerator, enforces 100% line+branch on gated scope; empty scope = pass, any uncovered line/branch = fail
Dockerfile                       # multi-stage sdk:10.0 → aspnet:10.0, USER app (non-root), ASPNETCORE_HTTP_PORTS=${PORT:-8080}
docker-compose.yml               # api + mysql:8.0 (mysql_native_password) + redis:7-alpine; credentials from .env
.env.example                     # placeholder values only
.github/workflows/ci.yml         # restore → build --no-incremental → test (coverage collect) → coverage-gate → dotnet format --verify-no-changes
```

**Structure Decision**: design §5.2 layout. The Gateway gets its own project now (empty) so its reference isolation is fenced from day one. `Ewan.API/Compat` exists as an empty namespace so the coverage gate's scope definition is stable before S-006 fills it.

## Key design decisions (details in research.md)

- **Session contract (D28)** is applied by an EF Core `DbConnectionInterceptor` (`ConnectionOpened`/`ConnectionOpenedAsync`) executing the statements from `LaravelSessionContract`. Pooled connections are reset by the driver on reuse, so the interceptor re-applies on every open — the spike proves it (spec US3-2) by altering the session, returning the connection, reopening and re-reading `@@session.sql_mode`, `@@character_set_connection`, `@@collation_connection`.
- **Zero dates**: connection string option `Allow Zero Datetime=True` / `Convert Zero Datetime=True` (MySqlConnector) or the Oracle equivalent; the spike records which works per candidate.
- **Coverage gate**: Microsoft.Testing.Extensions.CodeCoverage writes Cobertura per test project (`--coverage --coverage-output-format cobertura`); `tools/coverage-gate.ps1` merges with ReportGenerator and checks every class in assemblies `Ewan.Domain`, `Ewan.Application` and namespace `Ewan.API.Compat*` for 100% line and branch; no classes in scope → pass with a printed notice.
- **Docker prerequisite**: a shared fixture probes Docker; when absent it throws `InvalidOperationException("Docker is required for integration tests (design D17). Start Docker Desktop.")` (FR-019).
- **Secret scan**: unit test scans tracked config files (`*.json`, `*.yml`, `*.yaml`, `*.props`, `.env*` except `.env.example` values that are `<placeholder>` tokens) for patterns: `password=`/`pwd=` with a non-placeholder value, `-----BEGIN`, `AKIA[0-9A-Z]{16}`, JWT-shaped strings, `sk_live_`.

## Complexity Tracking

None.
