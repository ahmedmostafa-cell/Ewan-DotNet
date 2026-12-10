# FE-40 — Assign orders to delivery men, filter, print sheet (F-02)

Nothing existing is renamed. Staff without the key get 403; any other token 401 (FE-37).

| Route | Key | Body / query | Answer |
|---|---|---|---|
| `POST dashboard/orders/assign_delivery_agent` | `orders.assign_delivery` | `delivery_agent_id` (an **active** delivery man), `order_ids[]` (1–100, distinct) | 200 `{data: {count}, status: "success", message: "update successfully"}`; 422 `errors.delivery_agent_id` / `errors.order_ids` / `errors.order_ids.N` — **nothing changes when any order is refused**. Assignable: `preparing`, `exit_from_the_store`, `in_the_way` (else `order_ids.N`: "This order cannot be assigned to a delivery man in its current status"). Re-assigning moves the order. |
| `POST dashboard/orders/unassign_delivery_agent` | `orders.assign_delivery` | `order_ids[]` (same rules) | 200 `{data: {count}}`; 422 as above |
| `GET dashboard/orders` | `orders.index` | new optional `delivery_agent_id` = an id, or `none` (orders without one) | unchanged paginator |
| `GET dashboard/orders`, `GET dashboard/orders/{id}` | — | — | each order adds, after the existing keys: `delivery_agent` (`{id, name, phone_code, phone}` or null), `assigned_at` (`Y-m-d H:i`, Riyadh, or null), `receipt_code` |
| `GET dashboard/delivery_agents/{id}/sheet` | `delivery_agents.show` | — | 200 `data: {delivery_agent, orders[], orders_count, amount_to_collect, printed_at}`; 404 unknown id |

Sheet order item: `{id, status, status_trans, pay_type, pay_type_trans, is_payment, client {id, name, phone_code, phone},
provider {id, name, phone_code, phone}, address (the client address resource), items[] (the order item resource),
total_price, amount_to_collect, receipt_code, qr_value, assigned_at}`. Orders are the delivery man's **open** orders
(assigned, not yet delivered), oldest assignment first. `amount_to_collect` = the order total for an unpaid cash order,
else 0.

**Vue Admin (`feature/ui-unified-shell`):**
1. Orders list: a "Delivery man" filter (picker from `delivery_agents_without_pagination`, plus "Not assigned" =
   `none`) and a column showing `delivery_agent.name`.
2. Orders list: select orders → "Assign to delivery man" (picker) / "Remove delivery man"; show the 422 errors per row.
3. Delivery man page (FE-39): a "Print sheet" button → render `sheet` as a printable page: one block per order with the
   client, address, items, amount to collect and a **QR code of `qr_value`** with the `receipt_code` printed under it;
   totals at the bottom; `printed_at` in the header. The browser's print dialog prints it.
4. Roles: the new permission "Assign a delivery man to Orders" (`orders.assign_delivery`) appears in the permission
   tree; hide the assign buttons without it.

The client app confirms delivery with the receipt code or the QR in F-03.
