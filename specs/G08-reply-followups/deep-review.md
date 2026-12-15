# Deep review: G-08 front-end reply follow-ups

Read every changed file (`git diff main`): endpoint, ar.json, `OrderMoney`, `ReturnFeatures`, tests, register, deltas, FE-54, triage.

| # | Severity | Finding | Outcome |
|---|---|---|---|
| 1 | — | D15: only the status code changes; body, 404 path and validation 422 are untouched. The only caller handles 422. | Correct as built |
| 2 | — | The extraction of `WalletIdAsync` / `CreditAsync` keeps `RefundAsync`'s order of operations (wallet row, atomic increment, read-back, `refunds` row, `charge` row); S047/Q06/Q04 tests and the S-047 golden are unchanged. | Correct as built |
| 3 | — | Cash credit is capped by construction: each line is credited once, at `ReturnCredit` (≤ what the client paid for it). | Correct as built |
| 4 | Low | The cash credit does not check that a cash collection was recorded: returns exist only for delivered orders, where the courier already took the cash; the accountant's collection screen is unchanged. | Accepted (decision 3) |
| 5 | Low | English ban message keeps no colon ("…by admin <reason>"); only the Arabic was reported and the English tests pin it. | Accepted |

No CRITICAL / HIGH / MEDIUM findings.
