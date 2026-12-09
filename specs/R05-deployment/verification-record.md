# Verification Record: R-05 — deployment

**Date:** 2026-12-09 · **Branch:** `p41-deployment` · **Verifier:** Claude (decisions taken on the owner's behalf, loop policy)

## Evidence
| Gate | Result |
|---|---|
| `HostCommandsTests` (unit, Trait R05) | 9/9 |
| `DeploymentCommandTests` (Testcontainers MySQL + Redis, Trait R05) | 3/3 (migrate on an empty DB, idempotent, never seeds; ready; refusals; unreachable Redis; static files) |
| Unit suite (fences, secret scan, architecture) | 1170/1170 |
| Route-table gate (S005) | 16/16 (no new route) |
| Red demos R1–R3 (`evidence/red/`) | each fails its target; sources restored and rebuilt |
| Build `--no-incremental` / format | 0 warnings / clean |
| Image + compose evidence run (`evidence/01–04`) | image built; api healthy after migrating 17 migrations; the seeder refuses under Production and seeds under Staging; second `migrate` "Schema up to date."; `ready` "Ready."; `/health` 200; admin and client logins 200; avatar upload → `APP_URL/storage/...` → 200 `image/png` (PNG signature intact); unknown storage file → Laravel's 404 JSON; upload still served after `--force-recreate`; `down -v` removed containers, volumes and network |
| Full suite + coverage gate | this PR's CI (new code is in `Ewan.API/Hosting`, outside the 100 % gate set; covered by the R05 tests) |

The throwaway `.env` (random secrets) lived in the session scratchpad and was deleted after the run. The evidence prints no password or token.

## Decisions taken for the owner (please review)
D1–D7 in `spec.md`. Most visible: the dev server runs with `ASPNETCORE_ENVIRONMENT=Staging`, so the seeder may run there.

## Blocked on the owner
Railway access (first deploy), Firebase credentials (push), OurSMS token (SMS), payment-gateway keys (F-06/F-07).
