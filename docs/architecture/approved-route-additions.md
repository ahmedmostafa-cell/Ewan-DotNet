# Approved route additions (design D23)

Routes .NET may serve that Laravel's `route:list` does not contain. Each needs a design reference. The route-table gate
(`Ewan.ContractTests.Traceability.RouteTableGateTests`) reads the table below.

| Method | Path | Owner | Reason |
|---|---|---|---|
| GET | `/health` | S-001 | Railway health check (served by nginx in Laravel's image, not a Laravel route) |
| GET | `/api/v2/client/products/{id}` | S-039 | Flutter `release` builds call it; no Laravel branch ever defined it (404 today) — alias of the v1 product details (analysis 10 §0) |
| POST | `/api/contributor/fcm_update` | S-027 | Flutter `release` posts its refreshed push token here at start-up (`lib/config/firebase_notifications.dart:38`); no Laravel branch defines it (silent 404, analysis 10 §0 (b), FN-2) — records `type` + `device_token` for the Bearer account like login does; QC F122, Q-03 |
| POST | `/api/client/charge/check` | S-049 | QC F129, Q-04: the app charges the card before `client/charge` validates the top-up limits (charged but not credited). Checks `amount` with `charge`'s own rule and messages before Tap's payment sheet opens; answers the limits (FE-36) |
| POST | `/api/provider/charge/check` | S-049 | Same check for the provider wallet top-up (QC F129, Q-04; FE-36) |
| GET | `/api/dashboard/delivery_agents` | F-01 | Rev 4 §3 F-01 (delivery men admin CRUD; Laravel never had them): list, `keyword` / `is_active` filters, 10 per page; key `delivery_agents.index` (FE-39) |
| POST | `/api/dashboard/delivery_agents` | F-01 | Add a delivery man (`delivery_agents.store`, FE-39) |
| GET | `/api/dashboard/delivery_agents_without_pagination` | F-01 | Active delivery men for the F-02 assign picker (`delivery_agents.index`, FE-39) |
| GET | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Show one (`delivery_agents.show`, FE-39) |
| PUT | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Update (`delivery_agents.update`, FE-39) |
| PATCH | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Update (`delivery_agents.update`, FE-39) |
| DELETE | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Delete one without history, else 422 (`delivery_agents.destroy`, FE-39) |
| POST | `/api/dashboard/orders/assign_delivery_agent` | F-02 | Rev 4 §3 F-02: assign a batch of orders (`order_ids`) to an active delivery man; key `orders.assign_delivery` (R-01) (FE-40) |
| POST | `/api/dashboard/orders/unassign_delivery_agent` | F-02 | Clear the delivery man of a batch of orders (`orders.assign_delivery`, FE-40) |
| GET | `/api/dashboard/delivery_agents/{delivery_agent}/sheet` | F-02 | Print-sheet data of a delivery man's open orders with receipt codes (rev 4 §4 item 3: the admin page prints; `delivery_agents.show`, FE-40) |
| POST | `/api/client/orders/{order}/confirm_receipt` | F-03 | Rev 4 §3 F-03 / R-01 §7.9: the ordering client confirms receipt with the courier's code (typed or the scanned QR value); orders with a delivery man reach `delivered` only this way or by staff (FE-41) |
| POST | `/api/dashboard/orders/{order}/mark_delivered` | F-03 | R-01 §7.9 admin override: staff deliver an order with a courier without the code (`orders.assign_delivery`, FE-41) |
| GET | `/api/dashboard/accounting/vendors` | F-04 | Rev 4 §3 F-04 / R-01 §8.6: the accountant's vendor list with the period's taken, delivered, commission, returns, cash collected, paid and the balance owed (`accounting.index`, FE-42) |
| GET | `/api/dashboard/accounting/vendors/{provider}` | F-04 | Rev 4 §3 F-04: one vendor's statement — figures and the period's ledger entries (`accounting.show`, FE-42) |
| POST | `/api/dashboard/accounting/vendors/{provider}/payouts` | F-04 | R-01 §8.6: the accountant records a payout to the vendor, never above the balance (`accounting.payout`, FE-42) |
| GET | `/api/dashboard/cash_collections/pending` | F-05 | R-01 §7.8: delivered cash orders whose cash is not recorded yet, by courier (`cash_collections.index`, FE-43) |
| GET | `/api/dashboard/cash_collections` | F-05 | R-01 §7.8: recorded cash collections (live rows) with totals (`cash_collections.index`, FE-43) |
| POST | `/api/dashboard/cash_collections` | F-05 | R-01 §7.8: the accountant records the cash a courier handed in for one order (`cash_collections.store`, FE-43) |
| POST | `/api/dashboard/cash_collections/{collection}/correct` | F-05 | R-01 §7.8: a correction row replaces a collection (`cash_collections.update`, FE-43) |
| GET | `/api/client/withdrawals` | F-05 | QC F206: the client's own withdrawal requests and their status (FE-43) |
| GET | `/api/provider/withdrawals` | F-05 | QC F206: the provider's own withdrawal requests, statuses and reject reasons (FE-43) |
| POST | `/api/client/orders/{id}/tabby` | F-06 | Rev 4 §3 F-06: a Tabby checkout session for the client's unpaid Tabby order (Q-04 scope rule; FE-44) |
| POST | `/api/client/orders/{id}/tabby/confirm` | F-06 | Rev 4 §3 F-06: the app confirms a Tabby payment; captured only after Tabby confirms the authorization (FE-44) |
| POST | `/api/webhooks/tabby` | F-06 | Rev 4 §3 F-06: Tabby's payment webhook (secret header; the payment is re-read from Tabby) |
| POST | `/api/client/orders/{id}/tamara` | F-07 | Rev 4 §3 F-07: a Tamara checkout for the client's unpaid Tamara order (same flow as Tabby; FE-45) |
| POST | `/api/client/orders/{id}/tamara/confirm` | F-07 | Rev 4 §3 F-07: the app confirms a Tamara payment; authorised and captured only after Tamara approves (FE-45) |
| POST | `/api/webhooks/tamara` | F-07 | Rev 4 §3 F-07: Tamara's notifications (HS256-signed token; the order is re-read from Tamara) |
| POST | `/api/dashboard/client/{client}/ban` | G-06 | Front-end ticket B9 (2026-12-14): the dashboard bans a client with a `ban_reason`; the app refuses a banned account on its next request (Q-02). Key `client.ban` (FE-52) |
| POST | `/api/dashboard/client/{client}/unban` | G-06 | B9: lift the ban and clear the reason (`client.ban`, FE-52) |
