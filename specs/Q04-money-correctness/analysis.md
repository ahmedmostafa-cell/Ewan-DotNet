# Analysis: Q-04

| Check | Result |
|---|---|
| Every site behind the six rows found | card payment `ConfirmCardPayment` (`CheckoutFeatures.cs`), top-ups `ChargeWallet` (`WalletFeatures.cs`, client and provider through one handler), checkout shipping `OrdersAsync`, cart shipping `AnswerAsync`, return credit `ReturnHandlers` (one call site), deploy settings/runbook |
| Consumer side read | Flutter `release`: goSell service (SAR, returns `source_id`), card checkout and order-screen payment, wallet top-up flow (no call before Tap), bloc failure handling; SDK result keys from `go_sell_sdk_flutter` 2.4.15 |
| Spec ↔ plan ↔ tasks | each FR has a task; each fix has a Q04 integration fact (bug case + legitimate case) and a red demo (R1–R5); money math has unit worked examples |
| One declaration | "does this id pay this amount": `TapLookup.Pays`; free shipping: `OrderMath.FreeShipping` via `CartHandlers.FreeShippingAsync`; return credit: `OrderMath.ReturnCredit`; top-up rule and messages: `ChargeRules` / `ChargeMessages` (charge and charge/check) |
| Consumer contract | URLs, request fields and response shapes unchanged; refusals reuse the existing 422 `fail` answers; two approved additions (`{client,provider}/charge/check`, owner S-049, route gate); FE-36 |
| Configuration | `Tap:SecretKey` unset by default (compose `TAP_SECRET_KEY` empty): behaviour identical to before; no key in any committed file (secret scan) |
| Migration | none (existing `payments` columns: `needs_review`, `scope`, `currency`, `gateway_response`) |
| Goldens | recorded responses never edited; differences measured from the S-003 replay into `deltas/Q-04.json` |
| Scope added | none; found and registered: Q04-N1 (app ships Tap secret keys → Z-01), Q04-N2 (VAT on returned lines → Q-05), FE-36 (app changes → Z-01) |

No CRITICAL/HIGH findings open.
