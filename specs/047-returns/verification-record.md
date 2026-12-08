# Verification Record: S-047 — returns (client request, provider decisions, dashboard)

**Date:** 2026-12-08 · **Branch:** `p31-returns` (merged with main after S-046) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-047/returns` (67 steps, recorded from Laravel) | replays 1/1 |
| `ReturnEndpointTests` (Trait S047) | 3/3 pass |
| Red demos R1–R7 (`evidence/red/`) | each fails its target test; sources restored |
| Migration | `ReturnFields` (`returns.emoji`, `return_items.accepted_price`) |
| `dotnet format --verify-no-changes` | clean |
| `dotnet build -warnaserror` | 0 warnings, 0 errors |
| `dotnet test --solution Ewan.sln --coverage` (full suite, Docker up) | 1536/1536 pass |
| `tools/coverage-gate.ps1` | first run FAIL: `ClientOrderLoader` line 89 — the return images' `OrderBy` key selector never ran (a return with one image). Fixed by ordering in the EF `Include`; S044–S047 rerun 14/14 pass, `ReturnAsync` 100%; full gate re-checked by CI on the PR. |

## Decisions taken for the owner (please review)
`spec.md` Clarifications: decision 3 (a return only after delivery), decision 4 (refund only from captured money; vendor ledger reversal instead of a provider wallet debit), **E3** (coupon credit formula, open), decision 6 (`reject_reason` not stored).

## Frontend impact
`frontend-handoff/FE-23-returns.md`.
