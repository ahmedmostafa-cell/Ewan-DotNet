# Ewan .NET Backend — agent guide

.NET 10 rewrite of the Ewan Laravel 8 backend with **zero change** to the Flutter app, Vue Admin and Vue Provider.

- **Design (authority):** `docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md` — decisions D1–D28, backlog S-001…S-056 port + S-057…S-066 client features (§6.1), switch units (§6.2).
- **Constitution:** `.specify/memory/constitution.md`
- **How to run stories:** `docs/STORY-LOOP.md` (the loop's authority). Pipeline config: `.speckit/project.yml`.
- **Analysis / contracts:** `docs/dotnet-migration/` (start at `00-system-and-business-analysis.md`; compat rules in `analysis/10-contract-reconciliation.md` §7; route ownership in `route-story-manifest.md`).
- **Laravel source (the prototype):** `D:\Ewan-Laravel\Ewan-Laravel` (`origin/release`). Consumers: `D:\Ewan-Flutter\Ewan-Flutter`, `D:\Ewan-Vue-Admin\Ewan-Vue-Admin`, `D:\Ewan-Vue-Provider\Ewan-Vue-Provider` — read-only, never modified.

## Commands
- Build: `dotnet build Ewan.sln --no-incremental`
- Test: `dotnet test --solution Ewan.sln --no-build --filter-trait "Category=S0NN" --ignore-exit-code 8` (Microsoft.Testing.Platform runner; exit 8 = zero tests matched in a project; Docker Desktop must be running — Testcontainers)
- Coverage: add `--coverage --coverage-output-format cobertura --results-directory "$PWD/TestResults"`, then `powershell -File tools/coverage-gate.ps1 -ResultsDirectory TestResults`
- Format: `dotnet format Ewan.sln --verify-no-changes`

## Landmines
- Story status: recount from `git log main`; never trust a status line in this file.
- No EF migrations / DDL against the Ewan schema, ever.
- No secrets in committed files.
- Windows: run `specify` with `PYTHONUTF8=1`.
- Codex reviews: the global Codex default model is unavailable on a ChatGPT login — pass `--model gpt-6-astra`.

<!-- SPECKIT START -->
Active feature plan: `specs/001-solution-scaffold/plan.md` (S-001 Solution scaffold)
<!-- SPECKIT END -->
