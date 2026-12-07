# Deep Review: S-044 — client orders

**Reviewer:** Claude (self-review, approach A) · **Date:** 2026-12-07 · **Scope:** `ClientOrderFeatures.cs`, `ClientOrderEndpoints.cs` (4 routes, `SimpleOrderResource`, cancel notification), `IAppDb` (+`Refunds`, `Returns`), `ClientOrderListEndpointTests`, golden `S-044/client-orders`, overlay `media`.

## Ground check
Extend-only: every table existed (R-01); S-043's order printer and loader reused; no migration.

## Findings
| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | High (money) | Laravel credits the order total on cancelling **any** card/wallet order, paid or not | **Fixed** (decision 4): only captured, unrefunded allocations are refunded, each once (`refunds.operation_key` unique) |
| 2 | Medium | Cancel read-then-write races the provider's status change | **Fixed**: one conditional update on id + user + `pending`; a lost race is Laravel's 404 |
| 3 | Medium | Laravel's client list 500s when any line's product has no image (`ProductMediaResource(null)`) | **Fixed**: such lines add no image; golden records with images (overlay `media`), the no-image case is an integration test |
| 4 | Low | `IgnoreQueryFilters()` in the media join also un-hid soft-deleted products | **Fixed** (filters kept); test covers a gone product |
| 5 | Low | Wallet credit read-modify-write | **Fixed**: atomic increment, balances read after |
| 6 | Info | Coupon use not given back on cancel; no staff notification | Kept as Laravel (decision 6) |

## Tests / coverage
- `ClientOrderListEndpointTests` (4 tests, Trait S044): pass; `ClientOrderFeatures.cs` 100% line + branch on S044 alone.
- Golden replays first try; red demos R1–R7 each fail their target test.

**Verdict:** PASS pending the full gate.
