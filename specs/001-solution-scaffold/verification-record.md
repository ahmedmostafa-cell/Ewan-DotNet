# Verification Record — S-001 Solution Scaffold

Machine: Windows 10, .NET SDK 10.0.401, Docker 28.3.0 (WSL2). Date: 2026-12-04. Branch `001-solution-scaffold`.

## Baseline

Greenfield: before S-001 the repository held no project (`git log`: fff181c, f588a68, a8d2ddd, 36899e5, 2146e97). First build of the scaffold: `dotnet build Ewan.sln --no-incremental` → 0 warnings, 0 errors.

## Gates (final state, run twice from `git clean -xdf`)

| Gate | Command | Run 1 | Run 2 |
|---|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings / 0 errors | 0 / 0 |
| Tests (all) | `dotnet test --solution Ewan.sln --no-build --coverage --coverage-output-format cobertura --results-directory "$PWD/TestResults"` | 52 total, 52 passed, 0 skipped | 52 / 52 / 0 |
| Coverage | `powershell -File tools/coverage-gate.ps1 -ResultsDirectory TestResults` | PASS — 2 classes in scope at 100% line+branch | PASS |
| Format | `dotnet format Ewan.sln --verify-no-changes` | exit 0 | exit 0 |

Test breakdown: UnitTests 37 · IntegrationTests 14 (health 4, gateway 1, Docker requirement 4, provider spike 5) · ContractTests 1. Story filter `--filter-trait "Category=S001"` selects all of them.

## Runtime checks

| Check | Result |
|---|---|
| SC-003 process cold starts ×3 (`Ewan.API.exe`, port 8097) | `ok 200 text/plain` ×3 |
| Container (`docker build`, `docker run -e PORT=8099`) | `/health` → `HTTP/1.1 200 OK`, `Content-Type: text/plain`, body `ok`; `id -u` = **1654** (non-root) |
| Compose (`docker compose up -d --build`, API on 8098, throw-away `.env`) | api running, mysql running **healthy**, redis running; `/health` 200 `ok`; `docker compose down -v` |
| Pinned SDK missing (global.json → 10.0.999, rollForward disable) | `A compatible .NET SDK was not found. Requested SDK version: 10.0.999` (restored) |

## Red-first demonstrations (`evidence/red/`)

Each: mutate → run → save → `git checkout` restore → touch → green confirmed by the two clean runs above.

| ID | Mutation | Result |
|---|---|---|
| RD-1a | Domain → Infrastructure reference | RED — build fails (project cycle; compiler-enforced) |
| RD-1b | Domain → Gateway reference (no cycle) | RED — ArchitectureFenceTests |
| RD-2 | Gateway → Application reference | RED — ArchitectureFenceTests |
| RD-3 | Unclassified `src/Ewan.Rogue` project | RED — ArchitectureFenceTests |
| RD-4 | MediatR, AutoMapper, FluentAssertions 8 in central list | RED — PackageFenceTests |
| RD-5 | `Version=` on a project PackageReference | RED — build (NU1008) |
| RD-6 | Health body `OK`, content type `application/json` | RED — HealthEndpointTests |
| RD-7 | Spike without the session interceptor | RED — C2/C3 |
| RD-8 | Uncovered public method in Ewan.Application | RED — coverage gate: `Ewan.Application.Uncovered line=0%` (all 52 tests green first) |
| RD-9 | Planted `Password=hunter2realvalue` in appsettings.json | RED — SecretScanTests |
| RD-10 | `DockerRequirement` swallows the Docker-unavailable error | RED — DockerRequirementTests |
| RD-11 | Formatting violation | RED — `dotnet format --verify-no-changes` |

## Deviations and measured corrections

1. **RD-1 split** — any inner→outer reference forms a project cycle, which the compiler rejects before tests run; the fence is demonstrated with a non-cyclic violation (Domain→Gateway).
2. **RD-10 redesigned** — first attempt pointed `DOCKER_HOST` at a dead endpoint: **not red** (Testcontainers falls back to the Docker Desktop endpoint by design; 5/5 spike tests passed). Replaced with deterministic tests of the `DockerRequirement` wrapper (4 tests) and a mutation of the wrapper.
3. **Real defect found by RD-8's first run** — after `docker-compose.yml` was committed, the secret scan flagged `Password=${MYSQL_PASSWORD}` (an env reference): the committed tree failed its own suite. Fixed (commit 807daf3): `${VAR}` references are placeholders; two pattern tests added. RD-8 re-run then failed at the coverage gate as intended.
4. **Test runner** — .NET 10 SDK rejects xUnit v3/MTP projects through the VSTest target; switched to the MTP runner (`global.json`) and Microsoft.Testing.Extensions.CodeCoverage (research.md "Deviation").
5. **Coverage scope** — Mediator's source generator emits `Mediator.*` types into Ewan.Application; the gate now scopes to `Ewan.*` classes (research.md).
6. **Oracle provider finding** — MySql.Data keeps session state across pooled connections (measured in the spike control); one more reason the Microting provider was chosen (research.md).
7. **Gateway `Program`** — .NET 10 generates a public `Program` per web project; tests use assembly marker types.
8. **NuGet** — repo `NuGet.config` clears machine-level DevExpress sources and fallback folders.

## Success-criteria coverage

| SC | Evidence |
|---|---|
| SC-001 fresh clone builds clean, tests pass | Gates table (two clean runs) |
| SC-002 forbidden dependencies detected | RD-1a, RD-1b, RD-2, RD-3 |
| SC-003 health in 3 cold starts | Runtime checks (process ×3 + container + compose) |
| SC-004 provider decision 4×2 results | research.md "Spike results" (plus control) |
| SC-005 each gate shown failing | build RD-5/RD-1a · test RD-1b…RD-10 · coverage RD-8 · format RD-11; CI run on the PR |
| SC-006 zero committed credentials | SecretScanTests green; RD-9 red |
