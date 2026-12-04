# Quickstart: Solution Scaffold (S-001)

## 1. Commands and test filter

Prerequisites: .NET SDK 10.0.4xx, Docker Desktop running.

```bash
dotnet tool restore
dotnet build Ewan.sln --no-incremental          # expect: 0 Warning(s), 0 Error(s)
dotnet test --solution Ewan.sln --no-build --coverage --coverage-output-format cobertura --results-directory "$PWD/TestResults"
pwsh tools/coverage-gate.ps1 -ResultsDirectory TestResults        # Windows PowerShell 5.1: powershell -File tools/coverage-gate.ps1 ...
dotnet format Ewan.sln --verify-no-changes
```

**Story filter** (all S-001 tests): `dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S001"` (Microsoft.Testing.Platform runner, `global.json`). A filtered solution run fails every test project that matches **zero** tests (MTP exit code 8); add `--ignore-exit-code 8` to scoped runs, or target one project with `--project` (verified 2026-12-04: class filter + `--ignore-exit-code 8` → exit 0).

Smoke:
```bash
dotnet run --project src/Ewan.API/Ewan.API.csproj --no-launch-profile
curl -i http://localhost:8080/health             # 200, Content-Type: text/plain, body ok
```
Container:
```bash
cp .env.example .env    # fill local values
docker compose up -d --build && curl -i http://localhost:8080/health
```

## 2. Expected results

| Gate | Expected |
|---|---|
| Build | 0 warnings, 0 errors |
| Tests (`Category=S001`) | all green; spike tests green for the chosen provider |
| Coverage gate | PASS (prints number of classes in scope) |
| Format | no changes |

## 3. Red-first demonstrations

Each: mutate → build `--no-incremental` → run filter → save output to `evidence/red/<id>.txt` → restore → touch restored file → rebuild → confirm green.

| ID | Mutation | Expected red |
|---|---|---|
| RD-1a | Add `<ProjectReference>` Ewan.Domain → Ewan.Infrastructure | Build fails: project cycle (compiler-enforced) |
| RD-1b | Add `<ProjectReference>` Ewan.Domain → Ewan.Gateway (no cycle) | ArchitectureFence fails |
| RD-2 | Add `<ProjectReference>` from Ewan.Gateway to Ewan.Application | ArchitectureFence fails (Gateway must be standalone) |
| RD-3 | Create `src/Ewan.Rogue/Ewan.Rogue.csproj` | ArchitectureFence fails: unclassified project |
| RD-4 | Add `<PackageVersion Include="MediatR" …>` (and AutoMapper, FluentAssertions 8) to central list | PackageFence fails |
| RD-5 | Add `Version="1.0.0"` on a `PackageReference` in a project | Build fails (NU1008) |
| RD-6 | Change health body to `OK` / content type to `application/json` | HealthEndpointTests fail |
| RD-7 | Remove the interceptor registration in the spike | Session-contract tests fail (C2/C3) |
| RD-8 | Add an uncovered public method in `Ewan.Application` | coverage-gate fails naming the class |
| RD-9 | Plant `"Password=hunter2realvalue"` in `src/Ewan.API/appsettings.json` | SecretScan fails |
| RD-10 | Make `DockerRequirement` swallow the Docker-unavailable error | DockerRequirementTests fail (a missing Docker would otherwise pass silently) |
| RD-11 | Introduce a formatting violation | `dotnet format --verify-no-changes` fails |
