# FE-22 — Dashboard orders (S-046)

Routes unchanged: `GET /api/dashboard/orders`, `GET /api/dashboard/orders/{id}`, `DELETE /api/dashboard/orders/{id}`. Shapes, permissions (`orders.index|show|destroy`) and messages unchanged.
Checked against Ewan-Vue-Admin `feature/ui-unified-shell` (PR #37): `views/company/orders/index.vue` (bulk delete, `match_order_code` filter, `client`/`provider`), `components/ew/EwGlobalSearch.vue`, `components/ew/charts/orderAnalytics.js`.

What changes for the admin panel:
1. **Deleting an order that holds money or customer records is refused** — payments, refunds, wallet or vendor-ledger entries, cash collections, returns or ratings: `422 {"status":"fail","data":null,"messages":"<something went wrong>"}` (Laravel's existing failure body; Laravel deleted it and lost the money trail). In a bulk delete, these rows come back as failures; a clearer message ("paid orders cannot be deleted") would help the user.
2. Deleting a still-active order (pending → in the way) returns its stock.
3. `match_order_code` is the checkout's code (same 6 digits, shared by the orders of one checkout).
4. Dates filter only when both `from_date` and `to_date` are sent (as Laravel).
