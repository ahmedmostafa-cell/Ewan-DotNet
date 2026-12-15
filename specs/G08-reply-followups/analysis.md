# Analysis: G-08

| Check | Result |
|---|---|
| Sites | `ProviderOrderEndpoints.ChangeStatus` (the only `fail` answer of the route); `ar.json` key `api.auth.account_banned_by_admin` (used by login and `AccountStandingAnswer`, one key for both); `ReturnHandlers.AcceptAsync` (the only place a return line is credited); `OrderMoney` (the only wallet-credit code for orders) |
| Consumers | Vue Provider shows a 422 message (owner check); Flutter never calls `provider/change_status` (owner check); the ban text is shown as sent; the cash credit appears in the existing wallet history (`charge`, order id) |
| Spec ↔ plan ↔ tasks | FR-1 → T002; FR-2 → T003; FR-3 → T004; FR-4 → T009; FR-5 → T005, T006 |
| One declaration | The wallet credit (atomic increment + `charge` row) is written once in `OrderMoney.CreditAsync`, used by card/wallet refunds and by cash returns; the wallet lookup once in `WalletIdAsync` |
| Contract | S-045 step 57 status 200 → 422 (`deltas/G-08.json`); S-047 (returns, includes a delivered cash order) replays unchanged because the golden compares responses, and the wallet credit adds no response key |

## Findings applied
- **F1 (high, applied):** a cash order has no `payments` row, so `RefundAsync` (allocation-based) would credit nothing and a `refunds` row needs a payment id. The cash path credits the wallet directly with `PaymentId = null` and writes no `refunds` row.
- **F2 (medium, applied):** a zero credit (a line the coupon paid in full, no VAT) must not write an empty wallet transaction; both branches check `credited > 0` and the G08 test covers it (coverage gate: line 248 4/4).
- **F3 (medium, applied):** double credit: the line's `pending → accepted` update is conditional and inside the decision's transaction, so a second accept is 404 and credits nothing (asserted in the G08 test).
- **F4 (low, applied):** the register fence names G-07 as final; G-08 becomes the final story (decision 6).

No CRITICAL/HIGH findings open.
