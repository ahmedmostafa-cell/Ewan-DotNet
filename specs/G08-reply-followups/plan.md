# Plan: G-08

| File | Change | FR |
|---|---|---|
| `Endpoints/Orders/ProviderOrderEndpoints.cs` | The refused change answers `StatusCodes.Status422UnprocessableEntity`, body unchanged. | FR-1 |
| `Localization/Lang/ar.json` | `api.auth.account_banned_by_admin` → «الحساب محظور من الإدارة بسبب: :ban_reason». | FR-2 |
| `Features/Orders/OrderMoney.cs` | `CreditCashReturnAsync` (wallet credit, no payment); `WalletIdAsync` and `CreditAsync` extracted from `RefundAsync` so both paths credit the wallet the same way. | FR-3 |
| `Features/Orders/ReturnFeatures.cs` | `AcceptAsync`: a positive credit on a cash order → `CreditCashReturnAsync`; on other orders → `RefundAsync` as before. | FR-3 |
| `docs/open-points.md`, `OpenPointsRegisterTests`, `FE-54`, `fe-reply-2026-12-15-triage.md`, `deltas/G-08.json` | Rows, final story G-08, handoff, triage, replay deltas. | FR-4 |

## Tests (`Category=G08`)
1. `ReturnEndpointTests.G08_an_accepted_cash_return_credits_the_clients_wallet_once` — cash order delivered, two lines returned: accepting one credits 11.50 (10 + 15% VAT) once (a second accept is 404), the rejected line credits nothing; one `charge` transaction with the order id and no payment id; no `refunds` row; the sale reversal is written.
2. `ProviderOrderEndpointTests.G05_D15_…` (traits G05 + G08) — 422 with the same en/ar body; the order unchanged.
3. `ClientBanEndpointTests.A_ban_shows_…` (G06) — the banned app request in Arabic reads «الحساب محظور من الإدارة بسبب: Abusive reviews».
Updated: `Coupon_shares_…` (the delivered cash order's 23 is now credited), `ProviderOrderEndpointTests.Delivery_posts_the_vendor_earnings_once_and_marks_the_order_paid` (its decision 9 refusal is 422).

## Verification
Build `--no-incremental` → G08 + affected categories → unit project → format → full contract replay. Red demo: R1 the cash credit removed → test 1 red.
