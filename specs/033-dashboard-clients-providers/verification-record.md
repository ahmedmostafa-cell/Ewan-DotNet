# Verification Record: S-033 — dashboard clients and providers

**Date:** 2026-12-06 · **Branch:** `p17-dashboard-people` · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean (after a whitespace fix to the new test file) |
| Full suite (sequential, with coverage) | **1457/1457 passed** |
| Coverage gate (full run) | FAIL on one branch: `DashboardPeopleHandlers` line 320, case "start date readable, end date unreadable" (5/6 branches). |
| Fix | Integration step `start_date=<today>&end_date=later` → total 0. Re-run `--filter-trait Category=S033` with coverage: 4/4 passed; `DashboardPeopleHandlers` (236 lines) and `DashboardPeopleEndpoints` (76 lines) have **0 line/branch gaps in the integration module alone**. No production code changed after the full run. CI runs the full gate on the PR. |
| S-033 golden replays (`clients`, `providers`, recorded from Laravel) | passed |
| Red demos R1–R4 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |

## Decisions taken for the owner (please review)
1. `client_orders` → S-044, `provider_orders` → S-045, and `provider_products` + provider `show`/`store`/`update` → S-034. They print order/product resources those stories port (manifest + matrix owners updated).
2. A client update keeps the location fields (country, lat, lng, location description) it does not send. Laravel nulled them.
3. An uploaded client avatar is stored. Laravel's `except(['avatar'])` dropped it.
4. Client and provider deletes are soft deletes.

## Frontend impact
None: same URLs, fields and shapes.
