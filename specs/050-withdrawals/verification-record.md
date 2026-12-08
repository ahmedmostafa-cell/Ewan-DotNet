# Verification Record: S-050 — dashboard withdrawals (list, show, decide)

**Date:** 2026-12-08 · **Branch:** `p34-withdrawals` (stacked on S-049) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-050/withdrawals` (41 steps, recorded from Laravel) | replays 1/1 |
| `WithdrawalEndpointTests` (Trait S050) | 2/2 pass; integration module alone covers the new classes 100% line + branch |
| Red demos R1–R6 (`evidence/red/`) | each fails its target test; sources restored |
| Migration | none |
| Full suite + coverage gate | run on the PR branch (recorded in the PR) |

## Decisions taken for the owner (please review)
`spec.md` Clarifications: decision 3 (decided once; conditional debit — concurrent acceptances cannot pay twice or overdraw), decision 5 (rejection reason stored and printed), decision 2 (store/update/destroy keep Laravel's 500).

## Frontend impact
`frontend-handoff/FE-26-withdrawals.md`.
