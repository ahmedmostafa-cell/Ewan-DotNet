# Feature Specification: F-06 — Tabby (buy now, pay later)

**Story:** F-06 · **Branch:** `f06-tabby` · **Scope:** greenfield gateway on the existing payment ledger, no migration
· **Input:** rev 4 §3 (F-06 "Tabby integration"), §4 item 1 (sandbox keys = BA-05), R-01 §7.2 (checkout total payable,
captured amount verified and allocated), R-01 schema (`payments.method` already lists `tabby`; `payment_events` for
webhooks applied once; `refunds` with `requested/succeeded/failed` and `gateway_refund_id`), owner delegation 2026-12-09.

## Ground check (exists vs missing)

| Item | Exists | Missing |
|---|---|---|
| Laravel | nothing (no Tabby code, config or routes) | everything — this is new behaviour, not a port |
| Ledger | `payments` (method, status, gateway reference, raw), `payment_allocations`, `payment_events` (unique gateway + event id), `refunds` (status, gateway refund id) | — (no migration) |
| Card pattern (Q-04) | `ITapGateway` + `TapVerifier` + `TapGateway` (named HttpClient, options section, never-committed key), `FakeTap` test host; checkout scope rule (representative order pays the checkout's unpaid orders) | a gateway that creates sessions, captures, closes and refunds |
| Checkout | `pay_type in:wallet,card,cash`; card orders are created unpaid | `tabby` |
| Refunds | `OrderMoney.RefundAsync` credits every captured allocation to the wallet (cancel, reject, delete, return) | a refund back to the gateway for instalment payments |
| Background work | none (no hosted services) | a worker to send gateway refunds |

Classification: greenfield (gateway) on extend-only ledger; consumer-visible: new pay type, new routes (FE-44).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (off without keys):** configuration section `Tabby` (`SecretKey`, `MerchantCode`, `BaseUrl` default
  `https://api.tabby.ai/api/v2/`, `Currency` SAR, `WebhookHeader` default `X-Tabby-Secret`, `WebhookSecret`,
  `SuccessUrl`/`CancelUrl`/`FailureUrl`, `TimeoutSeconds`). Unlike Tap (Q-04: trusted and flagged when no key), an
  instalment payment cannot be trusted unverified: without `SecretKey` the checkout refuses `pay_type=tabby` exactly as it
  refuses any unknown type (422 `pay_type`), and the Tabby routes answer 422 `api.orders.payment_method_unavailable`.
  Keys are the owner's (BA-05) and never committed; the runbook names the variables. BA-05 closes as "built behind
  configuration and proved against a fake Tabby; going live = set the keys" (same treatment as BA-04).
- **Decision 2 (checkout):** with Tabby on, `pay_type` accepts `tabby`; orders are created unpaid, exactly like card.
  The create-order response is unchanged.
- **Decision 3 (session):** `POST /api/client/orders/{id}/tabby` — for the client's own unpaid, not cancelled Tabby order.
  Scope is Q-04's rule: the representative order pays the checkout's unpaid Tabby orders, any other order only itself.
  Creates a Tabby checkout session (amount to the cent, SAR, buyer name/phone/email, order reference = the checkout
  code, items, the app's language, merchant URLs) and records a `payments` row (method `tabby`, status `initiated`,
  purpose `checkout|order`, gateway reference = Tabby payment id). Answers `{data: {payment_id, payment_url}}`.
  A rejected session → 422 `api.orders.tabby_rejected`; Tabby down or an unreadable answer → 422
  `api.messages.something_went_wrong_please_try_again`; in both cases nothing is recorded (no money can have moved).
- **Decision 4 (confirm — app and webhook share one path):** `POST /api/client/orders/{id}/tabby/confirm`
  (`payment_id`) and `POST /api/webhooks/tabby` both run the same confirmation: the payment is **always re-read from
  Tabby** (the webhook body is never trusted). `AUTHORIZED` (or already `CLOSED`) for exactly the recorded amount and
  currency, with every target order still payable → capture the amount → payment `captured`, allocations written,
  orders `paid`. A target no longer payable (cancelled or paid meanwhile) → the authorization is closed (no money
  taken), payment `cancelled`, refused. `REJECTED`/`EXPIRED` → `failed`. `CREATED` → nothing yet (the app is told to
  wait: 422 `api.orders.payment_not_completed`). A payment already captured answers success without calling Tabby
  again (idempotent). The order row lock makes the app and the webhook arriving together capture once.
- **Decision 5 (webhook auth):** Tabby sends the header registered with the webhook (the body is read from the parsed
  request input, re-encoded); `WebhookHeader: WebhookSecret`
  must match (constant-time) or 401. Each delivery is stored in `payment_events` (event id = `{payment id}:{status}`),
  applied once; unknown payment ids are stored and ignored (200, so Tabby does not retry forever).
- **Decision 6 (refunds go back to Tabby):** a cancellation, rejection, delete or accepted return of a Tabby-paid order
  no longer credits the wallet for the Tabby allocation: a `refunds` row is written `requested` (same amount rules,
  same operation key) inside the order's transaction. Wallet/card allocations are unchanged.
- **Decision 7 (refund worker):** a hosted worker (every `Tabby:RefundIntervalSeconds`, default 60) sends each
  `requested` Tabby refund (`POST payments/{id}/refunds`, amount, reference = operation key so a retry is not refunded
  twice by Tabby): success → `succeeded` + gateway refund id; Tabby's 4xx → `failed` and every staff account is
  notified (`notify_type: refund_failed`); timeout / 5xx → stays `requested` for the next run.
- **Decision 8 (keys and docs):** no dashboard keys (client routes + webhook). Approved route additions: 3. FE-44: the
  app's Tabby option, session → web view → confirm, and the merchant URLs it intercepts.

## Requirements
- FR-1 Tabby is unavailable unless `Tabby:SecretKey` is set (decision 1).
- FR-2 Session creation follows the Q-04 scope rule and records an `initiated` payment (decision 3).
- FR-3 Money is captured only after Tabby confirms an authorization for the exact amount, once (decisions 4–5).
- FR-4 Refunds of Tabby money go back to Tabby, retried until Tabby answers (decisions 6–7).

## Success criteria
- Integration tests against a fake Tabby (no network) cover: off without key; session (scope, rejection); confirm by app
  and by webhook (captured once when both arrive, amount mismatch, expired, not-payable → closed); webhook auth;
  cancellation → `requested` refund → worker → `succeeded`; 4xx → `failed` + staff notice; 5xx → retried.
- Red demos: capture without re-reading Tabby, amount check removed, webhook auth removed, refund credited to the
  wallet, worker marking a 5xx as failed.

## Assumptions to confirm with the sandbox (BA-05)
Tabby API v2 shapes as documented publicly: `POST checkout` → `{id, status: created|rejected, payment: {id},
configuration.available_products.installments[0].web_url}`; `GET payments/{id}` → `{id, status, amount, currency}`;
`POST payments/{id}/captures|close|refunds`. The gateway is one class (`TabbyGateway`), so a difference found in the
sandbox is a one-file change.
