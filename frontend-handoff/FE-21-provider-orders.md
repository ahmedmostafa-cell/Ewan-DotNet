# FE-21 — Provider orders and status changes (S-045)

Routes unchanged: `GET /api/provider/orders`, `GET /api/provider/orders/{id}`, `POST /api/provider/change_status/{order_id}`, `GET /api/dashboard/provider_orders/{id}`. Shapes and messages unchanged.
Checked against Ewan-Vue-Provider `feature/ui-unified-shell` (PR #43): `src/components/orders/orderActions.js` and `src/components/ew/charts/orderAnalytics.js` (15 a page, `client`, `pay_type_trans`, `price_details`, `items`). Its steps are all allowed.

What changes for the apps:
1. **A status change only applies to the provider's own order, from an allowed status** — otherwise 404 (Laravel accepted `preparing`/`in_the_way`/`delivered`/`finished` on any order id):
   `preparing` ← pending · `exit_from_the_store` ← preparing · `in_the_way` ← preparing, exit_from_the_store · `delivered` ← preparing, exit_from_the_store, in_the_way · `finished` ← delivered · `provider_reject` ← pending · `provider_cancel` ← pending, preparing, exit_from_the_store, in_the_way.
   Repeating the same step returns 404 (e.g. a double tap).
2. **`provider_cancel` works** (Laravel always answered 500, so the `afterSaveError` read-back in `orderActions.js` is no longer needed for it). It now requires `rejected_reason` or `reject_reason_id`, like `provider_reject` — the unified shell already sends `rejected_reason`.
3. An order with a delivery agent cannot be marked `delivered` by the provider (the client confirms delivery): 404.
4. `finished` no longer credits/debits the provider wallet; earnings are posted to the vendor ledger on delivery (accountant statements). The provider wallet balance only moves with deposits and withdrawals.
5. Rejecting/cancelling refunds the client only what was actually captured (an unpaid card order refunds nothing).

Unchanged on purpose (owner decisions pending): the timeline (`order_status`) still marks only `pending` done; the push body's shop name is still empty (E-45a/E-45b).
