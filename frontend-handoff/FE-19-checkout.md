# FE-19 — Checkout: multi-store carts charge and confirm the whole checkout (S-043)

**Affects:** Flutter client app (checkout / payment confirmation), Vue dashboards (order notifications) · **Change size:** none required · **Since:** S-043

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API for single-store carts).

| When | Before (Laravel) | Now | What the user sees |
|---|---|---|---|
| Checkout of a cart with items from several stores | Response = the last store's order; wallet charged that order only; only that store notified | Response = the **whole checkout** in the same order shape (`id` = the last order, `items` = all items, `price_details` = the sums); the wallet pays everything; every store is notified | The confirmation and the Tap amount show the real total |
| Same, with a coupon | Coupon counted and fully discounted once per store | Counted once; the discount is shared between the stores' orders | Correct discount |
| `is_payment` from the checkout confirmation (the order returned at checkout) | Marked that order paid | Marks every unpaid card order of the checkout paid | All orders show paid |
| `is_payment` for one order from the order screen | Marked it paid | Same (only that order) | — |
| Paying by wallet when shipping pushes the total over the balance | Order placed, wallet negative | 422 "There is not enough balance" | The balance message |
| City shipping where the city does not ship | **500** | Order placed, shipping 0 | The order |
| A cart that exists but is empty / no wallet | **500** | 422 "cart is empty" / "There is not enough balance" | The message |
| Two buyers taking the last item at once | Both orders placed (oversold) | The second gets 422 "check the quantity of the products" | The message |

Kept as Laravel (escalations for the owner): the card `transactionId` is still **not verified with Tap** (E1; every card payment is now recorded and flagged for the accountant); the free-shipping threshold shown in the cart is **not** applied at checkout (E-43a).
