# Feature Specification: F-02 — assign orders to delivery men, filter, print sheet

**Story:** F-02 · **Branch:** `f02-assign-print` (stacked on `f01-delivery-men`) · **Scope:** extend-only, no migration ·
**Input:** rev 4 §3 (F-02 "Assign orders to a delivery man; filter orders by delivery man; print-sheet data (orders,
items, receipt code/QR per order)"), rev 4 §4 item 3 (REV4-3: the backend provides the data, the admin page prints it),
R-01 design (`orders.delivery_agent_id`, `assigned_at`, unique `receipt_code`; permission `orders.assign_delivery`;
§7.9 delivery state), owner voice notes 2026-12-04; owner delegation 2026-12-09.

## Ground check (exists vs missing)
.NET at F-01 (00948f0); Laravel never had couriers; Vue Admin has no assign/sheet UI.

| Item | Exists | Missing |
|---|---|---|
| Order delivery fields | `Order.DeliveryAgentId`, `AssignedAt`, `ReceiptCode` (8 chars, unique index, generated at checkout), `ReceiptConfirmedAt`, `DeliveredAt` | — |
| Delivery men | F-01 routes, active picker | — |
| Dashboard orders | `GET dashboard/orders` (filters status, dates, pay type, user, provider, match code; 15 per page), `show`, `destroy` (S-046) | delivery-man filter; delivery man in the resource |
| Assign | — | routes, rules, permission key |
| Print sheet | — | data route |

Classification: extend-only. Consumer-visible changes: additive keys on the dashboard order resource and a new query
parameter (FE-40).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (assign):** `POST /api/dashboard/orders/assign_delivery_agent` with `delivery_agent_id` (required, an
  **active** delivery man) and `order_ids` (required array, 1–100, distinct, existing orders). All or nothing: if any
  order cannot be assigned the request is refused (422, `errors.order_ids.N`) and nothing changes. Assigning sets
  `delivery_agent_id` and `assigned_at` (now); re-assigning an order already assigned moves it (new `assigned_at`).
  Reason: the admin assigns a batch to one courier and prints his sheet.
- **Decision 2 (which orders):** assignable while the store has accepted it and it is not yet delivered:
  `preparing`, `exit_from_the_store`, `in_the_way`. Pending, delivered, finished, cancelled and rejected orders are
  refused (`errors.order_ids.N`: "This order cannot be assigned to a delivery man in its current status").
- **Decision 3 (unassign):** `POST /api/dashboard/orders/unassign_delivery_agent` with `order_ids` (same rules) clears
  `delivery_agent_id` and `assigned_at` for orders in the same assignable statuses. Both answer `data: {count}` — the
  orders changed; the write is one conditional statement, so an order whose status changed between the check and the
  write is left untouched and not counted.
- **Decision 4 (permission):** both routes use the new key `orders.assign_delivery` (R-01's name). Seeded: superadmin and
  admin; not the accountant. Side-bar: a control permission (not shown in the side bar).
- **Decision 5 (filter + resource):** `GET dashboard/orders` accepts `delivery_agent_id` (an id, or `none` for orders
  without one); the dashboard order resource adds `delivery_agent` (`{id, name, phone_code, phone}` or null),
  `assigned_at` (`Y-m-d H:i` Riyadh or null) and `receipt_code` — after the existing keys.
- **Decision 6 (print sheet):** `GET /api/dashboard/delivery_agents/{delivery_agent}/sheet` (key
  `delivery_agents.show`) returns the courier and his **open** orders (assigned, in the assignable statuses), oldest
  assignment first: per order `id`, `status`, `pay_type`, `is_payment`, `client` (name, phone), `address` (text, city,
  district, lat/lng), `provider` (store name, phone), `items` (product name, colour/size, quantity, price), `total_price`,
  `amount_to_collect` (the order total when paid in cash and not yet paid, else 0), `receipt_code` and `qr_value` (the
  string the QR encodes = the receipt code; the admin page renders it), plus sheet totals (`orders_count`,
  `amount_to_collect`) and `printed_at`. Reason: rev 4 §4 item 3 — data from the backend, printing in the admin page.
- **Decision 7 (codes):** the receipt code stays the 8-character code created at checkout (unique). F-03 lets the client
  confirm with it (typed or scanned).

## Requirements
- FR-001 Assign/unassign routes per decisions 1–4, one transaction, conditional update (status still assignable).
- FR-002 Orders list filter and resource keys per decision 5.
- FR-003 Sheet route per decision 6.
- FR-004 Catalog additions, seeder action title, approved routes, traceability, FE-40, register row DEC-F02; REV4-3
  already closed by the owner's answer — evidence updated.

## Success criteria
- SC-001 Integration tests: assign/reassign/unassign, each refusal (inactive man, wrong status, unknown order, too many),
  all-or-nothing, filter (id and `none`), resource keys, sheet contents and totals, permissions (accountant 403 on assign).
- SC-002 Golden replay of S-046 dashboard orders keeps matching except the added keys (deltas).
