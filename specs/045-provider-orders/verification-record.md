# Verification Record: S-045 — provider orders + status state machine

**Date:** 2026-12-07 · **Branch:** `p29-provider-orders` (stacked on S-044) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-045/provider-orders` (85 steps, recorded from Laravel, seed `full+checkout+media`) | replays 1/1 |
| `ProviderOrderEndpointTests` (5 tests, Trait S045) | 5/5 pass |
| Red demos R1–R7 (`evidence/red/`) | each fails its target test; sources restored |
| Migration | none |
| Full suite + coverage gate (`dotnet format --verify-no-changes`, `dotnet build --no-incremental`, `dotnet test --solution Ewan.sln --coverage`, `tools/coverage-gate.ps1`) | format clean, 0 warnings, 1529/1529 pass, coverage PASS (531 classes at 100% line + branch) |

## Notes
- First gate run: 16 `RejectReason` integration tests failed on a MySQL command timeout while red demos ran concurrently (load, not code), plus one uncovered branch in `ProviderOrderHandlers` (fixed by a test that prints a provider client, 660015c). The rerun above is clean.
- `OrderMoney` (restock + refund of captured allocations) and `OrderQueries` are now shared by S-044 and S-045.

## Decisions taken for the owner (please review)
`spec.md` Clarifications, decisions 1–10 — notably decision 1 (a provider acts only on its own order in an allowed status; Laravel's `preparing` took any order), decision 3 (vendor ledger sale/commission on delivery) and decision 5 (refund only what was captured). Escalations E-45a (store name in the push, empty as Laravel) and E-45b (timeline marks only the client's own steps, as Laravel) wait for the owner.

## Frontend impact
`frontend-handoff/FE-21-provider-orders.md`.
