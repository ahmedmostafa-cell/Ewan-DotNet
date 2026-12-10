# Feature Specification: F-07 — Tamara (buy now, pay later)

**Story:** F-07 · **Branch:** `f07-tamara` · **Scope:** second gateway on the F-06 instalment flow, no migration
· **Input:** rev 4 §3 (F-07 "Tamara integration"), §4 item 1 (sandbox keys = BA-06), F-06 decisions 1–8 (same flow),
owner delegation 2026-12-09.

## Ground check (exists vs missing)

| Item | Exists | Missing |
|---|---|---|
| Laravel | nothing (no Tamara code) | everything — new behaviour |
| Instalment flow | F-06: session (Q-04 scope rule), confirmation shared by app and webhook (re-read, exact amount, row lock, capture once), refunds back to the gateway via a worker — written for Tabby only (`ITabbyGateway`, `TabbyHandlers`, `/tabby` routes) | a second gateway |
| Ledger | `payments.method` lists `tamara`; `payment_events`; `refunds` | — |
| Lang | `api.orders.pay_type.tamara` ("Tamara" / "تمارا") | rejection message |

Classification: extend-only (generalise F-06, add one gateway); consumer-visible: pay type `tamara`, three routes (FE-45).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (off without keys):** section `Tamara` (`ApiToken`, `NotificationKey`, `BaseUrl` default
  `https://api.tamara.co/`, `Currency` SAR, `CountryCode` SA, `Instalments` 3, `SuccessUrl`/`CancelUrl`/`FailureUrl`,
  `NotificationUrl`, `TimeoutSeconds`). Without `ApiToken` `pay_type=tamara` is refused and the routes answer
  "payment method not available" — as F-06.
- **Decision 2 (one flow):** F-06's Tabby-only types become the instalment contract (`IInstallmentGateway`,
  `InstallmentHandlers`, `InstallmentEndpoints`, `InstallmentRefundWorker`); Tabby and Tamara are two implementations.
  Gateway statuses map to `Pending | Authorized | Captured | Failed`; everything else (scope, exact amount, lock, capture
  once, close on mismatch, refunds) is shared and already proved by F-06's tests, which pass unchanged after the move.
  Routes per gateway: `POST client/orders/{id}/tamara`, `POST client/orders/{id}/tamara/confirm` (`payment_id` = Tamara
  `order_id`), `POST webhooks/tamara`. The refund worker's pace moves to `Payments:RefundIntervalSeconds` (shared).
- **Decision 3 (session):** Tamara checkout `PAY_BY_INSTALMENTS`, 3 instalments, consumer from the client, shipping
  address line/city from the order's address, locale `ar_SA`/`en_US`. Tamara refuses an ineligible buyer or basket with a
  4xx → 422 "Tamara could not approve this purchase…"; 5xx/timeout → "The data was not saved, please try again".
- **Decision 4 (authorise then capture):** Tamara's `approved` must be authorised by the merchant before capture:
  `CaptureAsync` calls `orders/{id}/authorise` (an error for an already-authorised order is ignored) then
  `payments/capture` for the exact amount. `fully_captured`/`partially_captured`/`…_refunded` = already captured
  (recorded without capturing again); `declined`/`expired`/`canceled` = failed; `new` = pending.
- **Decision 5 (notification auth):** Tamara signs each notification with a JWT (`tamaraToken` query parameter or
  `Authorization: Bearer`), HS256 with `NotificationKey`; the signature must match, `alg` must be HS256, an `exp` claim
  must be in the future. Else 401. The body (`order_id`, `order_status`) only names the order to re-read.
- **Decision 6 (cancel and refunds):** a mismatch releases the authorization with `orders/{id}/cancel` (amount);
  refunds use `payments/simplified-refund/{id}` (amount, comment = operation key); 4xx → failed + staff notice (the notice
  names the gateway), 5xx → retried.
- **Decision 7 (keys and docs):** no dashboard keys. Approved routes: 3. FE-45 (app). BA-06 closes like BA-05.

## Success criteria
- `CheckoutEndpointTests.Tamara.cs` (F07) against a fake Tamara whose capture refuses an order not authorised (Tamara's
  rule): off without token; session (eligible, refused, down); new → wait; approved → authorise + capture once;
  declined; other amount → cancelled; already captured; notifications (missing, wrong key, expired, `alg: none`,
  malformed → 401; query and bearer accepted; once); refunds back to Tamara (succeeded, refused + staff notice).
- F-06 tests pass unchanged after the generalisation.
- Red demos: capture without authorise, signature unchecked, expired token accepted, Tamara refund to the wallet,
  declined read as pending.

## Assumptions to confirm with the sandbox (BA-06)
Shapes from Tamara's public API (`POST checkout`, `GET merchants/orders/{id}`, `POST orders/{id}/authorise`,
`POST payments/capture`, `POST orders/{id}/cancel`, `POST payments/simplified-refund/{id}`, notification JWT). All
HTTP shapes live in `TamaraGateway.cs`.
