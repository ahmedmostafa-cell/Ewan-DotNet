# FE-44 — Tabby in the client app (F-06)

Nothing existing changes. Tabby is offered only when the server has its keys: with them unset, `pay_type=tabby` is
refused like any unknown type (422 `errors.pay_type`), so the app can ship the option first and hide it on that error.

**Flow**
1. Checkout as today with `pay_type: "tabby"` → the orders are created unpaid (`is_payment: not_paid`), like card.
2. `POST client/orders/{id}/tabby` (the order id the checkout answered — it pays the whole checkout; any other order
   pays itself) → `{data: {payment_id, payment_url}}`. Open `payment_url` in a web view.
   422 messages: "This payment method is not available", "Tabby could not approve this purchase, please choose another
   payment method" (offer another pay type), "The order has been paid", "The data was not saved, please try again".
3. The web view ends on one of the merchant pages (configurable on the server, defaults
   `https://ewan.sa/payments/tabby/success|cancel|failure`). On **success** call
   `POST client/orders/{id}/tabby/confirm` with `payment_id` → `{data: <order>, message: "Paid successfully"}`.
   422 "The payment is not completed yet" = Tabby has not confirmed yet: retry after a few seconds (the server also
   receives Tabby's webhook, so the order may already be paid — reload it). 422 "The data was not saved, please try
   again" = rejected / expired / changed: no money was taken. On **cancel/failure** nothing is paid; the client may start
   a new session or choose another method.
4. Refunds of Tabby payments (cancel, reject, return) go back to Tabby, not to the wallet — the order screen should not
   promise a wallet credit for Tabby orders.

**Labels:** `pay_type_trans` already prints "Tabby" / "تابي" for Tabby orders.
