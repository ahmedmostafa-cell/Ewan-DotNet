# Verification Record: S-046 — dashboard orders (list, show, delete)

**Date:** 2026-12-07 · **Branch:** `p30-dashboard-orders` (merged with main after S-045) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-046/dashboard-orders` (54 steps, recorded from Laravel) | replays 1/1 |
| `DashboardOrderEndpointTests` (Trait S046) | pass |
| Red demos R1–R5 (`evidence/red/`) | each fails its target test; sources restored |
| Migration | none |
| Full suite + coverage gate (`dotnet format --verify-no-changes`, `dotnet build --no-incremental`, `dotnet test --solution Ewan.sln --coverage`, `tools/coverage-gate.ps1`) | format clean, 0 warnings, 1532/1532 pass, coverage PASS (538 classes at 100% line + branch) |

## Decisions taken for the owner (please review)
`spec.md` Clarifications, decisions 1–5 — notably decision 3 (an order that has money, returns or ratings attached is not deleted: 422 with Laravel's failure body; Laravel hard-deleted any order) and decision 5 (the dashboard order routes need staff with `orders.*`; Laravel answered a client's token).

## Frontend impact
`frontend-handoff/FE-22-dashboard-orders.md` — bulk delete in `views/company/orders/index.vue` must show the 422 message for protected orders.
