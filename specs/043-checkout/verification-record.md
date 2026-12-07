# Verification Record: S-043 — checkout and card confirmation

**Date:** 2026-12-07 · **Branch:** `p27-checkout` (stacked on S-042) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf)

## Evidence
| Gate | Result |
|---|---|
| Golden `S-043/checkout` (36 steps, recorded from Laravel, seed `full+checkout`) | replays 1/1 on .NET |
| `CheckoutEndpointTests` (5 tests, Trait S043) | 5/5 pass |
| Coverage of `CheckoutFeatures.cs`, `ClientOrderView.cs` on S043 alone | 100% line + branch |
| Red demos R1–R6 (`evidence/red/`) | each fails its target test; sources restored |
| Migration `20261207023437_OrderAppPrice` | SQL read: `ALTER TABLE orders ADD app_price decimal(18,2) NOT NULL DEFAULT 0.0` |
| Full suite + coverage gate | run on this branch (stack top) — see the PR |

## Notes
- Golden step 23 sends a coupon that is both inactive and not yet started: Laravel answers the date refusal first ("Ensure coupon start or end date"), and .NET matches.
- The test MySQL container now runs with `--log-bin-trust-function-creators=1` so tests can create race triggers as a non-SUPER user.

## Decisions taken for the owner (please review)
`spec.md` Clarifications, decisions 1–11. Escalations kept as Laravel: **E1** (Tap transactionId not verified; captures flagged `needs_review`), **E-43a** (free-shipping threshold not applied at checkout).

## Frontend impact
`frontend-handoff/FE-19-checkout.md`.
