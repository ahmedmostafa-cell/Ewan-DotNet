# FE-45 — Tamara in the client app (F-07)

Same three steps as Tabby (FE-44), with `tamara` in place of `tabby`. Tamara is offered only when the server has its
keys: with them unset `pay_type=tamara` is refused (422 `errors.pay_type`).

1. Checkout with `pay_type: "tamara"` → unpaid orders, as card.
2. `POST client/orders/{id}/tamara` → `{data: {payment_id, payment_url}}` (`payment_id` is Tamara's order id). Open
   `payment_url` in a web view. 422 "Tamara could not approve this purchase, please choose another payment method"
   = Tamara declined the buyer/basket.
3. On the success page (`https://ewan.sa/payments/tamara/success` by default) call
   `POST client/orders/{id}/tamara/confirm` with `payment_id` → the order, "Paid successfully". 422 "The payment is not
   completed yet" = retry shortly (the server also gets Tamara's notification). Cancel/failure pages: nothing paid.
4. Refunds of Tamara orders go back to Tamara, not to the wallet.

`pay_type_trans` already prints "Tamara" / "تمارا".
