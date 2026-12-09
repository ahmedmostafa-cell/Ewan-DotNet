# Functional Tests — Admin Orders & Finance: Orders, Returns, Ratings, Withdrawals, Coupons (Vue Admin)

## Story objective

Staff follow the money and the orders from the Vue Admin unified shell: they search and inspect orders (items, progress timeline, amounts, printable invoice / picking list) and delete only orders that hold no money; they read return requests and ratings (and delete abusive ratings); they decide provider/client withdrawal requests; and they run discount coupons that clients see and apply in the mobile app. The accountant role exists for this area: it may read orders, returns, ratings, people and wallets and decide withdrawals, but may not delete or manage coupons.

Screens (branch `feature/ui-unified-shell`, `src/router/index.ts` + `src/layouts/default/Sidebar.vue`):

| Screen | Route | How it is reached |
|---|---|---|
| Orders | `/orders` | Sidebar > Orders > Orders; Home KPIs; global search "See all" (`?match_order_code=`) |
| Order details | `/orders/show/:id` | Order number on any list; client/provider pages; Home ops alerts |
| Returned orders | `/returned-orders` | Sidebar > Orders > Returned orders |
| Return details | `/returned-orders/show/:id` | Eye icon on the returns list |
| Ratings | `/rates` | Sidebar > Orders > Rates |
| Withdrawals | `/withdrawals` | Sidebar > Finance > Withdrawals; Home ops alert "pending withdrawals" |
| Coupons | `/coupons` | Sidebar > Marketing > Coupons |
| Add / edit coupon | `/coupons/form`, `/coupons/form/:id` | "+" next to Coupons; "Add coupon"; pencil; Home quick action "Add coupon" |
| Home operations alerts (EwOpsAlerts) | `/` | Home dashboard card listing pending orders, products waiting for review, pending withdrawals |

Stories: S-046 (dashboard orders), S-044/S-045 (order shapes/timeline), S-047 (returns), S-048 (ratings), S-049 (wallets), S-050 (withdrawals), S-042 (coupons), S-043 (checkout), FE-1. Handoffs: FE-18, FE-19, FE-20, FE-22, FE-23, FE-24, FE-25, FE-26.

Main calls: `GET orders` (`from_date`, `to_date`, `pay_type`, `user_id`, `provider_id`, `status`, `match_order_code`, `page`; 15 a page), `GET orders/{id}`, `DELETE orders/{id}`; `GET return_orders` (`from_date`, `to_date`, `user_id`, `provider_id`, `page`), `GET return_orders/{id}`; `GET rates` (`from_date`, `to_date`, `page`), `DELETE rates/{id}`; `GET withdrawals` (`status`, `page`; 10 a page), `POST change_status/{id}` (`status` accepted|rejected, `rejected_reason`); `GET coupon` (`code`, `start_at`, `end_at`, `page`), `GET coupon/{id}`, `POST coupon[/{id}]`, `DELETE coupon/{id}`.

Seed data: orders in every status (pending, preparing, exit_from_the_store, in_the_way, delivered, finished, client_cancel, provider_reject, provider_cancel), pay types card/cash/wallet; orders of one checkout share a checkout code `CHK-000001`…; returns on finished orders (one pending, one accepted, one rejected line set); ratings; coupons `WELCOME10` (10 %, max 50, already redeemed at checkout), `VIP50` (value 50), `NEW15`, `STYLE20`, `OLD5` (inactive, expired); withdrawals per provider: provider1/provider4 accepted, **provider2 (300.00) and provider5 (600.00) pending**, provider3/provider6 rejected with "IBAN does not match the store owner.".

> **Tags:** `[built]` = run it now · `[partial]` = works but not as intended (finding) · `[gap]` = not built / backend missing (finding).
> **Accounts:** `superadmin@ewan.test`, `admin@ewan.test`, `accountant@ewan.test` (demo password, see README); app/portal: `client1@ewan.test`…, `provider1@ewan.test`….
> **Access-denied page:** a 403 opens `/402`: lock icon, "Error 403", **"You don't have access to this page"** (ar «لا تملك صلاحية لفتح هذه الصفحة»), buttons Back to home / Go back. Buttons are never hidden by role (F501).
> **Refused-delete popup:** the single-row delete shows a "Sorry!" popup for 2 s with the server's `message`; refused order/coupon deletes answer with `messages` instead, so the popup is empty (F502).

---

## A. Orders list `/orders`

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-001 | [built] List opens | Sign in as superadmin; Sidebar > Orders. | Header with "Export to Excel"; status cards All orders / New orders / Preparing / On the way / Completed with counts; filter bar (Client, Provider, Status, Order no., Payment, From date, To date); saved views; table: Order no. (#checkout code or id, items count), Client (→ client page), Provider (→ provider page), Total + currency, Payment (method + paid chip), Order status chip, actions (eye, trash); newest first, 15 a page. | ☐ |
| AD7-002 | [built] Status cards filter and count | Click New orders, Preparing, On the way, Completed. | Each card lists only orders of that exact status; the card number equals the list total. | ☐ |
| AD7-003 | [built] Status dropdown covers every status | Status filter: choose each of Pending, Preparing, Exit from the store, In the way, Delivered, Finished, Provider reject, Provider cancel, Client cancel. | Only orders with that status; seed has at least one of each; chip "Order status: …". | ☐ |
| AD7-004 | [built] Filter by checkout code = match_order_code (FE-22) | Open any seeded multi-store order, note the code shown before the items count (e.g. `CHK-000003`). On the list type it into "Order no." and apply. | Every order of that checkout (one per store) is listed and nothing else; a single-store checkout gives one row. A partial code (`CHK-0000`) returns nothing. | ☐ |
| AD7-005 | [built] Filter by payment type | Payment = Cash, then Card, then Wallet. | Only orders with that pay type; Payment column consistent. | ☐ |
| AD7-006 | [built] Filter by client and by provider | Client = client1; then clear and Provider = provider2; then both. | Only client1's orders; only provider2's orders; both = intersection. Chips show the names. | ☐ |
| AD7-007 | [built] Date range with both dates (FE-22) | From date = 2026-11-01, To date = 2026-11-15. | Only orders created between those Riyadh days inclusive. | ☐ |
| AD7-008 | [partial] Only one date filters nothing (FE-22) | Set only From date = today (clear To date); then only To date = 2026-11-02. | List unchanged (dates apply only when both are given — kept from Laravel). Actual UI: the single date still shows as an active filter chip although nothing is filtered. F518. | ☐ |
| AD7-009 | [built] Remove filter chips / reset | With three filters active, click × on one chip, then "Reset". | × removes that filter only; Reset clears all; list reloads each time. | ☐ |
| AD7-010 | [built] Pagination | No filter, go to page 2 and 3. | 15 rows a page, ordered newest first, no duplicates between pages. | ☐ |
| AD7-011 | [built] Export to Excel | Status = Finished, click Export. | CSV with Order no., Status, Payment status, Payment method, Client, Client phone, Store, City, Items, Products total, Discount, VAT, Shipping, Platform commission, Total, Currency for every finished order (all pages); toast "Exported N rows". | ☐ |
| AD7-012 | [built] Saved view for orders | Set Status = Pending and Payment = Cash, "Save this view" as "Cash new"; reset; click the chip. | Filters restored; the view survives reload; up to the limit shown in "Up to N views". | ☐ |
| AD7-013 | [built] Global search by order code | In the top-bar search type a checkout code `CHK-000005`, then "See all". | Order results open the order page; "See all" opens `/orders?match_order_code=CHK-000005`. | ☐ |
| AD7-014 | [built] Empty result | Filter Client = client30 (banned, may have no orders) + Status = Finished. | Empty state with the filtered description. | ☐ |

## B. Order details `/orders/show/:id`

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-015 | [built] Details page content | Open a seeded "In the way" card-paid order. | Header: back arrow, "Order #id", checkout code · items count, status chip, paid chip; buttons "Print invoice" and "Picking list"; Order progress timeline; Items (product image/name, colour/size, unit price, quantity, line total); Client details (→ client page, phone, address, Get Directions); Provider card (→ provider page); Amounts (items total, discount, after discount, shipping, VAT, order total) + Platform share/commission; Payment (method, paid state). | ☐ |
| AD7-016 | [built] Timeline states | Open orders in Pending, Preparing, In the way and Finished. | Steps marked Done / Current step / Not started consistent with the status; hint "step times are not available". | ☐ |
| AD7-017 | [built] Cancelled / rejected order ends with a stop step | Open a Provider reject, a Provider cancel and a Client cancel order. | The timeline ends with a stop step labelled with the status and, when the API sends one, the reason ("Rejection reason: …" / "Cancellation reason: …"). | ☐ |
| AD7-018 | [built] Print invoice | Click "Print invoice". | Print dialog with "Invoice", "Order #id", printed date, store, client, status, payment, item table with unit price/qty/total, totals, "Thank you for shopping with Ewan."; can be saved as PDF. | ☐ |
| AD7-019 | [built] Picking list | Click "Picking list". | Print dialog "Order picking list" with products, colour, size, qty, "Done" tick boxes, "Total pieces", "Prepared by" / "Checked by", and no prices. | ☐ |
| AD7-020 | [built] Order with a coupon discount | Open an order whose checkout used WELCOME10 (client with a "Discount" amount in Amounts). | Discount row shows the coupon amount (shared between the stores' orders of that checkout — FE-19); total = items − discount + shipping + VAT. | ☐ |
| AD7-021 | [built] Unknown or non-numeric order id | Open `/orders/show/999999`, then `/orders/show/abc`. | Error/not-found state ("Couldn't load the order" or the not-found page); no blank screen. | ☐ |

## C. Delete orders (S-046 decision 3, FE-22)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-022 | [built] Delete an active order returns its stock | Precondition: client1 places a **cash** order in the Flutter app for 2 pieces of a product (status Pending, unpaid). Note that product's Stock on its admin details page. Orders > trash on that order > confirm. | Toast "deleted successfully"; the row disappears and counts update; the product's Stock is back up by 2. | ☐ |
| AD7-023 | [partial] Delete an order that holds money is refused (FE-22) | Orders > Payment = Card (or Wallet), pick a paid order > trash > confirm. | The order stays (reload to confirm). Actual message: an empty "Sorry!" popup — the refusal text ("لم يتم حفظ البيانات رجاء المحاولة مره أخرى") is sent as `messages` and the dialog reads `message`. F502. Expected: the reason, ideally "paid orders cannot be deleted". | ☐ |
| AD7-024 | [partial] Delete an order that has a return or a rating is refused | Pick a Finished order that has a rating (from Rates > Order link) or a return (from Returned orders > order link) > trash > confirm. | Order kept; same empty "Sorry!" popup (F502). | ☐ |
| AD7-025 | [built] Delete a cancelled unpaid order | Pick a Client cancel order paid by cash with no rating/return > trash > confirm. | Deleted; stock is **not** added again (it was returned when cancelled). | ☐ |
| AD7-026 | [built] Bulk delete with partial failures (FE-22) | Tick 3 rows: 1 unpaid pending cash order (created for the test) + 2 card-paid orders; "Delete (3)" > confirm. | Progress "Working: x of 3"; toast "1 deleted, 2 could not be deleted."; the two paid orders remain; counts refresh. All refused → "The selected items could not be deleted." | ☐ |
| AD7-027 | [built] Cancel delete | Trash > Cancel. | Nothing deleted. | ☐ |

## D. Returned orders (S-047, FE-23)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-028 | [built] Returns list | Sidebar > Returned orders. | Header with total; filters Client, Provider, From date, To date; columns Return (#id, date), Order (→ order page, status), Client, Returned items (first item name, count, status summary chips Under review / Accepted / Rejected), Return reason (emoji + text or "The client gave no reason."), Refund amount, eye icon; **no delete action** (FE-23). | ☐ |
| AD7-029 | [built] Filter by client / provider | Client = the client of the seeded pending return; then Provider = its store. | Only that client's / that store's returns; chips; Reset clears. | ☐ |
| AD7-030 | [built] Date range needs both dates | Set From and To around the seeded return dates; then only one of them. | Both → returns whose order falls in the range; one date only → no date filtering. | ☐ |
| AD7-031 | [built] Return details | Eye on a return with photos. | Return #id, reason (emoji + text), photo gallery, returned lines each with product, colour/size, returned qty, refund and its own status chip; amounts: original order total, total after returns (when sent), total refund; buttons to open the original order and print it (invoice / picking list); no accept/reject/delete buttons. | ☐ |
| AD7-032 | [built] Unknown return | Open `/returned-orders/show/999999`. | Error/not-found state. | ☐ |

## E. Ratings `/rates` (S-048, FE-24)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-033 | [built] Ratings list | Sidebar > Rates. | Count "N ratings"; each card: stars "x out of 5 stars", rate title, emoji, review text (or "No comment"), client photos (open in a new tab), links to Client, Product, Provider, Order (with order date); trash icon; newest first, 15 a page. | ☐ |
| AD7-034 | [built] Date filters | From = 2026-11-01 only; then To = 2026-11-10 only; then both 2026-11-01…2026-11-10. | From only → ratings from that day to today; To only → everything up to that day (the screen sends an open start); both → that window; outside → "No ratings in the selected period." | ☐ |
| AD7-035 | [built] Delete a rating updates the product average (FE-24) | Note "Rating: x / 5" on the rated product's admin page (Product link). Delete one of its ratings (trash > "This rating will be deleted for good…" > Delete). Reload the product page. | Toast "deleted successfully"; card removed and count −1; the product's rating average is recalculated (0 when none left); the rating no longer shows in the client app's product reviews. | ☐ |
| AD7-036 | [built] Half-star average | Precondition: two ratings of the same product with 4 and 5 stars (client app). Open the product page. | Average shows 4.5 (half stars count; each rating's own stars still print as integers). | ☐ |

## F. Withdrawals `/withdrawals` (S-050, FE-26)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-037 | [built] List and tabs | Sidebar > Withdrawals. | Hint "Accepting deducts the amount from the requester's wallet…"; tabs All requests / Pending / Accepted / Rejected with counts; columns Request (#id, date), Requester (name, Provider/Client, → their page), Bank (name, branch · city), Account (account no., IBAN), Amount + currency, Status chip (+ rejection reason), actions Accept/Reject on pending rows only; 10 a page. | ☐ |
| AD7-038 | [built] Status filter | Click Pending, Accepted, Rejected. | Pending: provider2 (300.00) and provider5 (600.00) plus new ones; Accepted: provider1/provider4; Rejected: provider3/provider6 each showing "IBAN does not match the store owner.". | ☐ |
| AD7-039 | [built] Accept a request debits the wallet | Note provider2's wallet balance on the provider page. Withdrawals > Pending > Accept on provider2's 300.00 request > dialog shows amount, bank, account > "Accept and deduct". | Toast "Your withdrawal request accepted"; row moves to Accepted; provider2's balance −300.00 with a "Withdrawal" movement. | ☐ |
| AD7-040 | [built] Reject requires a reason of 3–255 characters (FE-26) | Pending > Reject on provider5's request: empty → Reject; "ab" → Reject; 256 chars → Reject; "IBAN name mismatch" → Reject request. | Empty: "Rejection reason is required"; 2 chars / 256 chars: "The reason must be 3 to 255 characters"; valid: toast "Your withdrawal request rejected"; the row moves to Rejected **and shows "IBAN name mismatch"** (now returned after a rejection); balance unchanged. | ☐ |
| AD7-041 | [built] Balance not enough keeps the request pending (FE-26) | As provider1 in the provider portal request a withdrawal of 100. Admin: debit provider1's wallet (Transfer Balance > Withdrawal) until its balance is below 100. Withdrawals > Accept that request. | Red toast "User balance is not enough"; the request stays Pending; balance unchanged. | ☐ |
| AD7-042 | [partial] Two staff accept the same request (FE-26) | Open Withdrawals > Pending in two browsers (superadmin and accountant) showing the same pending request; click Accept + confirm in both. | The first succeeds; the second shows a red toast with the not-found text «لم يتم العثور علي بيانات»; the wallet is debited once. Actual: the second screen does not reload — the row still shows Accept/Reject until a manual refresh (FE-26 asks to reload on 404). F504. | ☐ |
| AD7-043 | [built] Currency printed as stored (FE-26) | Look at the Amount column of seeded/new requests (and, if the database holds migrated Laravel rows, an old one). | New .NET requests show **SAR**; migrated Laravel rows keep **EGP**. | ☐ |
| AD7-044 | [built] Export withdrawals | Pending tab > Export to Excel. | CSV with ID, Date, Requested by, Phone, Type, Amount, Currency, Status, Bank, IBAN, Account no., Rejection reason for every pending request. | ☐ |
| AD7-045 | [gap] Withdrawal details, create, edit, delete | No screen calls `GET withdrawals/{id}`; `POST withdrawals`, `PUT/PATCH/DELETE withdrawals/{id}` answer 500 (never implemented, kept). API-level: `GET /api/dashboard/withdrawals/<id>`. | Show returns the request (unknown id → not found); the others 500. No UI needed beyond the list. F515. | ☐ |

## G. Coupons list `/coupons` (S-042, FE-18)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-046 | [built] Coupons list | Sidebar > Coupons. | "Add coupon"; search by code; filters "Starts on" / "Ends on"; columns Coupon (image, code), Discount ("10%" or "50 SAR", cap), Usage (total limit, per-client limit), Period (start–end in Riyadh time), Status chip (Running / Scheduled / Expired / Inactive), pencil + trash. OLD5 shows Inactive; WELCOME10 Running. | ☐ |
| AD7-047 | [built] Search by code | Search "VIP", then "vip50", then "ZZZ". | "VIP"/"vip50" list VIP50 (partial match); "ZZZ" → "No Search result". | ☐ |
| AD7-048 | [built] Starts on / ends on are exact days | Set "Starts on" = WELCOME10's start date; then "Ends on" = VIP50's end date. | Only coupons starting / ending on exactly that Riyadh day. | ☐ |

## H. Add / edit coupon

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-049 | [built] Create a percentage coupon with an image (FE-18) | "+" next to Coupons. Code "QAPCT20"; image PNG; Type Percentage; 20; Maximum discount 30; Total uses 100; Per client 2; Start = tomorrow 10:00; End = +30 days 23:59; Active on; Save. | Toast "added successfully" (before .NET an image made it fail with 500); list shows QAPCT20 with its image, "20%", Scheduled. Reopen → all values loaded. | ☐ |
| AD7-050 | [built] Create a value coupon | Code "QAVAL25", Type Value, 25, no maximum (field hidden for value), Total 10, Per client 1, valid dates, Save. | Created; Discount "25 SAR". | ☐ |
| AD7-051 | [built] Required fields | Add coupon, Save empty. | Inline errors on code, image, amount, total uses, per-client, start, end; nothing sent. | ☐ |
| AD7-052 | [built] Code rules | Code with a space "QA 1" → error "can't contain spaces"; 256 chars → error; "Generate a random code" → 8 characters without look-alike letters; code "WELCOME10" (existing) → Save. | Inline errors for the first two; duplicate → red toast "The code has already been taken."; nothing created. | ☐ |
| AD7-053 | [built] Percentage boundaries | Percentage 0 → error; 1 ok; 100 ok; 101 → error "The percentage must be between 1 and 100"; 12.5 ok. | Inline messages; boundaries accepted. | ☐ |
| AD7-054 | [built] Value and maximum boundaries | Value 0 → "The amount must be greater than zero"; −5 → same; 0.01 ok. Percentage coupon Maximum discount 0 → error; empty → allowed ("Leave empty for no maximum"). | Inline messages as listed. | ☐ |
| AD7-055 | [built] Usage limits | Total 0 → error; 2.5 → "whole number" error; Per client 5 with Total 3 → "per-client limit must be within the total"; Total 3 / Per client 3 ok. | Inline messages; equal values accepted. | ☐ |
| AD7-056 | [built] Dates | Start = 1 hour ago (new coupon) → error "must be in the future"; End before Start → "End must be after start"; End = Start → same error. | Inline errors; times read as Riyadh time. | ☐ |
| AD7-057 | [built] Edit keeps past start dates | Edit WELCOME10 (start in the past), change Per client to 2; Save. | Saved (past start allowed on edit); list shows the new per-client limit. | ☐ |
| AD7-058 | [built] Deactivate a coupon | Edit QAVAL25, switch Inactive, Save. | Status chip "Inactive"; the coupon no longer applies in the app (integration AD7-079). | ☐ |
| AD7-059 | [built] Replace the coupon image | Edit QAPCT20, pick a new image, Save. | New image shown in the list; the old file is replaced. | ☐ |
| AD7-060 | [partial] Image, total uses and per-client limit forced by the form | Try to create a coupon without an image or without limits. | Actual: blocked by inline "required" errors, although the API accepts them empty (defaults kept — FE-18). F517. | ☐ |

## I. Delete coupon

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-061 | [built] Delete an unused coupon | Trash on QAVAL25 > "Deleting this coupon is permanent…" > Delete. | Toast "deleted successfully"; row removed for good. | ☐ |
| AD7-062 | [partial] Delete a coupon already used at checkout is refused (FE-18) | Trash on WELCOME10 (redeemed in the seed) > Delete. | WELCOME10 stays (reload to confirm). Actual message: empty "Sorry!" popup (refusal sent as `messages`). F502. Expected: the reason. | ☐ |

## J. Home operations alerts (EwOpsAlerts)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-063 | [built] Alerts card for superadmin/admin | Sign in as admin, open Home. | Alerts card with three groups: new orders (count + 3 latest with code, store, total → order page), products waiting for review (count + oldest 3 with age "today / yesterday / N days", "late" marker after the threshold, revisions marked "update" → product page), pending withdrawals (count, oldest first, late count → Withdrawals?status=pending). Clicking a count opens the filtered list. | ☐ |
| AD7-064 | [partial] Accountant on Home is sent to the access-denied page | Sign in as accountant. | Intended: Home shows the orders and withdrawals alerts only. Actual: the products-waiting-for-review alert calls the product list (needs `products.index`), is refused, and the accountant is moved to the access-denied page right after login; "Back to home" repeats it. F500. | ☐ |

## K. Roles & permissions (FE-1)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-065 | [built] Superadmin and admin | As superadmin, then admin: list/open orders, delete an unpaid order, open returns, delete a rating, accept/reject a withdrawal, create/edit/delete a coupon. | All allowed (refusals only for the money rules above). | ☐ |
| AD7-066 | [built] Accountant reads orders | As accountant open `/orders` (type the URL if Home bounced you, AD7-064), filter by client and status, open an order, print the invoice. | List, filters (client/provider lookups are allowed), details and printing all work. | ☐ |
| AD7-067 | [partial] Accountant cannot delete orders | As accountant on Orders click trash on an unpaid order > Delete; then tick 2 rows > "Delete (2)". | Actual: trash, row checkboxes and "Delete (n)" are shown (F501); the confirmed delete lands on the access-denied page; the orders remain (check as admin). Expected: delete controls hidden. | ☐ |
| AD7-068 | [built] Accountant reads returns | As accountant open Returned orders, filter, open a return. | List, filters and details work; no delete exists for any role. | ☐ |
| AD7-069 | [partial] Accountant reads ratings but cannot delete | As accountant open Rates, filter by dates, then click trash on a rating > Delete. | List and filters work. Actual: trash shown (F501); Delete lands on the access-denied page; rating kept. Clicking a Product link also lands on the access-denied page. | ☐ |
| AD7-070 | [built] Accountant decides withdrawals | As accountant: Withdrawals > accept one pending request and reject another with "Wrong IBAN". | Both succeed exactly as for admin (withdrawals.update); the requester's balance is debited on accept. | ☐ |
| AD7-071 | [partial] Accountant cannot open coupons | As accountant open Sidebar > Coupons (menu visible, F501), and `/coupons/form`. | Both land on the access-denied page. Expected: the Coupons menu and "Add coupon" quick action hidden. | ☐ |
| AD7-072 | [gap] Client token on dashboard orders | API-level: `GET /api/dashboard/orders` with client1's app token. | 403 (Laravel answered a client's token with any order — S-046 decision 5). | ☐ |

## L. Language & RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-073 | [built] Arabic layout | Switch to Arabic; open Orders, an order, Withdrawals and the coupon form. | RTL layout; Arabic status chips and tabs; amounts and codes in left-to-right runs; invoice prints in Arabic RTL. | ☐ |
| AD7-074 | [built] Arabic and English API messages | In each language: reject a withdrawal; debit above the balance via withdrawal accept; save a duplicate coupon code. | ar: «تم رفض طلب السحب لديك», «رصيد المستخدم لا يكفي», Arabic validation; en: "Your withdrawal request rejected", "User balance is not enough", English validation. | ☐ |
| AD7-075 | [partial] Failure texts are Arabic in the English panel | In English trigger AD7-042 (second accept) and inspect the refused-delete body of AD7-023 in DevTools. | Actual: the not-found toast «لم يتم العثور علي بيانات» and the delete-refusal text «لم يتم حفظ البيانات رجاء المحاولة مره أخرى» are Arabic in English too (kept from Laravel). F503. | ☐ |

---

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD7-076 | [built] Withdrawal accept → provider wallet | provider3 requests 50 in the provider portal (Wallet > Withdraw). Admin accepts it. provider3 reloads Transactions. | The request appears in the admin Pending tab and Home alerts; after acceptance provider3's balance is −50 with a withdrawal movement; a second pending request was refused in the portal while the first was pending ("You have another pending withdrawal request, please wait for admin response"). | ☐ |
| AD7-077 | [built] Withdrawal accept → client wallet | client2 requests a withdrawal in the Flutter app (Wallet). Admin accepts it. | Client2's app balance drops by the amount; the admin Withdrawals row shows Requester type "Client" and links to the client page. | ☐ |
| AD7-078 | [built] Provider status change → admin timeline | provider1 moves a pending order to Preparing in the provider portal, then to Exit from the store. Admin reloads that order. | Status chip and timeline follow (Preparing / Exit from the store as current step); the order moves between the status cards on the list. | ☐ |
| AD7-079 | [built] Coupon created here → client app vouchers and apply | Create "QAAPP15" (15 %, active, starting in 2 minutes, total 5, per client 1). After the start, open the Flutter app as client3 > Vouchers/Coupons; add products to the cart and apply QAAPP15 at checkout. | QAAPP15 is listed with its image; applying it shows the 15 % discount (capped by the maximum); after one checkout the same client gets "You have exceeded the number of times you used"; a used-up coupon disappears from the vouchers list (FE-18). An Inactive coupon (AD7-058) is refused "not active". | ☐ |
| AD7-080 | [built] Client cancels / returns → admin screens | client1 cancels a pending wallet-paid order in the app; then (on a delivered order) requests a return of one item with a reason and photo. | Admin Orders shows the order as Client cancel with the reason in the timeline; Returned orders lists the return with the photo, reason and "Under review"; client1's wallet shows the refund of the cancelled paid order (FE-20). | ☐ |
| AD7-081 | [built] Rating in the app → admin Rates | client1 rates a delivered product 5 stars with a comment. | It appears first in admin Rates; rating the same product of the same order again replaces it (same card, new stars). | ☐ |

## Gaps / partials

- **No live UI (backend exists):** withdrawal details/create/edit/delete (AD7-045, F515); rates/{id} show (no detail page — list only) → traceability GAP.
- **Retired / excluded (verified on the live branch):** returns delete (old `delete_return_order` call removed — FE-23/AN-1 resolved); order and rating status buttons that posted to `change_status/{id}` are gone (AN-13 resolved); the old `/wallet/transactions` screens (AN-2/3/4) are not routed — excluded.
- **Refusal texts not shown** on order/coupon deletes (F502); concurrent withdrawal accept does not reload (F504); single-date order filter shown as active (F518).
- **Accountant:** bounced from Home by the product alert (F500); delete/coupon controls not hidden (F501).

## Known limitations (findings)

| ID | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F500 | High | Bug | both | Home ops alerts (and the global search) call product endpoints the accountant may not use; the 403 sends the accountant to the access-denied page right after login. | AD7-064 |
| F501 | Medium | Missing feature | FE | Delete (single and bulk), coupon menu/quick action and rating delete are shown to the accountant; refusal only after confirming. | AD7-067, AD7-069, AD7-071 |
| F502 | Medium | Bug | FE | The shared delete dialog shows `response.data.message`, but refused order and coupon deletes (and Laravel's same body) send `messages`; the "Sorry!" popup is empty, so staff cannot tell why the order/coupon was kept. | AD7-023, AD7-024, AD7-062 |
| F503 | Low | Bug | BE | Kept from Laravel: the English translation of `something_went_wrong_please_try_again` is Arabic text, and the not-found message is an Arabic literal in every language. | AD7-075 |
| F504 | Medium | Bug | FE | Withdrawals: on a 404 from `change_status` (request decided by someone else) the screen shows an error toast but keeps the stale row with Accept/Reject; FE-26 asks to reload the list. | AD7-042 |
| F515 | Low | Missing feature | FE | `GET withdrawals/{id}` and `GET rates/{id}` have no screen (lists only). | AD7-045 |
| F517 | Low | Design-convention | FE | Coupon form requires image, total uses and per-client limit that the API allows empty. | AD7-060 |
| F518 | Low | Design-convention | FE | Orders (and Returns) accept a single date and show it as an active filter chip, but the API filters dates only when both are given; the list does not change. | AD7-008 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/orders (status, match_order_code, pay_type, user_id, provider_id, from/to_date, page) | S-046 | AD7-001…014, AD7-063, AD7-066 | PARTIAL (F518) |
| GET /api/dashboard/orders/{order} | S-046 | AD7-015…021, AD7-078 | COVERED |
| DELETE /api/dashboard/orders/{order} (money refusal, stock return, bulk) | S-046 | AD7-022…027, AD7-067 | PARTIAL (F502) |
| GET /api/dashboard/return_orders (user_id, provider_id, dates, page) | S-047 | AD7-028…030, AD7-068 | COVERED |
| GET /api/dashboard/return_orders/{return_order} | S-047 | AD7-031, AD7-032 | COVERED |
| DELETE delete_return_order/{id} (old admin delete) | S-047 | AD7-028 | GAP (removed from UI; no dashboard route — FE-23) |
| GET /api/dashboard/rates (from_date, to_date, page) | S-048 | AD7-033, AD7-034, AD7-069 | COVERED |
| GET /api/dashboard/rates/{rate} | S-048 | — | GAP (no live UI) |
| DELETE /api/dashboard/rates/{rate} (average updated) | S-048 | AD7-035, AD7-069 | COVERED |
| GET /api/dashboard/withdrawals (status, page) | S-050 | AD7-037, AD7-038, AD7-043, AD7-044, AD7-063 | COVERED |
| GET /api/dashboard/withdrawals/{withdrawal} | S-050 | AD7-045 | GAP (no live UI) |
| POST /api/dashboard/change_status/{id} (accept / reject / balance / race) | S-050 | AD7-039…042, AD7-070, AD7-076, AD7-077 | PARTIAL (F504) |
| POST /api/dashboard/withdrawals, PUT/PATCH/DELETE /api/dashboard/withdrawals/{withdrawal} | S-050 | AD7-045 | GAP (500 kept; no UI) |
| GET /api/dashboard/coupon (code, start_at, end_at, page) | S-042 | AD7-046…048 | COVERED |
| GET /api/dashboard/coupon/{coupon} | S-042 | AD7-049, AD7-057 | COVERED |
| POST /api/dashboard/coupon (image, defaults) | S-042 | AD7-049…056, AD7-060 | COVERED |
| PUT/PATCH /api/dashboard/coupon/{coupon} | S-042 | AD7-057…059 | COVERED |
| DELETE /api/dashboard/coupon/{coupon} (used coupon refused) | S-042 | AD7-061, AD7-062 | PARTIAL (F502) |
| GET /api/client/coupons, POST /api/client/check_coupon (app side) | S-042 | AD7-079 | COVERED (integration) |
| GET /api/dashboard/clients_without_pagination, providers_without_pagination (filters) | S-033 | AD7-006, AD7-029 | COVERED |
| GET /api/v2/dashboard/products?needs_verification=1 (Home alerts) | S-037 | AD7-063, AD7-064 | PARTIAL (F500) |
| Dashboard permissions (403 → access-denied page) | FE-1 | AD7-065…072 | PARTIAL (F500, F501) |
