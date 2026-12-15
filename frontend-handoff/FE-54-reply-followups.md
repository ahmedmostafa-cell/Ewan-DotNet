# FE-54 — Follow-ups to the front-end messages of 2026-12-15 (G-08)

## D15 — refused provider status change is now 422
`POST /api/provider/change_status/{order_id}` with a status the store cannot set (e.g. `client_cancel`) answers
**422** with the same body as before:

```json
{"status":"fail","data":null,"message":"The store cannot move the order to this status."}
```

Arabic: «لا يمكن للمتجر تغيير الطلب إلى هذه الحالة». Every other answer of the route is unchanged (200 on success, 404 for
an order not in an allowed status, 422 `errors` for an invalid `status`). The Flutter app never calls this route; the
Vue Provider portal already shows the message of a 422.

## Ban message spacing
The Arabic message a banned client (or store) gets at login and on every request now reads
«الحساب محظور من الإدارة بسبب: <السبب>» (colon and space before the reason; «الإدارة» instead of «الإدارى»). English is
unchanged: "The account is banned by admin <reason>". The 403 body keys (`is_active`, `is_ban`) are unchanged.

## Cash orders: an accepted return is credited to the client's wallet
Until now an accepted return refunded card and wallet orders only. From G-08, accepting a returned line of a **cash**
order credits the client's wallet with what the client paid for that line (price less its coupon share, plus its VAT),
exactly like a wallet order:
- the client sees the amount in `GET /api/client/wallet_transations` / `all_transations` as a `charge` with the order id;
- the client can spend it on the next order or ask for a withdrawal to the bank (existing flow);
- the store's sale is reversed as before (vendor statement unchanged).

No request or response shape changes. A screen that told the client "cash returns are refunded in cash" should say the
amount goes to the wallet.

## F515 — which screens are needed
No new screens. One action only:

| Need | Where | API |
|---|---|---|
| Remove a main category from a store | Admin → Providers → edit form: a remove (×) button on each linked **main** category, with a confirm dialog; refresh the store's categories after it | `POST /api/dashboard/delete_provider_category` form `user_id`, `category_id` (a main category the store has). 200 `status: success` with the deleted message in `messages` (note: `messages`, as Laravel); 422 `status: fail` with the "something went wrong" message when the store does not have that main category. Key `provider.update` |

The tree in the form cannot do this on its own: saving keeps every main category the store already has (only
sub-categories follow the checkboxes). After removing a main category, uncheck its sub-categories and save if they
should go too.

Not needed (already covered or no UI): dashboard statistics (home page uses `GET statistics`), withdrawal details (the
list shows bank, account, IBAN, status and reason), rating details (the ratings list), `products_without_paginate`
(only for a picker that needs every product), the products sort column.

## Demo server
See the backend reply: Railway (owner's account), `main` after G-08, your Drive package. The dump imports into a clean
MySQL 8.0 and `migrate` reports "Schema up to date". Change the three dashboard passwords right after the import
(`POST /api/dashboard/change_password` while signed in as each account, or the profile screen).
