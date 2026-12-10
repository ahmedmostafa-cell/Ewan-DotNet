# Feature Specification: F-05 — cash collections and withdrawal flows

**Story:** F-05 · **Branch:** `f05-cash-wallet` (stacked on `f04-vendor-statement`) · **Scope:** extend-only, no migration
· **Input:** rev 4 §3 (F-05 "Wallet and cash payment flows in the ledger"), R-01 §7.8 (cash collections: expected =
the order's unpaid amount, collected, courier at collection time, recorded by the accountant, correction rows; separate
from delivery confirmation and payouts), §8.6 (withdrawals debit the deposit wallet), open points **F206** (provider
cannot see its withdrawal requests), **F207** (no notification on accept/reject), **F228** (a provider's request
notifies no staff), owner delegation 2026-12-09.

## Ground check (exists vs missing)

| Item | Exists | Missing |
|---|---|---|
| Wallet payments | checkout by wallet writes a captured `payments` row allocated to its orders + a wallet transaction (S-043); cancellations refund to the wallet (`OrderMoney.ReleaseAsync`); top-ups and admin adjustments (S-049) | — |
| Cash orders | `pay_type = cash`; delivery marks `is_payment = paid` (S-045, F-03); the courier sheet shows the amount to collect (F-02) | recording what the courier hands in |
| `cash_collections` | table (R-01), read by the F-04 statement | routes |
| Withdrawals | request (client/provider), staff list/show/decide (S-050); a client's request notifies every staff account | requester's own list (F206), decision notification (F207), provider request notifies staff (F228) |

Classification: extend-only; consumer-visible: new routes and keys, new notifications (FE-43).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (pending cash):** `GET /api/dashboard/cash_collections/pending` (`cash_collections.index`) — cash orders
  that are `delivered` or `finished` with no live collection (a live row = one no later row corrects): `id, total
  (expected), delivered_at, delivery_agent {id, name, phone}|null, client {id, name}, provider {id, name}`. Filter
  `delivery_agent_id` (id or `none`). Paginated 15, oldest delivery first; `meta`-level totals `count` and `expected`.
- **Decision 2 (record):** `POST /api/dashboard/cash_collections` (`cash_collections.store`) — `order_id` (a cash order,
  delivered or finished, without a live collection), `collected_amount` (numeric ≥ 0, 2 decimals), `note` (required when
  the amount differs from the expected, max 1000). Expected = the order total; courier = the order's delivery man at
  that moment; collected at = now; recorded by = the staff member. The order row is locked first, so two submissions
  cannot record the same order twice (the second gets 422 `errors.order_id`).
- **Decision 3 (correct):** `POST /api/dashboard/cash_collections/{id}/correct` (`cash_collections.update`) —
  `collected_amount`, `note` (required). Only a live row can be corrected; the correction is a new row pointing to it
  (R-01 §7.8: rows are never edited). 422 `errors.collection` for a row already corrected.
- **Decision 4 (list):** `GET /api/dashboard/cash_collections` (`cash_collections.index`) — live rows, newest first,
  filters `delivery_agent_id`, `from`/`to` (collected date, Riyadh), paginated 15: `id, order_id, delivery_agent,
  expected_amount, collected_amount, difference, collected_at, recorded_by {id, name}, note, corrects_id`; totals
  `expected`, `collected`, `difference` for the filter.
- **Decision 5 (keys):** resource `cash_collections` (label Finance): `index`, `store`, `update`; the accountant gets all
  three.
- **Decision 6 (own withdrawals, F206):** `GET /api/client/withdrawals` and `GET /api/provider/withdrawals` (the
  signed-in account's requests, newest first, paginated 10): `id, amount, status, status_trans, rejected_reason,
  created_at`.
- **Decision 7 (decision notice, F207):** accepting or rejecting a request writes a database notification to the
  requester (`notify_type: withdrawal`, `notify_status`, `notify_id`, `title`/`body` ar+en from `dashboard.wallet.accepted|
  rejected`, the reason appended when rejected) and pushes it in the requester's locale. A decision that fails
  (insufficient balance, no wallet) notifies no one.
- **Decision 8 (staff notice, F228):** a provider's request notifies the staff exactly as a client's does (every staff
  account, `ManagementNotification`).

## Requirements
- FR-001 Cash routes (decisions 1–4) with one live-row rule shared by pending, list, record and correct.
- FR-002 Keys and accountant grants (decision 5); catalog `ADDITIONS`; approved routes.
- FR-003 Withdrawal list, decision and staff notices (decisions 6–8).
- FR-004 Register: F206, F207, F228, DEC-F05 closed; FE-43.

## Success criteria
- SC-001 Integration tests: pending set and filters; record (expected, courier, note rule, refusals: not cash, not
  delivered, already collected, two at once); correct (new row, live only); list totals and filters; permissions;
  own withdrawals per side; decision notices (accepted, rejected with reason, none on failure); provider request
  notifies staff.
- SC-002 Red demos: corrected rows counted live, a second collection of one order, pending lists unpaid card orders,
  note rule skipped, decision notice sent on failure.
