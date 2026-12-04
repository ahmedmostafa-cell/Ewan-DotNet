# Deep Review — S-001 Solution Scaffold

> **SELF-REVIEW.** The owner chose loop approach A (2026-12-04): the same agent specified, implemented and reviews this story. This is not an independent second opinion; findings were verified against the code, the local gate runs and GitHub Actions run 47309124728.

Reviewed: branch `001-solution-scaffold`, commits `2146e97..5f69f63` vs `main`. Config: `.speckit/project.yml` (profile `dotnet-efcore` + `base`). Arch docs: design (D1–D28), `analysis/10`, route manifest, constitution — all present. Knowledge graph: not configured (skipped). Guard passes (clean-code / test / docs) applied inline by the reviewer in review mode; attributed below.

## A. Executive verdict

**PASS WITH RISKS** — all requirements and tasks are implemented and proven (local ×2 and CI green, 12 red demos); 8 MEDIUM/LOW findings remain, none affecting the consumer contract.

## B. Findings

Issue 1: [MEDIUM] `specs/001-solution-scaffold/plan.md` (Technical Context "Testing", Source tree) and `tasks.md` T008 — still name `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `coverlet.collector` and `dotnet test Ewan.sln --collect`, which were replaced during implementation (research.md "Deviation") — Update plan.md Testing line and T008 text to the MTP runner + Microsoft.Testing.Extensions.CodeCoverage, pointing to the deviation note. [via docs-guard, Rule 5 drift]

Issue 2: [MEDIUM] `.github/workflows/ci.yml:16,20` — `actions/checkout@v4` and `actions/setup-dotnet@v4` target Node.js 20, deprecated on GitHub runners (CI annotation on run 47309124728) — Bump to `actions/checkout@v5` and `actions/setup-dotnet@v5`.

Issue 3: [LOW] `.github/workflows/ci.yml:3-5` — no `permissions:` block (token gets default write scopes) — Add top-level `permissions: contents: read`.

Issue 4: [LOW] `.github/workflows/ci.yml:3-5` — `on: push` (all branches) plus `pull_request` runs CI twice for every PR commit — Restrict `push` to `branches: [main]`.

Issue 5: [LOW] `src/Ewan.Infrastructure/Ewan.Infrastructure.csproj` (Dapper), `tests/Ewan.IntegrationTests/Ewan.IntegrationTests.csproj` (Respawn, Testcontainers.Redis) — referenced but unused; FR-007 requires them to be *pinned centrally*, not referenced (YAGNI) — Remove these three `PackageReference`s; keep their `PackageVersion` entries. [via clean-code-guard, dead dependencies]

Issue 6: [LOW] `tests/Ewan.IntegrationTests/Infrastructure/DockerRequirement.cs:20-35` — detection relies only on type-name/message substrings; Testcontainers' own `DockerUnavailableException` is matched by name string — Match the real `DotNet.Testcontainers.Builders.DockerUnavailableException` type first (typed check), keep the socket/pipe message checks as documented fallbacks. [via clean-code-guard, brittle heuristics]

Issue 7: [LOW] `tests/Ewan.UnitTests/DependencyInjection/LayerRegistrationTests.cs` `Registration_entry_points_reject_null` — five unrelated assertions in one test; the first failure hides the rest — Split into one test per entry point. [via test-guard, Rule 3]

Issue 8: [LOW] `specs/001-solution-scaffold/quickstart.md` §1, `docs/STORY-LOOP.md` §4 — a filtered `dotnet test --solution` run fails any test project that matches zero tests (measured: `error: 2` with a class filter), which will confuse every later story's scoped run — Document: run scoped filters per project (`--project`) or add `--minimum-expected-tests 0`, and verify the flag on MTP before documenting it.

## C. Coverage validation

✓ spec.md — FR-001…FR-019 and SC-001…SC-006 covered (verification-record.md coverage map; analysis.md requirement→task map)
✓ tasks.md — T001…T046 implemented (deviations recorded: RD-1 split, RD-10 redesigned)
✓ plan.md — structure and decisions realised; text drift → Issue 1
✓ design D5–D8, D17–D19, D22–D24, D28 — respected (see D)
✓ constitution I–VII — I (only `/health`, nginx byte parity), III (no-migrations fence), IV (fences), V (100% gate, red-first), VII (single D28 declaration)

## D. Architecture drift report

| Intended | Actual | Verdict |
|---|---|---|
| 4 layers + Gateway, references per FR-002 (D6) | Exactly; compiler cycle + ArchitectureFence (declared and compiled) | ✓ |
| Central packages; MediatR/AutoMapper/FA≥8 banned (D22) | Directory.Packages.props + PackageFence; NU1008 on project versions | ✓ |
| `/health` = nginx `200 text/plain ok` (D8) | Explicit content type, no charset; 4 tests; container + 3 cold starts | ✓ |
| D28 session contract, one declaration, every pooled open (D28) | `LaravelSessionContract` + `LaravelSessionInterceptor`; spike C2/C3 + control | ✓ |
| Provider chosen by evidence (D7) | Microting 10.0.14; 8/8 results + control; Oracle removed | ✓ |
| Testcontainers MySQL 8.0, fresh per run (D17) | Fixture per class, `mysql_native_password` | ✓ |
| 100% line+branch gate on Domain/Application/API.Compat (D17) | `tools/coverage-gate.ps1`, own `Ewan.*` code only; CI step | ✓ (scope refinement recorded) |
| xUnit v3 + coverlet (plan) | xUnit v3 on MTP + Microsoft.Testing.Extensions.CodeCoverage | Deviation, justified (SDK 10 rejects VSTest path) → Issue 1 doc drift |
| No secrets committed (D19) | SecretScan + pattern tests; `.env` git-ignored | ✓ |

## E. Missing work

None.

## F. Risk summary

- **Production**: none — the API serves only `/health`; no route is switched.
- **Scalability**: n/a.
- **Security**: CI token scope (Issue 3). The real "Docker absent" path is proven only through the wrapper's deterministic tests, not by an actual absent engine (Testcontainers falls back to Docker Desktop) — accepted, recorded in verification-record deviation 2.
- **Process**: scoped test runs failing on zero-match projects (Issue 8) would slow every later story if undocumented.

## IMPLEMENTATION FIX TASK

```
IMPLEMENTATION FIX TASK

Story: S-001

Fix the following issues (ALL severities — CRITICAL → LOW):

1. [MEDIUM] specs/001-solution-scaffold/plan.md (Technical Context: Testing; Source tree comment) and tasks.md T008 — replace xunit.runner.visualstudio / Microsoft.NET.Test.Sdk / coverlet.collector / `--collect` with the MTP runner (global.json) + Microsoft.Testing.Extensions.CodeCoverage 18.12.0, referencing research.md "Deviation".
2. [MEDIUM] .github/workflows/ci.yml — actions/checkout@v4 → @v5, actions/setup-dotnet@v4 → @v5.
3. [LOW] .github/workflows/ci.yml — add top-level `permissions:\n  contents: read`.
4. [LOW] .github/workflows/ci.yml — restrict `push` to `branches: [main]` (keep `pull_request`).
5. [LOW] Remove unused PackageReferences: Dapper (Ewan.Infrastructure.csproj), Respawn and Testcontainers.Redis (Ewan.IntegrationTests.csproj); keep their PackageVersion entries.
6. [LOW] tests/Ewan.IntegrationTests/Infrastructure/DockerRequirement.cs — add a typed check for DotNet.Testcontainers' DockerUnavailableException before the message fallbacks; comment each fallback.
7. [LOW] tests/Ewan.UnitTests/DependencyInjection/LayerRegistrationTests.cs — split Registration_entry_points_reject_null into one test per entry point.
8. [LOW] quickstart.md §1 and docs/STORY-LOOP.md §4 — document how to run a scoped filter without zero-match projects failing (per-project `--project`, or a verified MTP option).

Rules:
- Follow spec.md exactly
- Do NOT introduce new abstractions
- Modify only the affected files listed above
- Re-run the project's test command after fixes to confirm green
- Preserve architecture boundaries
```
