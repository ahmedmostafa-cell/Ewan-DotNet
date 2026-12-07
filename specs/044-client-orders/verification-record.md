# Verification Record: S-044 — client orders

**Date:** 2026-12-07 · **Branch:** `p28-client-orders` (stacked on S-043) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-044/client-orders` (61 steps, recorded from Laravel, seed `full+checkout+media`) | replays 1/1 |
| `ClientOrderListEndpointTests` (4 tests, Trait S044) | 4/4 pass |
| Coverage of `ClientOrderFeatures.cs` on S044 alone | 100% line + branch |
| Red demos R1–R7 (`evidence/red/`) | each fails its target test; sources restored |
| Migration | none |
| Full suite + coverage gate (`dotnet build --no-incremental`, `dotnet test --solution Ewan.sln --coverage`, `tools/coverage-gate.ps1`) | 0 warnings, 1523/1523 pass, coverage PASS (521 classes at 100% line + branch) |

## Notes
- New overlay `Seeds/overlays/media.sql` (and its .NET equivalent in `DotNetTarget`): a trigger gives each product created by a scenario one image, because Laravel's client order list fails (500) on a product without images and scenarios cannot upload files.
- Recorded: an unreadable `from_date` lists everything (MySQL `0000-00-00`), an unreadable `to_date` nothing.

## Decisions taken for the owner (please review)
`spec.md` Clarifications, decisions 1–9 — notably decision 4 (refund only what was captured).

## Frontend impact
`frontend-handoff/FE-20-client-orders.md`.
