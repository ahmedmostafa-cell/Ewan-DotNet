# Deep review: Q-04 money correctness (self-review, loop policy)

Scope read: `TapPayments.cs` (Application), `TapGateway.cs` + DI wiring (Infrastructure), `CheckoutFeatures.cs`
(`ConfirmCardPayment`, `Capture`, `OrdersAsync`), `WalletFeatures.cs` (`ChargeWallet`, `CheckCharge`, `KeepAsync`,
`TopUpAsync`), `WalletEndpoints.cs`, `CartFeatures.cs` (`FreeShippingAsync`, `AnswerAsync`), `OrderMath.cs`,
`ReturnFeatures.cs`, `OrderMoney.RefundAsync`, compose / `.env.example` / runbook, the unit and integration tests, the
matrix rows, `deltas/Q-04.json`. Laravel: `OrderController@isPayment`, both `WalletController@charge`, `ChargeRequest`,
`Traits/Cart.php`, `Traits/OrderOperation.php`, `ReturnOrderController`. Consumers: Flutter `release` goSell service,
cart payment, order screen, wallet top-up and bloc; `go_sell_sdk_flutter` 2.4.15 result keys.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | First draft of the `is_payment` scope check refused a correct checkout-total charge (it compared the order's own total after the checkout total had matched); caught by the Q04 integration fact. | Fixed: the order's own total is tried only when the checkout total does not match (decision 4); fact green. |
| 2 | HIGH | The `release` app sends the SDK's `source_id`, not the charge id: with the key set, every payment from today's app would be refused. | Decision 2: key stays unset until FE-36 item 1 ships; the runbook orders the steps; FE-36 row → Z-01. |
| 3 | HIGH | The app embeds Tap secret keys (live and sandbox). | Outside this repo: not copied anywhere; owner rotation + app change (FE-36 item 3, row Q04-N1 → Z-01); runbook says to use a fresh key. |
| 4 | MEDIUM | A crafted `transaction_id` (`..`, `/`, `?`) could have pointed the authenticated request at another Tap path. | Only `[A-Za-z0-9_-]{1,128}` ids are sent; others are "no charge" (`An_id_that_is_not_a_tap_id_is_never_sent_with_the_key`). |
| 5 | MEDIUM | Unverified mode keeps an out-of-limit claim's row at the *claimed* amount (we cannot know what was charged). | Intended (decision 5): the row is uncredited and flagged; the accountant checks it in Tap's dashboard before any refund. |
| 6 | LOW | Two concurrent `is_payment` posts with the same new id: the loser hits the unique gateway reference (500), as before Q-04. | Unchanged behaviour (S-043); money is applied once. |
| 7 | LOW | Tap unreachable in verified mode refuses a payment whose card may have been charged. | Logged per payment; the app can repost the same id (it is not recorded on refusal); decision 1. |
| 8 | LOW | VAT charged on a returned line is not refunded. | Unchanged; registered Q04-N2 → Q-05 (decision 7). |
| 9 | INFO | `FaildChargeState` is never emitted in the app's wallet bloc: refusals show nothing. | FE-36 item 4. |

Red demos R1–R5 (`evidence/red/`): each restores the old behaviour at one site and fails its target tests; sources
restored and rebuilt.
