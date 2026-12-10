# Functional Tests — Client App: Receipt confirmation, Tabby, Tamara, My withdrawals, Targeted coupons (Flutter)

## Story objective

The client (shopper) receives orders from Ewan's couriers and confirms receipt by scanning the QR on the courier's sheet
or typing its code; can pay by instalments with Tabby or Tamara (when the server has their keys); follows the
withdrawal requests made from the wallet and is told of each decision; and sees in the coupons list only the coupons
meant for them, with a notification when a coupon is aimed at them. Stories F-03, F-05, F-06, F-07, F-08.

**Status today:** the backend is built and tested for every row. In the app (`release` 15ae214) the **coupons list is
built** (it already shows only the caller's coupons — the filtering is server-side), everything else is **not built**
(FE-41, FE-43, FE-44, FE-45, FE-46; see `frontend-handoff/FE-47-consolidated.md`). Gap cases describe the intended
flow; **Check today** lines are API-level checks with the client's token.

Terms: **receipt code** = the short code printed under the order's QR on the courier's sheet. **Tabby / Tamara** =
buy-now-pay-later providers: the client is sent to their page, approves, and Ewan captures the payment after checking
it with them. **Segment** = a group a coupon can target: new customers (no delivered/finished order yet), clients,
providers.

> **Device:** Android emulator or phone with the app pointed at the API (`10.0.2.2:<port>` on the emulator).
> **Accounts:** `client1@ewan.test` … (demo password, README). Tabby/Tamara cases need the server keys set
> (`Tabby__SecretKey`, `Tamara__ApiToken` — sandbox), else they are refused as an unknown pay type by design.

---

## A. Confirm receipt (F-03, FE-41)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA4-001 | [gap] Confirm by scanning the QR | Order assigned to a courier, In the way (AD8-014). My orders → the order → "Confirm receipt" → Scan → point at the QR on the printed sheet (AD8-019). **Check today:** `POST /api/client/orders/{id}/confirm_receipt` `{code}`. | "Receipt confirmed"; status Delivered; "Received at …" shown; the button disappears. | ☐ |
| CA4-002 | [gap] Confirm by typing the code | Same, choose "Type the code", enter it with extra spaces / lower case. | Accepted (spaces and case ignored). | ☐ |
| CA4-003 | [gap] Wrong code | Type a wrong code. | Error under the field "The receipt code is not correct"; status unchanged. | ☐ |
| CA4-004 | [gap] Not confirmable | Order Preparing (or without a courier). **Check today:** the order has `can_confirm_receipt: false`; confirming answers 422 `errors.order` "This order cannot be confirmed now". | No "Confirm receipt" button. | ☐ |
| CA4-005 | [gap] Second confirm changes nothing | Confirm an already confirmed order (API). | 200 with the order; nothing changes. | ☐ |
| CA4-006 | [gap] Courier shown | Open an order with a courier. **Check today:** `delivery_agent {name, phone_code, phone}`. | Courier name and a call button; the code itself is never shown to the client. | ☐ |
| CA4-007 | [gap] Another client's order | Client2 confirms client1's order (API). | 404. | ☐ |
| CA4-008 | [built] Timeline after confirmation | Open the confirmed order's timeline. | Every passed step done, Delivered done. | ☐ |

## B. Tabby (F-06, FE-44)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA4-009 | [gap] Tabby offered only with keys | Checkout → payment methods, server without Tabby keys; then with sandbox keys. **Check today:** checkout with `pay_type: tabby` → 422 `errors.pay_type` without keys. | Hidden (or refused) without keys; offered with them. | ☐ |
| CA4-010 | [gap] Pay with Tabby | Checkout with Tabby → the Tabby page opens in the app → approve (sandbox) → back on the success page. **Check today:** `POST /api/client/orders/{id}/tabby` → `{payment_id, payment_url}`; then `…/tabby/confirm`. | "Paid successfully"; the orders of the checkout are paid. | ☐ |
| CA4-011 | [gap] Tabby declines | Use Tabby's sandbox "rejected" buyer. | "Tabby could not approve this purchase, please choose another payment method"; another method can be chosen. | ☐ |
| CA4-012 | [gap] Confirm too early | Return to the app before Tabby confirms. | "The payment is not completed yet" — retry; no double charge. | ☐ |
| CA4-013 | [gap] Cancel on Tabby's page | Cancel on Tabby's page. | Nothing paid; the order stays unpaid; a new attempt is possible. | ☐ |
| CA4-014 | [gap] Refund goes back to Tabby | Cancel a paid Tabby order. | No wallet credit; the refund is sent to Tabby (staff see it in the refunds). | ☐ |

## C. Tamara (F-07, FE-45)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA4-015 | [gap] Tamara offered only with keys | As CA4-009 with Tamara. | Hidden / refused without `Tamara__ApiToken`. | ☐ |
| CA4-016 | [gap] Pay with Tamara | Checkout with Tamara → Tamara page → approve → success page → confirm. **Check today:** `POST /api/client/orders/{id}/tamara`, `…/tamara/confirm`. | "Paid successfully"; orders paid (Ewan authorises then captures with Tamara). | ☐ |
| CA4-017 | [gap] Tamara declines | Ineligible sandbox buyer / basket. | "Tamara could not approve this purchase, please choose another payment method". | ☐ |
| CA4-018 | [gap] Refund goes back to Tamara | Cancel a paid Tamara order. | No wallet credit; refunded through Tamara. | ☐ |

## D. My withdrawal requests (F-05, FE-43)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA4-019 | [gap] List my requests | Wallet → "My withdrawal requests". **Check today:** `GET /api/client/withdrawals`. | Own requests only, newest first, 10 a page: amount, status, reason when rejected. | ☐ |
| CA4-020 | [gap] Decision notification | Staff accept / reject a request (AD8-042). | Notification "accepted" / "rejected: <reason>" in the app's language; tapping it opens the list. Today the notification arrives (built) but opens the notifications tab. | ☐ |

## E. Targeted coupons (F-08, FE-46)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA4-021 | [built] Coupons list shows my coupons only | Staff target a coupon at client1 (AD8-043). Sign in as client1 → Coupons; then as client2; then as a guest. | client1 sees it; client2 and the guest do not. Everyone's coupons show for all. | ☐ |
| CA4-022 | [built] Segment coupon | Coupon for "New customers": a client with no delivered order vs. one with a finished order. | Only the new customer sees it. | ☐ |
| CA4-023 | [built] Redeem refused outside the audience | client2 enters client1's coupon code in the cart. | "This coupon is not available to you"; at checkout too. | ☐ |
| CA4-024 | [built] Redeem inside the audience | client1 applies it in the cart and checks out. | Discount applied. | ☐ |
| CA4-025 | [partial] Coupon notification | Target client1 with an active coupon. | A notification "A coupon for you — Use the code … for a discount on your next order" arrives (ar/en). Tapping it should open Coupons; **actual:** it does not route (FE-46). | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA4-026 | [gap] Courier → client → store | Confirm receipt (CA4-001). | The store gets "the client … confirmed receiving the order …" (PP3-005); the order leaves the courier's sheet (AD8-021). | ☐ |
| CA4-027 | [gap] Instalment order in the store portal | Pay with Tabby/Tamara, open the order in the provider portal. | Payment shows Tabby / Tamara, paid. | ☐ |

## Known limitations (report, don't pass)

- **FE-41, FE-43, FE-44, FE-45, FE-46** — app screens not built (FE-47): `[gap]` cases fail in the app today; not new
  findings.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| POST /api/client/orders/{id}/confirm_receipt | F-03 | CA4-001…005, CA4-007 | GAP (FE-41) |
| Client order resource: delivery_agent, can_confirm_receipt, receipt_confirmed_at, timeline | F-03 | CA4-004, CA4-006, CA4-008 | PARTIAL (timeline COVERED; fields unused, FE-41) |
| POST /api/client/orders/{id}/tabby, /tabby/confirm; POST /api/webhooks/tabby | F-06 | CA4-009…014 | GAP (FE-44) |
| POST /api/client/orders/{id}/tamara, /tamara/confirm; POST /api/webhooks/tamara | F-07 | CA4-015…018 | GAP (FE-45) |
| GET /api/client/withdrawals; withdrawal decision notice | F-05 | CA4-019, CA4-020 | GAP (FE-43) |
| GET /api/client/coupons (audience filter) | F-08 | CA4-021, CA4-022 | COVERED |
| POST /api/client/check_coupon, checkout (not_eligible) | F-08 | CA4-023, CA4-024 | COVERED |
| Coupon notification (`notify_type: coupon`) | F-08 | CA4-025 | PARTIAL (FE-46) |
