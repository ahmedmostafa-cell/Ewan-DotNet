# FE-36 — Money correctness (Q-04)

No URL, request field or response shape changes on existing routes; one new route per wallet side. What the API now
answers differently:

| Route | Change | Answer |
|---|---|---|
| `POST client/orders/{id}/is_payment` | With the server's Tap key set (owner switch, `docs/deploy/README.md` "Tap payment verification"), `transactionId` must be a **Tap charge id** that Tap reports `CAPTURED` for the order's amount in SAR, not used before (QC F114, E1). The checkout's representative order is paid for the checkout total (all its unpaid card orders), or — when the charge is that order's own total — for itself only. Without the key: unchanged (trusted, flagged for the accountant). | unchanged: 200 `paid_successfully` / `the_order_has_been_prepaid`; refusal 422 `{status: "fail", data: null, message}` |
| `POST client/charge`, `POST provider/charge` | Same verification for wallet top-ups (`transaction_id` = Tap charge id, `amount` = the charged amount) (F114). An `amount` outside the limits is still refused with the same 422, but money Tap took is now kept for the accountant to refund instead of being lost (F129). | unchanged |
| `POST client/charge/check`, `POST provider/charge/check` (new, signed in) | Checks a top-up `amount` against the limits **before** the card is charged (F129); same rule and messages as `charge` (`min:1`, `max: setting max_charge or 10000`). | 200 `{status: "success", message: "", data: {min_charge: 1, max_charge: 10000}}`; 422 standard validation (`errors.amount`); 401 signed out |
| `POST client/orders` (checkout) | The free-shipping threshold (`total_product_for_discount_shipping`) the cart already applied is now applied at checkout too (QC F125): when the cart shows shipping 0, the orders charge 0. | unchanged keys; `shipping_price` / `total_price` now match the cart |
| `POST provider/change_return_status/{item_id}` (accept) | A returned line now gives back what the client paid for it: its price less its share of the order's coupon discount (escalation E3). Laravel gave back the coupon *percentage* of the price (a 10% coupon refunded 10%). | unchanged keys; `accepted_price` and `total_price_after_returned` carry the new amounts |

**Flutter client (`release`) — action needed before the owner switches verification on:**
1. `lib/payments/go_sell/go_sell_service.dart:140`: return `tapSDKResult['charge_id']` instead of
   `tapSDKResult['source_id']`. The SDK result carries both (`go_sell_sdk_flutter` 2.4.15,
   `GoSellSdKDelegate.java:328`, `SwiftGoSellSdkFlutterPlugin.swift:400`); only the charge id can be looked up with Tap.
   Both callers (`view/nav_bar/cart/view/payment.dart:87`, `view/orders/view/single_order.dart:302`, wallet
   `view/wallet/components/btns_control_widget.dart:73`) then send it unchanged as `transactionId` / `transaction_id`.
2. Wallet top-up (`btns_control_widget.dart:68`): after `dialog.addAmount`, call `POST client/charge/check` with
   `{amount}` and open the payment sheet only on 200; on 422 show `errors.amount[0]`. The answer's `min_charge` /
   `max_charge` can label the amount field. The provider app (if it tops up) does the same with `provider/charge/check`.
3. **Security (owner + app):** `go_sell_service.dart:17-24` ships Tap **secret** keys (live and sandbox) inside the app
   binary. Anyone holding the app can call Tap's API as the merchant. The owner should rotate both keys in the Tap
   dashboard; the app should configure the SDK as Tap's current SDK documentation prescribes for mobile keys, and the new
   secret key goes only to the server (`Tap__SecretKey`). Register row Q04-N1.
4. `view/wallet/bloc/bloc.dart` (`StartChargeWalletEvent`, `StartAllTransactionsEvent`): `FaildChargeState(...)` is
   created but never `emit`ted, so a refused top-up shows nothing; emit it so the 422 message is shown.

**Vue Admin / Vue Provider:** no change needed. The accountant finds money to refund as `payments` rows with
`scope = unallocated`, `needs_review = 1` (F-05 wallet/cash ledger will list them).
