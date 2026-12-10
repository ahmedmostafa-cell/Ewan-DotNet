# Feature Specification: F-03 — receipt confirmation (code / QR)

**Story:** F-03 · **Branch:** `f03-receipt-confirmation` (stacked on `f02-assign-print`) · **Scope:** extend-only, no
migration · **Input:** rev 4 §3 (F-03 "Receipt confirmation: per-order code + QR; client app endpoint to confirm by code
or QR scan; stored: confirmed, delivered at, created at. Courier hands over only after the scan"), R-01 §7.9 (orders with
a delivery agent reach `delivered` only by the ordering client's confirmation or an admin override; status, history and
`delivered_at` in one transaction; repeated confirmation succeeds without change), open points **F222** and **E8**
(timeline marks only `pending`; provider steps never marked), owner delegation 2026-12-09.

## Ground check (exists vs missing)

| Item | Exists | Missing |
|---|---|---|
| Fields | `orders.receipt_code` (unique, 8 chars, checkout), `receipt_confirmed_at`, `delivered_at`, `delivery_agent_id` | — |
| Provider "delivered" | refused for orders with a delivery agent (S-045 decision 2); writes history, `delivered_at`, `is_payment = paid`, vendor ledger sale/commission | shared with the new paths |
| Status history | every change writes `order_status_history` (S-045 decision 6) | — |
| Timeline | `ClientOrderLoader` marks done only the client's own history rows (Laravel parity, E-45b) | all actors' rows (F222/E8) |
| Client confirmation | — | route |
| Admin override | — | route |
| Sheet / print | F-02 prints `receipt_code` and `qr_value` (= the code) | — |

Classification: extend-only. Consumer-visible: two new routes, additive keys on the client order resource, timeline
`done` marks (FE-41).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (client route):** `POST /api/client/orders/{order}/confirm_receipt` with `code` (typed, or the scanned QR
  value — the same string). Only the ordering client (else 404). Code compared trimmed and case-insensitive.
- **Decision 2 (when):** the order must have a delivery agent and be `exit_from_the_store` or `in_the_way` (the courier
  has it); otherwise 422 `errors.order` "This order cannot be confirmed now". A wrong code is 422 `errors.code`
  "The receipt code is not correct". An order already confirmed answers 200 with the order and changes nothing
  (R-01 §7.9 idempotence).
- **Decision 3 (effect):** in one transaction, a conditional update (status still `exit_from_the_store`/`in_the_way`,
  not confirmed) sets `status = delivered`, `receipt_confirmed_at = delivered_at = now`, `is_payment = paid` (the
  provider's delivered path does the same, S-045 decision 4); adds the history row (changed by the client) and the
  vendor ledger sale and commission entries (S-045 decision 3, shared code). Then the provider gets the usual
  notification + push (`type` provider, status `delivered`). Answer: the client order resource (like `client/orders/{id}`)
  with message "Receipt confirmed".
- **Decision 4 (admin override):** `POST /api/dashboard/orders/{order}/mark_delivered` (key `orders.assign_delivery`,
  F-02's delivery-management key) delivers an order with a delivery agent in the same statuses without a code (lost
  phone, courier problem), recording the staff member in the history; `receipt_confirmed_at` stays null (not confirmed
  by the client). 422 in other statuses or without an agent (those use the provider flow). Answer: `{data: null, status,
  message}`.
- **Decision 5 (resource):** the client order resource adds `delivery_agent` (`{name, phone_code, phone}` or null),
  `can_confirm_receipt` (bool: decision 2 holds and not yet confirmed) and `receipt_confirmed_at` (`Y-m-d H:i` or null),
  after `order_status`. The client never receives the code itself (it is on the courier's sheet).
- **Decision 6 (timeline, F222/E8):** a timeline step is `done` when the order's history holds it, whoever changed it
  (client, store, staff); `in_progress` for the current status as before. Steps the order skipped stay `waiting`.

## Requirements
- FR-001 Client confirm route (decisions 1–3) and admin override (decision 4), sharing one delivery recorder with the
  provider's delivered path.
- FR-002 Resource keys (decision 5), timeline (decision 6).
- FR-003 Catalog addition, approved routes, lang keys, traceability, FE-41, register: F222 and E8 closed, DEC-F03.

## Success criteria
- SC-001 Integration tests: confirm by code (case/space-insensitive), wrong code, wrong client, no agent / wrong status,
  repeated confirm, ledger + history + push, admin override and its refusals, timeline marks, permission.
- SC-002 Replays: timeline/resource changes registered as deltas.
