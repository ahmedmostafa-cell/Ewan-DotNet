# Ewan — .NET Backend

.NET 10 rewrite of the Ewan marketplace backend (currently Laravel 8), delivered as a gradual, route-group-by-route-group switch-over behind a gateway, with **zero change** to the existing consumers (Flutter client app, Vue Admin, Vue Provider).

## Status

Design approved 2026-12-04 (owner + Codex sign-off). Implementation starts with story **S-001** (scaffold).

## Documentation (source of truth — lives in this repo)

- [`docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md`](docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md) — approved master design: decisions D1–D28, backlog S-001…S-056 (port) + S-057…S-066 (client features), switch units, review log
- [`docs/dotnet-migration/00-system-and-business-analysis.md`](docs/dotnet-migration/00-system-and-business-analysis.md) — system & business analysis (start here)
- [`docs/dotnet-migration/analysis/`](docs/dotnet-migration/analysis/) — 01 Senux methodology · 02–04 API contracts (client/provider/dashboard) · 05 data model · 06 cross-cutting & roadmap · 07–09 consumer contracts (Vue Admin, Vue Provider, Flutter) · 10 contract reconciliation (37 compatibility rules) · 11 coverage audit
- [`docs/dotnet-migration/route-story-manifest.md`](docs/dotnet-migration/route-story-manifest.md) — every Laravel route → owning story (generator in `docs/dotnet-migration/tools/`)

Source paths cited in the analysis (`app/...`, `routes/...`, `lib/...`, `src/...`) refer to the Laravel, Flutter and Vue repositories (`AppGenesis-EG/Ewan-Laravel`, `Ewan-Flutter`, `Ewan-Vue-Admin`, `Ewan-Vue-Provider`).

## Ground rules

- Backend only; consumers are never modified. Any unavoidable consumer change goes through a `frontend-handoff/FE-<n>-<slug>.md` document.
- No change to the existing MySQL schema during the port.
- No secrets in committed files.
