# FE-23 — Returns (S-047)

Routes unchanged: `POST /api/client/return_orders`, `GET /api/provider/return_orders`, `POST /api/provider/change_return_status/{item_id}`, `GET /api/dashboard/return_orders`, `GET /api/dashboard/return_orders/{id}` (and the provider `return_orders/{id}` / `delete_return_order/{id}` routes, which still answer 500 as in Laravel). Shapes, permissions (`return_orders.index|show`) and messages unchanged.
Checked against `feature/ui-unified-shell`: Ewan-Vue-Admin `views/company/returned-orders/{index,Show}.vue` (list with page/date/user/provider filters, detail with `return_order_items`, `images`, `emoji`, `text`); Ewan-Vue-Provider `views/company/orders/Show.vue` (`return_order_items` on the order).

What changes:
1. **Mobile app (client):** a return can be requested only for a delivered or finished order. Earlier states answer `422 {"status":"fail","data":null,"message":"the order can be returned only after it is delivered"}` (ar: «لا يمكن إرجاع الطلب إلا بعد توصيله»). Hide the return button until the order is delivered.
2. A request without `items`, with an unknown line or a negative quantity now gets the usual 422 validation body instead of a 500.
3. Accepting a line refunds the client's wallet only from money actually captured for the order (an unpaid card order refunds nothing); the provider's wallet is no longer debited — the reversal is in the vendor earnings ledger (accountant statement).
4. `reject_reason` stays `""` (Laravel never saved the provider's reason; owner decision pending). The provider panel has no return-decision screen on this branch; the provider app's decision call is unchanged.
5. The dashboard has no delete for returns (as Laravel; the old admin button called a provider-only route).
