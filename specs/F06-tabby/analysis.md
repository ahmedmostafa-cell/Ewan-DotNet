# Analysis: F-06

| Check | Result |
|---|---|
| Ground check | Laravel has no Tabby code; the R-01 ledger already carries `payments.method = tabby`, `payment_events`, `refunds` (status + gateway id); Tap (Q-04) gives the gateway/test-host pattern; refunds only knew the wallet |
| Spec ↔ tasks | each decision has a task and a test; red demos on the capture gate, the amount check, webhook auth, refund routing and the retry rule |
| One declaration | Tabby statuses and scope: `TabbyHandlers` (`TargetsAsync` = Q-04 scope rule); HTTP shapes: `TabbyGateway` only (one file to adjust after the sandbox); refund routing: `OrderMoney.RefundAsync` |
| Money | money is taken only after Tabby confirms an authorization of exactly the recorded amount and currency for orders still payable; the payment row is locked so the app and the webhook capture once; an answer lost after a capture is recovered (`CLOSED` recorded without capturing again); Tabby money is never credited to the wallet; refunds carry the operation key as Tabby reference |
| Consumer contract | additive: a pay type accepted only with keys, three routes; checkout and order answers unchanged (FE-44) |
| Migration | none (`IAppDb.PaymentEvents` exposes an existing table) |
| Scope moved | Tamara → F-07 (will reuse the same shape) |

No CRITICAL/HIGH findings open.
