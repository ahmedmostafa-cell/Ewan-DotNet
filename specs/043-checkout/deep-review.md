# Deep Review: S-043 — checkout and card confirmation

**Reviewer:** Claude (self-review, approach A) · **Date:** 2026-12-07 · **Scope:** `CheckoutFeatures.cs`, `ClientOrderView.cs`, `ClientOrderEndpoints.cs`, the `CartEndpoints.Detail` / `ClientAccountEndpoints.Address` / `ClientAddressHandlers.LoadViewAsync` extractions, migration `OrderAppPrice`, `CheckoutEndpointTests`, golden `S-043/checkout`.

## Ground check
| Item | State |
|---|---|
| `orders`, `order_items`, `checkouts`, `payments`, `payment_allocations`, `wallet_transactions`, `coupon_redemptions`, `order_status_histories` | existed (R-01) |
| `orders.app_price` | **added** (migration read: one `ADD … decimal(18,2) NOT NULL DEFAULT 0.0`; the seeder fills it) |
| `POST client/orders`, `POST client/orders/{id}/is_payment` | new (owner S-043 in the matrix) |
| Cart pricing, coupon refusal, address view | reused from S-041 / S-042 / S-027 (made internal, not copied) |

Scope: **extend-only** on the R-01 schema, plus one column.

## Findings
| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | Medium | Wallet pre-check ignores shipping (Laravel's), so a balance between items+VAT and the real total would go negative | **Fixed**: the payment is a conditional update on the checkout total; short → 422, everything rolled back (test `Races_refuse_instead_of_overselling`) |
| 2 | Medium | Stock and coupon limits were read-then-write (oversell / overuse under concurrency) | **Fixed**: conditional `UPDATE … WHERE quantity >= n` / `num_of_used < max_used_num`; races forced with MySQL triggers in tests |
| 3 | Low | Rating lookup by `FirstOrDefault(a && b)` left an untestable branch | **Fixed**: keyed lookup |
| 4 | Low | Two simultaneous `is_payment` calls with the same new transaction id: the second hits the unique `idempotency_key` → 500 | **Accepted**: money-safe (never posted twice); a same-instant replay is not a real client flow. Recorded here |
| 5 | Info | Card `transactionId` not verified with Tap (E1, open) | Kept as Laravel; every capture is recorded `needs_review` for the accountant |
| 6 | Info | Free-shipping threshold not applied at checkout (E-43a) | Kept as Laravel; escalated |

## Tests / coverage
- `CheckoutEndpointTests` (5 tests, Trait S043): pass; `CheckoutFeatures.cs` and `ClientOrderView.cs` 100% line + branch on S043 alone.
- Red demos R1–R6: see `evidence/red/`.

**Verdict:** PASS pending the golden replay and the full gate (see the verification record).
