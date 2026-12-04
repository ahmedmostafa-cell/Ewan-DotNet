# Research: Solution Scaffold (S-001)

## R1 — Package versions (verified on nuget.org, 2026-12-04, `dotnet package search --exact-match`)

| Package | Version | Note |
|---|---|---|
| Microsoft.EntityFrameworkCore / .Relational | 10.0.15 | Latest 10.x. EF Core 11.0.0 exists but targets .NET 11 — rejected by D5 (.NET 10 LTS). |
| Microting.EntityFrameworkCore.MySql | 10.0.14 | Candidate A (Pomelo continuation for EF Core 10+). 11.0.0 exists for EF 11 — not used. |
| MySql.EntityFrameworkCore (Oracle) | 10.0.12 | Candidate B. |
| Mediator.SourceGenerator / Mediator.Abstractions | 3.0.2 | D22. |
| FluentValidation / .DependencyInjectionExtensions | 12.2.0 | |
| Dapper | 2.1.100 | D24 (used from S-002 onward). |
| Yarp.ReverseProxy | 2.3.0 | D1 gateway. |
| StackExchange.Redis | 3.5.0 | D11/D26 (used from S-009). |
| xunit.v3 / xunit.runner.visualstudio | 4.0.3 / 4.0.1 | Clarification Q2. |
| Microsoft.NET.Test.Sdk | 18.12.0 | |
| AwesomeAssertions | 9.6.0 | Clarification Q1. |
| Moq | 4.21.0 | |
| Testcontainers.MySql / Testcontainers.Redis | 4.17.0 | D17. |
| Respawn | 7.0.0 | D17 (used from S-002/S-003). |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.15 | |
| coverlet.collector | 10.1.1 | Cobertura output per test project. |
| dotnet-reportgenerator-globaltool | latest 5.x at implementation time, pinned in `.config/dotnet-tools.json` | Merge for the gate. |

**Decision**: pin the above centrally. **Rationale**: latest stable within the .NET 10 line. **Alternatives**: EF Core 11 / .NET 11 (rejected, D5).

## R2 — How to apply the D28 session contract on every connection

- **Decision**: EF Core `DbConnectionInterceptor` overriding `ConnectionOpened` and `ConnectionOpenedAsync`, executing the statements declared once in `LaravelSessionContract`:
  `SET NAMES utf8 COLLATE utf8_unicode_ci; SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION';` (Laravel `MySqlConnector::configureEncoding` / `setModes` with `strict=false`; `config/database.php` charset `utf8`, collation `utf8_unicode_ci`).
- **Rationale**: runs on every physical open *and* every pooled checkout (EF opens the `DbConnection` each time; the driver's connection reset clears session state on checkout, so re-applying is required, not optional). Dapper in later stories obtains connections from the same factory and therefore the same open path (S-002).
- **Alternatives**: connection-string `Character Set`/`SslMode` options only (rejected — MySqlConnector ignores `CharacterSet` in favour of utf8mb4, Codex R1-10; no SQL-mode option); server-side `init_connect` (rejected — server config is production's and D3 forbids touching it).
- **To verify in the spike**: after reuse, `SELECT @@session.sql_mode, @@character_set_connection, @@collation_connection` returns `NO_ENGINE_SUBSTITUTION`, `utf8mb3`, `utf8mb3_unicode_ci` (MySQL 8 reports utf8 as utf8mb3).

## R3 — Zero dates

- **Decision**: provider-specific connection options — MySqlConnector-based (candidate A): `Allow Zero Datetime=true` (returns `MySqlDateTime`) or `Convert Zero Datetime=true` (returns `DateTime.MinValue`); Oracle (candidate B): its equivalent options. The spike records which option each candidate supports and how EF materialises it.
- **Rationale**: production data written under `strict=false` contains zero dates (05 §6); reads must not throw.
- **Target behaviour for later stories**: a zero date maps to "no value" in the domain; the exact JSON output is decided per resource from Laravel goldens (S-003+), not here.

## R4 — Coverage gate with an empty scope

- **Decision**: `coverlet.collector` (cobertura per test project) → ReportGenerator merge → `tools/coverage-gate.ps1` iterates `<class>` elements whose package is `Ewan.Domain` or `Ewan.Application`, or whose name starts with `Ewan.API.Compat`; fails if any has `line-rate < 1` or `branch-rate < 1` (classes without branches report `branch-rate=1`); prints the count; zero classes → pass with notice.
- **Rationale**: coverlet's own `Threshold` fails or misreports on empty/absent modules and cannot scope to a namespace inside one assembly.
- **Alternatives**: coverlet.msbuild thresholds per project (rejected: no namespace scoping, no cross-project merge).
- **Note**: `AddDomain`/`AddApplication` extension methods are executable code in scope → covered by unit tests from day one.

## R5 — Architecture fence

- **Decision**: home-grown (Clarification Q3): parse each `src/**/*.csproj` `ProjectReference` set and compare with the allow-list; additionally load each built assembly and check `GetReferencedAssemblies()` for forbidden `Ewan.*` names; fail on any `src/*/` project not in the known list.
- **Rationale**: catches declared and transitive-by-code references with no dependency.

## R6 — Health endpoint parity

- **Decision**: `app.MapGet("/health", () => Results.Text("ok", "text/plain"))`.
- **Evidence**: `Ewan-Laravel origin/release:docker/nginx.conf.template` — `location = /health { access_log off; return 200 "ok"; add_header Content-Type text/plain; }`.
- **Note**: nginx sends `Content-Type: text/plain` (no charset). ASP.NET `Results.Text` with an explicit content type `text/plain` and no encoding writes `text/plain`; the integration test asserts the exact media type and that no charset parameter is added — if the framework appends `; charset=utf-8`, the endpoint writes the header explicitly. (Railway's checker ignores the type; parity is kept anyway.)

## R7 — Container

- **Decision**: `mcr.microsoft.com/dotnet/sdk:10.0` build stage → `mcr.microsoft.com/dotnet/aspnet:10.0` runtime; `USER app` (built-in non-root user in .NET 8+ images); `ENV ASPNETCORE_HTTP_PORTS=8080`, entrypoint maps `PORT` → `ASPNETCORE_HTTP_PORTS` when set (Railway). The combined Laravel+.NET image is S-013's scope.
- **Compose**: `mysql:8.0 --default-authentication-plugin=mysql_native_password`, `redis:7-alpine`, values from `.env` (git-ignored), `.env.example` committed with `<placeholder>` values.

## R8 — Provider spike protocol (executed during implementation; results appended below)

For each candidate, in its own test class against a fresh `mysql:8.0` Testcontainers instance (same image/flags as compose):
1. **C1 EF 10 compat**: build a `DbContext` with the candidate's `UseMySql…` and the pinned EF 10.0.15; create table `spike_probe(id int pk auto_increment, name varchar(50), created_at datetime null)` via raw SQL (never via migrations); insert + query an entity.
2. **C2 session on open**: open via the context with the interceptor; assert the three session variables.
3. **C3 pooled reuse**: with pooling on and `MaxPoolSize=1`, open, run `SET SESSION sql_mode='STRICT_ALL_TABLES'`, close, reopen, assert `NO_ENGINE_SUBSTITUTION` again.
4. **C4 zero date**: under the contract mode, `INSERT … created_at='0000-00-00 00:00:00'`; read it through EF; assert no exception and the recorded mapped value.

Decision rule: a candidate failing any criterion is rejected (FR-015). If both pass, prefer **Candidate A (Microting)**: it continues Pomelo's widely used provider on MySqlConnector (async-native, the driver most .NET MySQL code targets) and keeps the option of the Pomelo-style APIs used in community examples; Candidate B is chosen only if A fails a criterion. If both fail one criterion → stop and escalate (D7).

### Spike results

Run 2026-12-04, `mysql:8.0` via Testcontainers 4.17.0 (`--default-authentication-plugin=mysql_native_password`), Docker 28.3.0 / WSL2, EF Core 10.0.15. Connection strings: pooled `Pooling=true;Maximum Pool Size=1;Convert Zero Datetime=true`; control unpooled `Pooling=false`.

| Criterion | A — Microting.EntityFrameworkCore.MySql 10.0.14 | B — MySql.EntityFrameworkCore 10.0.12 |
|---|---|---|
| C1 EF Core 10 maps + queries an entity | PASS | PASS |
| C2 session contract on open (`NO_ENGINE_SUBSTITUTION`, utf8mb3, utf8mb3_unicode_ci) | PASS | PASS |
| C3 contract re-applied on pooled reuse after a session mutation | PASS | PASS |
| C4 zero date read with `Convert Zero Datetime=true` → `DateTime.MinValue`, no throw | PASS | PASS |
| Control: without the interceptor a fresh session shows the server default (proves C2/C3 are the interceptor's doing) | PASS | PASS (unpooled; see finding) |

**Finding (measured)**: with B, the first control run used a pooled connection and read `NO_ENGINE_SUBSTITUTION` *without* the interceptor — the session state applied by an earlier test survived on the pooled connection. MySql.Data does **not reset session state on pooled reuse** by default, whereas MySqlConnector (A) resets it on checkout. Under B, any session change made by one request would leak into the next request on that pooled connection. The control was corrected to use an unpooled session for both candidates.

**Decision**: **A — Microting.EntityFrameworkCore.MySql 10.0.14** (now referenced by `Ewan.Infrastructure`).
**Rationale**: both candidates pass C1–C4, so research R8's decision rule applies (prefer A); the pooled-session-leak finding is an independent reason against B (D28 depends on every connection starting from a known session).
**Rejected**: B — `MySql.EntityFrameworkCore`; its spike class and package entries were removed (FR-016); results kept here. `MicrotingProviderSpikeTests` stays as the permanent D28 regression test.

## Deviation recorded during implementation

- **Test runner / coverage** (plan said `coverlet.collector`): xUnit v3 4.x runs on Microsoft.Testing.Platform, and the .NET 10 SDK no longer runs MTP projects through the VSTest target (`dotnet test` error, aka.ms/dotnet-test-mtp-error). `global.json` opts into the MTP runner (`"test": {"runner": "Microsoft.Testing.Platform"}`); `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` and `coverlet.collector` (a VSTest data collector) were removed and coverage uses **Microsoft.Testing.Extensions.CodeCoverage 18.12.0** with Cobertura output. The coverage gate design (R4) is unchanged — it consumes Cobertura. Commands: `dotnet test --solution Ewan.sln --filter-trait "Category=S001" --coverage --coverage-output-format cobertura`.
- **Test hosting**: .NET 10 generates a public `Program` for each web project, so the API and Gateway collide when tests name `Program`; tests host them through `Ewan.API.ApiAssemblyMarker` and `Ewan.Gateway.GatewayAssemblyMarker`.
- **Coverage scope**: the first gate run failed on `Mediator.AssemblyReference` and `Mediator.MediatorOptionsAttribute` - types the Mediator source generator emits into `Ewan.Application`. The gate now scopes to classes named `Ewan.*` inside the gated assemblies; generated library code is not our logic.
- **NuGet**: the machine has DevExpress `fallbackPackageFolders` pointing to missing folders; a repo `NuGet.config` clears sources **and** fallback folders and uses nuget.org only.
