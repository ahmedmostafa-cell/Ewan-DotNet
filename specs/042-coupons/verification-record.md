# Verification Record: S-042 — coupons

**Date:** 2026-12-07 · **Branch:** `p26-coupons` (main merged in, after PR #45) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-042` (39 steps, recorded from Laravel) | replays 1/1 |
| `CouponEndpointTests` (2 tests, Trait S042) + validator unit tests | pass |
| Red demos R1–R5 (`evidence/red/`) | each fails its target test; sources restored |
| Full suite + coverage gate on this branch | 1512/1512 tests; coverage flagged `LaravelValidator.After` (unreachable lifted-null branch) → fixed in 62ddb45 |
| Full suite + coverage gate on the stack top (S-043, contains this branch + the fix) | 1518/1518 tests; coverage gate PASS (512 classes at 100%) |
| Migration `20261207010902_CouponLimitsNullable` | SQL read: `coupons.max_used_num` and `max_used_for_user` → `int NULL` |

## Decisions taken for the owner (please review)
`spec.md` Clarifications, decisions 1–10.

## Frontend impact
`frontend-handoff/FE-18-coupons.md`.
