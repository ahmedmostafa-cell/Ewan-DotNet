# FE-41 — Client confirms receipt by code / QR; staff override (F-03)

Nothing existing is renamed. Orders **with a delivery man** can no longer be set to `delivered` by the store (S-045):
the client confirms, or staff override.

| Route | Who | Body | Answer |
|---|---|---|---|
| `POST client/orders/{id}/confirm_receipt` | the ordering client (`auth:api`) | `code` — typed, or the scanned QR value (the same string; spaces and case ignored) | 200 `{data: <client order>, status: "success", message: "Receipt confirmed"}`; 422 `errors.code` "The receipt code is not correct"; 422 `errors.order` "This order cannot be confirmed now" (no delivery man, or not `exit_from_the_store`/`in_the_way`); 404 another client's order. **Repeating it after success answers 200 again and changes nothing.** |
| `POST dashboard/orders/{id}/mark_delivered` | staff with `orders.assign_delivery` | — | 200 `{data: null, message: "The order was marked as delivered"}`; 422 `errors.order` in other statuses or without a delivery man (use the store flow); 404 unknown; 403 without the key |

**Client order resource** (`client/orders`, `client/orders/{id}`, the confirm answer) adds, after `order_status`:
`delivery_agent` (`{name, phone_code, phone}` or null), `can_confirm_receipt` (bool), `receipt_confirmed_at`
(`Y-m-d H:i`, Riyadh, or null). The client never receives the code.

**Timeline (`order_status`)**: a step is now `done` when the order went through it, whoever made the change (store,
staff, client) — before, only the client's own steps were. Skipped steps stay `waiting`; the current one is
`in_progress`.

**Client app (Flutter):**
1. Order details: when `can_confirm_receipt` is true show "Confirm receipt" with two options: **scan the QR** on the
   courier's sheet (send its text as `code`) or **type the code**. Show `delivery_agent` name and a call button.
2. On 200 refresh the order from `data`; show 422 `errors.code` / `errors.order` under the field.
3. Show `receipt_confirmed_at` as "Received at …" when set.

**Store app**: a new push/notification `notify_type: client`, `notify_status: delivered` — "the client … confirmed
receiving the order …"; open the order as for the other client events.

**Vue Admin:** order details: a "Mark delivered" button for orders with a delivery man in `exit_from_the_store` /
`in_the_way` (needs `orders.assign_delivery`), with a confirm dialog.
