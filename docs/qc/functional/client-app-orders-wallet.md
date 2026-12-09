# Functional Tests — Client App: Orders, Returns, Ratings, Notifications, Wallet

## Story objective

After checkout the shopper follows orders (status tabs, details and timeline, invoice), cancels a pending order with a
reason, pays an unpaid card order, repeats an order, requests a return, rates delivered products and reads their reviews,
reads/deletes notifications and receives pushes, and manages the wallet (balance, transactions, Tap top-up, withdrawal request).

**Screens and routes:** My Orders `/profile/my_orders` · Order details `/profile/my_orders/single_order` · Return
`/profile/my_orders/single_order/return_order` · Add review `/product_details/create_rate` · My Reviews `/profile/my_reviews` ·
Notifications tab (bottom bar index 3) / `/notification` · My Wallet `/profile/wallet` · All transactions `/wallet/all_transactions` ·
Transfer (withdraw) `/profile/wallet/withdraw_wallet` · Success page `/successfly_age`.

**Stories covered:** S-044 (client orders; FE-20), S-043 (`is_payment`; FE-19), S-041 (reorder), S-047 (returns; FE-23),
S-048 (ratings; FE-24), S-051 (notifications; FE-27), S-049 (wallets; FE-25), S-050 (withdrawal decision, admin side).

> Run every row **through the app UI**. Tags: `[built]` testable now · `[partial]` works but not as intended, or blocked
> (actual behaviour + finding) · `[gap]` not built / no UI. Mark ✅/❌ in Result. Setup: `client-app-account.md` §0
> (base URL, Play-enabled emulator, Tap sandbox check, FCM for pushes). Accounts: clients `client1@ewan.test` … (+966
> `510100000` …), provider portal `provider1@ewan.test` …, Admin `superadmin@ewan.test` / `accountant@ewan.test`; demo
> password (see README). Seed data has orders in every status (pending, preparing, exit_from_the_store, in_the_way,
> delivered, finished, client_cancel, provider_reject, provider_cancel) and pay types cash/card/wallet: use Admin > Orders
> (filter by client) to find a client owning the status a case needs, or create one with a fresh checkout (CA2-104).

## A. My Orders list

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-001 | [built] Orders list loads | Log in as a client with orders → Profile → My Orders | Cards "order #id" with store, status label, items preview (up to 5 thumbnails), total, **Details**; newest first (orders of the same checkout: higher id first) | ☐ |
| CA3-002 | [built] Status tabs from the server | Look at the tab row | "All Orders" + one tab per status the server lists (labels in the app language) | ☐ |
| CA3-003 | [built] Filter by status tab | Tap the Pending tab, then Delivered, then All Orders | Only orders of that status; All restores the full list | ☐ |
| CA3-004 | [built] Empty orders | New client → My Orders | "You don't have any orders now!" / "Your orders will show here" with **Back To Home** | ☐ |
| CA3-005 | [built] Empty tab | Tap a status tab with no orders | Empty state, no error | ☐ |
| CA3-006 | [partial] More than one page | Client with more than 15 orders (create with Repeat Order + cash checkouts) → scroll to the bottom of All Orders | **Intended:** older orders load. **Actual (F108):** only the newest 15 are ever shown (server sends no next link; the app reads a misspelt `linkss`). Record | ☐ |
| CA3-007 | [built] Buttons per status on the card | Compare cards: pending → **Cancel Order**; delivered / finished / client_cancel / provider_cancel (no return) → **Repeat Order**; returned → "Returns" label with return status | Buttons match the status | ☐ |
| CA3-008 | [partial] Repeat Order on a store-rejected order | Find an order with status provider_reject | **Intended:** Repeat Order shown like for other closed orders. **Actual (F110):** the app checks the misspelt status `provider_rejected`, so the button is missing. Record | ☐ |

## B. Order details, timeline, invoice

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-010 | [built] Details page | Tap **Details** on a pending cash order | "Thanks For Shopping! We're <status> your order", status timeline button, Address Details, Payment (pay type + paid/not paid label), items with price and Qty, bill (Sub-Total, Vat, Voucher, Shipping, Total) | ☐ |
| CA3-011 | [built] Timeline | Tap the status/timeline button | Steps with done ticks up to the current status (pending → preparing → exit from the store → in the way → delivered → finished) | ☐ |
| CA3-012 | [built] Provider status change reflected | Provider portal (provider1) > Orders → move the client's pending order to **preparing** → app: pull to refresh order details | Status label and timeline show preparing; Cancel Order disappears (only pending can be cancelled) | ☐ |
| CA3-013 | [built] Order with coupon | Open an order placed with `QAVALID10` | Voucher line shows the discount; totals match Confirmation | ☐ |
| CA3-014 | [built] Order of a deleted address | Open an order whose address was deleted (CA1-101) | Address details still shown from the order snapshot | ☐ |
| CA3-015 | [partial] Multi-store order details (FE-20) | Open one store's order of a multi-store checkout | Shows only that store's order (not the whole checkout). Blocked until a multi-store checkout can be made (F100) — otherwise use a seeded one if any | ☐ |

## C. Cancel with reason (FE-20)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-020 | [built] Reasons sheet | Pending order → **Cancel Order** | Sheet "Why did you reject the order" lists reject reasons from Admin (radio), "Add another reason" text box, **Confirm** | ☐ |
| CA3-021 | [built] Confirm without choosing a reason | Tap Confirm with no radio selected (text box empty or filled) | Info toast "Add a reason for rejection"; nothing sent | ☐ |
| CA3-022 | [built] Cancel a cash order | Choose a reason (+ optional text `Changed my mind`) → Confirm | Green toast; card/details show the client-cancel status; Cancel button gone; Repeat Order appears; wallet unchanged | ☐ |
| CA3-023 | [built] Cancel a wallet-paid order refunds | client8 places a wallet order (CA2-108) → cancel it | Order cancelled; My Wallet balance back up by the order's paid amount; a refund/deposit line appears | ☐ |
| CA3-024 | [built] Cancel an unpaid card order — no refund (FE-20) | Card order left unpaid (CA2-112) → cancel | Order cancelled; wallet balance **unchanged** (nothing was captured) | ☐ |
| CA3-025 | [built] Cancel a paid card order refunds to wallet | Card order paid in Tap sandbox (CA2-111) → cancel | Wallet credited with the paid amount, once | ☐ |
| CA3-026 | [built] Second cancel refused | Device A and B (same account) both on the same pending order's details → cancel on A → then Confirm a cancel on B | B gets the not-found error toast; wallet credited only once | ☐ |
| CA3-027 | [built] Cancel race with the store (FE-20) | Open the cancel sheet in the app → Provider portal accepts (preparing) the order → app: Confirm | Error toast (not found — the order is no longer pending); status preparing after refresh | ☐ |
| CA3-028 | [built] Stock returned on cancel | Note the variant's stock in Provider portal → cancel a pending order of 2 units → Provider portal | Stock +2 | ☐ |
| CA3-029 | [built] Coupon use not given back | Cancel an order placed with `QAPERUSER` → try `QAPERUSER` again in a new checkout | Still refused for the per-user limit (coupon use is not returned on cancel — Laravel parity, FE-20) | ☐ |
| CA3-030 | [built] Reasons follow language | Switch to Arabic → open the cancel sheet | Reason names in Arabic | ☐ |
| CA3-031 | [partial] Cancel one store of a multi-store checkout (FE-20) | Cancel one of the orders created by a two-store checkout | **Intended:** only that order cancelled and refunded; the other store's order stays pending. **Blocked (F100).** Record | ☐ |

## D. Pay an unpaid card order

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-035 | [built] Pay Order button visibility | Compare: pending + card + not paid; pending + cash; preparing + card + not paid; pending + card + paid | **Pay Order** only on the first (pending, card, not paid) | ☐ |
| CA3-036 | [built] Pay Order in Tap sandbox | Payment mode `"sandbox"` → unpaid card order → Pay Order → pay with a sandbox test card | Success toast; payment label becomes paid; Admin > Orders shows the order paid | ☐ |
| CA3-037 | [built] Pay Order cancelled | Pay Order → close the Tap sheet | Order stays not paid; Pay Order still shown | ☐ |
| CA3-038 | [built] Only this order marked paid (FE-19) | Client with two unpaid card orders → pay one via Pay Order | Only that order becomes paid | ☐ |

## E. Repeat Order

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-040 | [built] Repeat a delivered order | Delivered order → **Repeat Order** | Cart opens with the order's lines (one line per variant); previous cart replaced | ☐ |
| CA3-041 | [built] Repeat when an item is out of stock | Provider portal sets one item's stock to 0 → Repeat Order | Cart shows that line with the availability warning, or omits it; no crash. Record which | ☐ |

## F. Returns (S-047, FE-23)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-045 | [built] Return button only after delivery | Open order details for pending, preparing, in_the_way, delivered and finished orders | **Return Products** is shown only on **finished** orders with no earlier return | ☐ |
| CA3-046 | [partial] Delivered order return (FE-23) | Open a delivered (not finished) order | **Intended (FE-23):** returns are allowed once delivered or finished. **Actual (F109):** the app shows Return Products only for finished, so delivered orders cannot be returned from the app. Record | ☐ |
| CA3-047 | [built] Return form | Finished order → Return Products | Each item with a checkbox and qty stepper; photo picker; reason box "tell us why you want to return the product...."; "How was your experience?" emojis; **Send Request** | ☐ |
| CA3-048 | [built] Return happy path | Tick one item, qty 1, add 1 photo (JPG), reason `Wrong size`, emoji 2 → Send Request | Green toast; back on order details with the return status shown on the item/card ("Returns" + status pending) | ☐ |
| CA3-049 | [built] No item selected | Untick all → Send Request | Info toast "You must select the products you want to return" | ☐ |
| CA3-050 | [built] Reason empty | Tick an item, add a photo, leave reason blank (or spaces) → Send | Inline/info "The reason for the return must be written" | ☐ |
| CA3-051 | [built] Photo required (app) | Item + reason, no photo → Send | Info toast "The images field is required" | ☐ |
| CA3-052 | [built] Quantity bounds | Item bought ×3: tap + four times; tap − below 1 | Stops at 3 (purchased qty) and at 1 | ☐ |
| CA3-053 | [built] Reason length boundary | Reason of 251 characters → Send | Red toast: may not be greater than 250 characters; 250 accepted | ☐ |
| CA3-054 | [built] Unsupported photo type | Attach a WEBP/HEIC photo → Send | Red toast that images must be jpeg/png/jpg/gif | ☐ |
| CA3-055 | [built] Second return on the same order | After CA3-048 reopen the order | Return Products no longer shown; Repeat Order hidden on the list card | ☐ |
| CA3-056 | [gap] Provider accepts the return → wallet refund | Look for a return decision in Provider portal | **Intended (FE-23):** accepting a line refunds the client's wallet from money actually captured (unpaid card → nothing). **Actual (F130):** the provider web portal has no return-decision screen (only the provider mobile app calls it). Fallback API check: as provider1 `POST /api/provider/change_return_status/{item_id}` accept → client wallet credited for a paid order, not for an unpaid card order. Mark gap | ☐ |

## G. Rate a product and My Reviews (S-048, FE-24)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-060 | [built] Rate link visibility | Order details of a finished order without returns vs a delivered order vs a finished order with a return | **Rate** (star) on each item only for finished orders without returns | ☐ |
| CA3-061 | [built] Rate happy path | Finished order → item **Rate** → 4 stars, comment `Good quality`, emoji 4, 2 photos → **Send feedback** | Success page "Thank you for your review!" with Continue Shopping; back on the order the item shows `4` instead of "Rate" | ☐ |
| CA3-062 | [built] Rate without photos and comment | Another item → 5 stars only → Send feedback | Success (photos and comment optional) | ☐ |
| CA3-063 | [partial] Submit without touching the stars | Open Add review → Send feedback immediately | **Actual (F126):** the app sends rate 0; server answers a red toast that the rate must be at least 1. Record | ☐ |
| CA3-064 | [built] Comment length | Comment `a` (1 char) → Send; then 251 characters | Red toast "between 2 and 250 characters" in both cases; 2 and 250 accepted | ☐ |
| CA3-065 | [gap] Re-rate replaces (FE-24) | Tap the rated item (shows `4`) | **Intended (FE-24):** rating the same product of the same order again replaces the earlier one (same id, images replaced). **Actual (F111):** the app ignores taps once rated. Fallback API check: POST `client/rates` again for the same order+item → same rate id, old images replaced. Mark gap | ☐ |
| CA3-066 | [gap] Half stars (FE-24) | Try to give 4.5 stars | **Intended:** half stars count in the product average. **Actual (F111):** the star bar has half ratings disabled. Mark gap | ☐ |
| CA3-067 | [built] My Reviews list | Profile → My Reviews | Your reviews with product name, image, stars, comment | ☐ |
| CA3-068 | [built] My Reviews empty | New client → My Reviews | "You don't review any product yet!" / "your reviews will show here" | ☐ |
| CA3-069 | [built] Review visible to Admin | After CA3-061 → Admin > Rates | The review listed (client, product, rate 4, comment, emoji, images) | ☐ |
| CA3-070 | [built] Admin deletes the review | Admin > Rates → delete it → app: My Reviews | Review gone (product average recalculated, FE-24) | ☐ |
| CA3-071 | [built] Rating someone else's order refused | (API fallback, no UI path) as client1 POST `client/rates` with client2's order id | 422 with `errors.order_id` "selected order id is invalid" (FE-24) | ☐ |

## H. Notifications (S-051, FE-27)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-075 | [built] List | Client with notifications → Notifications tab | Newest first; title, body, time; unread items styled differently | ☐ |
| CA3-076 | [built] New notification on provider status change | Provider portal moves client1's order to in the way → app: Notifications tab (pull to refresh) | A new entry about the status change (in the client's language) | ☐ |
| CA3-077 | [built] Opening the list marks all read | Note unread items → open the list, leave, reopen | First open still shows the old unread styling (FE-27); after reopening all appear read | ☐ |
| CA3-078 | [built] Tap an order notification | Tap an entry linked to an order | Marks it read and opens that order's details | ☐ |
| CA3-079 | [partial] Tap a product notification | Tap an entry whose target is a product page | Opens product details → error page (F100). Record | ☐ |
| CA3-080 | [built] Swipe to delete | Swipe an entry left → tap the delete action | Entry removed; stays removed after refresh | ☐ |
| CA3-081 | [gap] Delete all | Look for "delete all" | **Intended:** clear all notifications (`delete_all_notifications`). **Actual (F112):** no such control in the app. Mark gap | ☐ |
| CA3-082 | [partial] More than 20 notifications | Client with more than 20 → scroll to the bottom | **Actual (F108):** only the first 20 load (app reads `linkss` on page 1). Record | ☐ |
| CA3-083 | [built] Empty list | New client → Notifications | Empty state, no error | ☐ |
| CA3-084 | [built] Push in foreground | FCM configured; app open on Home → Provider portal changes the client's order status | A local notification banner with title/body appears | ☐ |
| CA3-085 | [partial] Push tap | App in background → status change push → tap it | Opens the app on the **Notifications** tab (always, F119 — not the order). Record | ☐ |
| CA3-086 | [partial] Open order auto-refresh | Keep order details open → provider changes its status | **Intended:** the page refreshes itself. **Actual (F119):** the .NET push carries no `notify_type`, so the page does not refresh until pulled. Record | ☐ |
| CA3-087 | [built] Push language | Client language Arabic (Settings) → provider status change | Push text in Arabic | ☐ |

## I. Wallet (S-049, FE-25) and withdrawal (S-050)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-090 | [built] Wallet screen | client8 → Profile → My Wallet | "My Balance" with amount and currency, Recent Tranactions (latest 4), **See all**, **Add Balance**, **withdraw** | ☐ |
| CA3-091 | [built] All transactions | Tap See all | "Transactions" list: deposits, order payments ("order #id"), refunds, withdrawals with amount/date | ☐ |
| CA3-092 | [built] Empty wallet | New client → My Wallet | Balance 0; "Your transactions will show here!" | ☐ |
| CA3-093 | [built] Top-up in Tap sandbox | Payment mode `"sandbox"` → Add Balance → amount `150` → Confirm → pay with a sandbox card | Success page; balance +150; a deposit line; Admin > Users > client8 > transactions shows it (flagged as a card payment for accountant review) | ☐ |
| CA3-094 | [built] Top-up cancelled | Add Balance → 50 → close the Tap sheet | No change; no transaction | ☐ |
| CA3-095 | [partial] Top-up amount out of bounds | Add Balance → `0.5`, then `10001` (default max 10000, setting `max_charge`) | **Intended:** refused before paying. **Actual (F129):** the Tap sheet charges first; the server then refuses ("Minimum charge value is 1" / "Maximun charge value is 10000") and nothing is credited — money taken in sandbox, not in the wallet. The app shows "There is something wrong " (F117). Record | ☐ |
| CA3-096 | [gap] Duplicate transaction id credited once (FE-25) | No UI path (each Tap payment has a new id). API fallback: as client8 send `POST client/charge` twice with the same `transaction_id` | First credits; second answers "something went wrong, please try again" and credits nothing. Mark gap (UI) | ☐ |
| CA3-097 | [built] Withdrawal form | My Wallet → withdraw | "Transfer" screen: Bank Name, Account Number (groups of 4), IBAN, The Amount, **Transfer** | ☐ |
| CA3-098 | [built] Withdrawal happy path | Balance ≥ 100: Bank `QA Bank`, Account `123456789012` (shows `1234 5678 9012`), IBAN `SA0380000000608010167519`, Amount `100` → Transfer → sheet "You will transfer 100 …! Are You Sure?" → Transfer | Success page "Transfer successfully"; **balance unchanged** (money not held until accepted, FE-25); Admin > Withdrawals lists the pending request | ☐ |
| CA3-099 | [built] Amount above balance | Amount = balance + 1 → Transfer | Toast "You can't withdraw amount greater than your balance" (English only — F117); nothing sent | ☐ |
| CA3-100 | [built] Second request while one is pending | After CA3-098 submit another valid request | Red toast "You have another pending withdrawal request, please wait for admin response" | ☐ |
| CA3-101 | [partial] 16-digit account number | Account `1234567890123456` (shows `1234 5678 9012 3456`, 19 characters) | **Actual (F113):** the spaces are sent, server max is 18 → red toast "may not be greater than 18 characters". Record | ☐ |
| CA3-102 | [built] Account number too short | Account `12345678` (8 digits → `1234 5678`, 9 chars) then `1234567` | 9 characters accepted by the server (spaces count); 7 digits (8 chars) → "must be at least 9 characters" | ☐ |
| CA3-103 | [built] IBAN format | IBAN `sa03800000` (lower case/short), then `1234567890123456` | Red toast that the IBAN format is invalid (must start with 2 capital letters then a digit, 15–33 chars) | ☐ |
| CA3-104 | [built] Required fields | Leave all empty → Transfer | Inline required messages | ☐ |
| CA3-105 | [built] Amount boundary | Amount `0` → Transfer; then `1` (with balance ≥ 1, no pending request) | 0 → "must be at least 1"; 1 → success | ☐ |
| CA3-106 | [built] Admin accepts the withdrawal | Admin (superadmin or accountant) > Withdrawals → accept client8's 100 request → app: My Wallet | Balance −100; a withdrawal transaction appears; client gets a notification | ☐ |
| CA3-107 | [built] Admin rejects the withdrawal | New request of 50 → Admin rejects → app | Balance unchanged; request no longer pending (a new one can be made) | ☐ |

## J. Access by account type

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-110 | [built] Guest | As guest look for My Orders, My Reviews, My Wallet in Profile; open Notifications tab | Menus hidden; Notifications shows the Login state | ☐ |
| CA3-111 | [built] Only own orders | client1 opens My Orders | Only client1's orders (compare with Admin > Orders filtered by client1) | ☐ |
| CA3-112 | [built] Accountant sees app activity read-only | After app actions (order, cancel, return, review, withdrawal) log in to Admin as `accountant@ewan.test` | Orders, Returned Orders, Rates, Users, Withdrawals open; accountant can accept/reject the withdrawal but gets "Access denied" on edit/delete actions outside its keys (e.g. deleting a rate) | ☐ |

## K. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-115 | [built] Orders in Arabic | Arabic → My Orders, order details, cancel sheet, return form | Labels Arabic («طلباتي» …), status tabs and status labels Arabic, RTL | ☐ |
| CA3-116 | [built] Wallet and reviews in Arabic | Arabic → My Wallet, Transfer, Add review, My Reviews | Labels Arabic; server refusals Arabic (e.g. «لا يوجد رصيد كافي للسحب»); hard-coded English toasts remain English (F117) | ☐ |
| CA3-117 | [built] Notifications in Arabic | Arabic account → receive a status-change notification | Title/body Arabic | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA3-120 | [built] App order → Provider portal and Admin | Place an order in the app → Provider portal (store) > Orders and Admin > Orders | Same order, items, totals, pay type and paid state in both | ☐ |
| CA3-121 | [built] Provider status → app timeline + notification | Provider portal moves the order pending → preparing → exit from the store → in the way → delivered | Each step: app order details timeline advances; a notification per change; Admin > Orders shows the same status | ☐ |
| CA3-122 | [built] Provider rejects → app | Provider portal rejects a pending order with a reason | App shows the store-rejected status with the reason; for a wallet-paid order record whether the wallet is refunded | ☐ |
| CA3-123 | [built] Client cancel → provider and admin | Cancel in the app (CA3-022) | Provider portal order shows client-cancel with the reason; provider notified; Admin > Orders status client_cancel | ☐ |
| CA3-124 | [built] Return request → Admin Returned Orders | After CA3-048 → Admin > Returned Orders (superadmin and accountant) | Request listed with client, store, items, images, emoji, reason text | ☐ |
| CA3-125 | [built] Review → Admin Rates | See CA3-069/CA3-070 | Listed; delete reflected in app | ☐ |
| CA3-126 | [built] Admin wallet charge → app | Admin > Users > client9 → charge 200 → app: My Wallet | Balance +200 and a deposit line | ☐ |
| CA3-127 | [built] Withdrawal decision → app | See CA3-106/CA3-107 | Balance changes only on accept | ☐ |
| CA3-128 | [built] Admin notification broadcast → app | Admin > Notifications → send to clients (or client1) | Appears in the app list (and as push when FCM is configured) | ☐ |

## Gaps / partials

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| CA3-130 | [gap] Unread count badge | Look for a count on the Notifications tab | **Intended:** unread badge (`unread_notifications_count`). **Actual (F112):** not shown. Mark gap | ☐ |
| CA3-131 | [gap] Single review detail | Look for opening one review | `client/rates/show/{rate_id}` exists in .NET; no app screen calls it. Mark gap | ☐ |

## Known limitations (findings)

| ID | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F108 | Medium | Bug | both | My Orders and Notifications never load page 2: orders send no next link (15 per page) and page 1 of both is read from the misspelt `linkss` (F-2, Laravel parity). | CA3-006, CA3-082 |
| F109 | Medium | Bug | FE | Return Products (and Rate) shown only for `finished` orders; FE-23 allows returns from `delivered`. | CA3-046 |
| F110 | Low | Bug | FE | Repeat Order checks status `provider_rejected`; the server status is `provider_reject` → button missing for store-rejected orders. | CA3-008 |
| F111 | Medium | Missing feature (gap) | FE | Re-rating is impossible (rated items ignore taps) and half stars are disabled, so FE-24's "replace on re-rate" and half-star averaging have no UI. | CA3-065, CA3-066 |
| F112 | Low | Missing feature (gap) | FE | No unread-notifications badge, no delete-all. | CA3-081, CA3-130 |
| F113 | Medium | Bug | FE | Withdrawal account number is sent with display spaces; a 16-digit account becomes 19 chars > server max 18 → refused. | CA3-101 |
| F114 | High | Design-convention (security, E1) | BE | Card `is_payment` and wallet `charge` trust the Tap id without verifying with Tap (flagged for the accountant only). | CA3-036, CA3-093 |
| F117 | Low | Bug | FE | Hard-coded English, untranslated toasts: "You can't withdraw amount greater than your balance", "There is something wrong " (top-up failure). | CA3-095, CA3-099, CA3-116 |
| F119 | Low | Design-convention | both | Push tap always opens the Notifications tab; the .NET push has no `notify_type`, so open order screens do not auto-refresh. | CA3-085, CA3-086 |
| F126 | Low | Bug | FE | Add review can be submitted with 0 stars → late server error. | CA3-063 |
| F129 | Medium | Bug | both | Top-up amount bounds (min 1, max `max_charge`) are checked by the server only after Tap has captured the card → charged but not credited. | CA3-095 |
| F130 | Medium | Missing feature (gap) | FE (provider portal) | No return-decision screen in the provider web portal, so return acceptance/refund (FE-23) has no web UI. | CA3-056 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/client/orders (+ status tabs, paging) | S-044 | CA3-001…008, CA3-111 | PARTIAL (F108) |
| GET /api/client/orders/{id} | S-044 | CA3-010…015 | COVERED |
| POST /api/client/orders/cancel_order/{order_id} | S-044 | CA3-020…031 | COVERED (multi-store PARTIAL — F100) |
| GET /api/client/reject_reasons | S-044 | CA3-020, CA3-030 | COVERED |
| POST /api/client/orders/{id}/is_payment | S-043 | CA3-035…038 | COVERED (F114) |
| POST /api/client/carts/reorder/{order_id} | S-041 | CA3-040, CA3-041 | COVERED |
| POST /api/client/return_orders | S-047 | CA3-045…055 | PARTIAL (F109) |
| POST /api/provider/change_return_status/{item_id} (refund on accept) | S-047 | CA3-056 | GAP (no web UI — F130) |
| POST /api/client/rates | S-048 | CA3-060…066, CA3-071 | PARTIAL (F111, F126) |
| GET /api/client/rate_titles | S-048 | CA3-061 | COVERED |
| GET /api/client/my_rates | S-048 | CA3-067, CA3-068, CA3-070 | COVERED |
| GET /api/client/rates/show/{rate_id} | S-048 | CA3-131 | GAP (no live UI) |
| GET /api/client/notifications | S-051 | CA3-075…077, CA3-082, CA3-083 | PARTIAL (F108) |
| GET /api/client/notifications/{notification} | S-051 | CA3-078, CA3-079 | COVERED |
| DELETE /api/client/notifications/{notification} | S-051 | CA3-080 | COVERED |
| DELETE /api/client/delete_all_notifications | S-051 | CA3-081 | GAP (no live UI — F112) |
| GET /api/client/notifications/unread_notifications_count | S-051 | CA3-130 | GAP (no live UI — F112) |
| FCM push (server → device) | S-051 | CA3-084…087 | PARTIAL (F119) |
| GET /api/client/wallet_transations | S-049 | CA3-090, CA3-092 | COVERED |
| GET /api/client/all_transations | S-049 | CA3-091 | COVERED |
| POST /api/client/charge | S-049 | CA3-093…096 | PARTIAL (F129; duplicate id API-only) |
| POST /api/client/withdrawals | S-049 | CA3-097…105 | PARTIAL (F113) |
| Admin withdrawal accept/reject (dashboard) → app balance | S-050 | CA3-106, CA3-107, CA3-127 | COVERED |
