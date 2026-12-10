# Deep review: F-07 Tamara (self-review, loop policy)

Scope read: `InstallmentPayments.cs`, `InstallmentFeatures.cs`, `InstallmentEndpoints.cs`, `InstallmentRefundWorker.cs`,
`GatewayHttp.cs`, `TabbyGateway.cs`, `TamaraGateway.cs`, `DependencyInjection.cs`, `CheckoutFeatures.cs`,
`OrderMoney.cs`, `Program.cs`, lang en/ar, `TamaraTestHost.cs`, `CheckoutEndpointTests.Tamara.cs`,
`CheckoutEndpointTests.Tabby.cs`, `TabbyTestHost.cs`, runbook, routes, register, matrix, FE-45.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Copying F-06 for Tamara would duplicate the money rules (scope, exact amount, lock, capture once, refunds) in two places that drift. | One flow (`InstallmentHandlers`) over `IInstallmentGateway`; gateway files only map shapes and statuses; F-06 tests prove the move. |
| 2 | HIGH | Tamara rejects a capture of an order it approved but the merchant did not authorise; a gateway that only captured would leave every approved order unpaid. | `CaptureAsync` authorises first; the fake refuses captures of non-authorised orders (Tamara's rule); red demo R1. |
| 3 | HIGH | A notification endpoint that accepts unsigned or `alg: none` tokens lets anyone trigger confirmations. | HS256 signature checked in constant time, `alg` pinned, `exp` honoured; tests for wrong key, expired, `none`, malformed; red demos R2, R3. (Confirmations re-read from Tamara anyway.) |
| 4 | MEDIUM | Tamara answers an ineligible buyer/basket with a 4xx at checkout; read as an outage the app would say "try again" forever. | 4xx → rejection message; 5xx/timeout → "not saved" (tests both). |
| 5 | MEDIUM | The refund-failed notice said "Tabby" in both languages and for every gateway. | The gateway name comes from `api.orders.pay_type.*` per language. |
| 6 | LOW | `Tabby__RefundIntervalSeconds` becomes `Payments__RefundIntervalSeconds` (shared worker). | Never deployed (F-06 merged hours earlier, keys unset); runbook updated. |
| 7 | INFO | Tamara shapes follow the public API, not yet a sandbox. | All in `TamaraGateway.cs`; BA-06 runbook step 4. |

Red demos (`evidence/red/`): R1–R5 all red.
