# Ewan — .NET Backend

.NET 10 rewrite of the Ewan marketplace backend (currently Laravel 8), delivered as a gradual, route-group-by-route-group switch-over behind a gateway, with **zero change** to the existing consumers (Flutter client app, Vue Admin, Vue Provider).

## Status

Design approved 2026-12-04. Implementation starts with story **S-001** (scaffold).

## Source of truth

The approved master design and the full system analysis live in the Laravel repository (`AppGenesis-EG/Ewan-Laravel`, branch `chore/speckit-init`) and are copied here by S-001:

- `docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md` — master design (decisions D1–D28, backlog S-001…S-056, switch units)
- `docs/dotnet-migration/00-system-and-business-analysis.md` — system & business analysis
- `docs/dotnet-migration/analysis/01..11` — contracts, data model, consumer contracts, reconciliation, coverage audit
- `docs/dotnet-migration/route-story-manifest.md` — every Laravel route → owning story

## Ground rules

- Backend only; consumers are never modified. Any unavoidable consumer change goes through a `frontend-handoff/FE-<n>-<slug>.md` document.
- No change to the existing MySQL schema during the port.
- No secrets in committed files.
