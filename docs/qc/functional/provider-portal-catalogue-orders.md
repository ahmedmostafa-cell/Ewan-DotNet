# Functional Tests — Provider Portal: Categories, Products & Orders

## Story objective

In the **Vue Provider portal** (`Ewan-Vue-Provider`, branch `feature/ui-unified-shell`) a store owner sees the categories
their store sells in, manages their **own products** (add, edit, delete, images, price, offer price, stock, purchase
limit) which the platform must verify before they go live (Accepted / Pending review / Rejected), and handles the
**orders** placed with their store: accept, reject (with reason), mark on the way / delivered / finished, cancel (with
reason), print an invoice or a picking list, and see returned items on the order.

Screens and routes: `/categories`, `/products` (Accepted), `/products/pending`, `/products/rejected`,
`/products/show/:id` (URL-only: reached from global search and notifications, no button in the lists),
`/products/form` (add), `/products/form/:id` (edit), `/orders`, `/orders/show/:id`.
Account, home, notifications and wallet are in `provider-portal-account.md` (prefix PP1).

Stories covered: S-022 categories, S-034 provider products (catalogue listings), S-035 provider own products,
S-045 provider orders, S-047 returns, S-048 ratings, S-053 (store alerts). FE handoffs: FE-10, FE-11, FE-21, FE-23, FE-24.
Note: FE-10/FE-11 are written for the *Flutter provider app*; this web portal calls the **V2 `own_products`** routes
(list/add/edit) and the **V1** `own_products/{id}` delete and `products/{id}` details — the catalogue-listing routes of FE-10
(`category/{id}/products`, `products` CRUD, `product_detail/{id}`, `products/images/{id}`) are not called by any portal screen.

> **Tags** — `[built]` screen/control exists, run it now · `[partial]` works but not as intended (actual behaviour + finding id) · `[gap]` not built / no UI; intended behaviour written, finding id given.
> **Accounts** — providers `provider1@ewan.test` … `provider6@ewan.test` (+966 `510001000` … `510001005`), clients `client1…client30` (+966 `510100000…`), staff `superadmin` / `admin` / `accountant` — all with **the demo password (see README)**. Sign in to the portal as **provider1** unless a case says otherwise.
> **Seed data** — orders in every status (pending, preparing, exit_from_the_store, in_the_way, delivered, finished, client_cancel, provider_reject, provider_cancel), pay types card / cash / wallet; about 70 % of orders that reached "exit from the store" have a delivery agent; returns exist on some finished orders; the first three owner-products of the catalogue have revisions (two pending, one rejected "Images do not match the description.").
> **Order status transitions the API allows (FE-21):** preparing ← pending · exit_from_the_store ← preparing · in_the_way ← preparing, exit_from_the_store · delivered ← preparing, exit_from_the_store, in_the_way (not when a delivery agent is assigned) · finished ← delivered · provider_reject ← pending · provider_cancel ← pending, preparing, exit_from_the_store, in_the_way. Anything else — including repeating the same step — answers **not found**.
> **Buttons the portal offers:** pending → Accept (→ preparing) / Reject · preparing → Ship (→ in_the_way) / Cancel · in_the_way → Deliver / Cancel · delivered → Finish · every other status → no buttons.

## A. Categories (S-022)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-001 | [built] Categories page | Sidebar > Categories. | Header "My categories" + "My products" button; KPI cards Main categories / Sub-categories with counts; search box; info note; one card per main category (image, "Main · #id", name, other-language name, Products button) listing the sub-categories the store sells in (image, name, #id, deeper children as chips). No add/edit/delete actions. | ☐ |
| PP2-002 | [built] Counts match | Count the cards and the listed sub-categories. | Main = number of cards; Sub = total listed subs; same categories as Profile > Store "Categories". | ☐ |
| PP2-003 | [built] Search main / sub / child, both languages | Type part of a main category name; then of a sub-category; then a deeper child; then the English name while in Arabic UI. | Main match keeps the whole card; sub/child match keeps only the matching subs; "N matches" shown; URL gets `?keyword=`; reload keeps the search. | ☐ |
| PP2-004 | [built] No match | Type `zzzz`. | Empty state "No search result". | ☐ |
| PP2-005 | [built] Products of a category | Click "Products" on a main card, then the chevron of a sub. | Opens Products (Accepted) filtered by that category and its subs (`?categories=[…]`); the category filter shows them selected. | ☐ |
| PP2-006 | [built] Store with no categories / load error | Stop the API and reload; (a store without categories shows the empty state). | Error state with Retry; empty store → "You have no categories yet". | ☐ |
| PP2-007 | [built] Broken images | A category whose image URL fails. | Neutral image-off icon instead of a broken image. | ☐ |

## B. Products lists — Accepted / Pending review / Rejected (S-035)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-010 | [built] Accepted list | Sidebar > Products > Accepted (`/products`). | Header + "Add product"; status tabs Accepted / Pending review / Rejected with counts; filter bar (keyword + Categories tree); Saved views; "Incomplete only" toggle; table: Product (image, name, code · #id, incomplete badge), Price (single or min – max + currency), Offer price (green or —), Stock (sum + "N variants"), Verification status chip, edit and delete actions. | ☐ |
| PP2-011 | [built] Tabs and counts | Click Pending review, then Rejected. | URL `/products/pending`, `/products/rejected`; tab counts equal the total of each list; the active tab is highlighted; sidebar child highlights accordingly. | ☐ |
| PP2-012 | [built] Pending update chip | On Accepted find a product that has a pending revision (seed). | Extra blue chip "Pending update" next to "Accepted". | ☐ |
| PP2-013 | [built] Rejection reason shown | On Rejected look at a rejected product (seed reason "Images do not match the description."). | Red "Rejected" chip and "Rejection reason: Images do not match the description.". | ☐ |
| PP2-014 | [built] Keyword search — own products only (FE-11) | On Accepted search a word that appears in one of provider1's product names; then search a name that exists only in provider2's products. | First: only provider1's matching products. Second: "No search result" — another store's products never appear. | ☐ |
| PP2-015 | [built] Search by exact code | Search the exact code of one product (e.g. from the code column). | That product is listed. | ☐ |
| PP2-016 | [built] Category filter | Open the Categories filter, tick one sub-category → apply. | Only products in that category; URL `?categories=[id]`; clearing the filter restores the list. | ☐ |
| PP2-017 | [built] Pagination | With > 16 products on a tab click page 2. | 16 per page; URL `?page=2`; filters kept. | ☐ |
| PP2-018 | [built] Incomplete only | Toggle "Incomplete only". | Only products missing a name, an image or a price > 0, each with an amber badge listing what is missing; count in the toggle; pagination hidden; hint says it scans up to 160 products (a "capped" hint when more). Toggle off restores. | ☐ |
| PP2-019 | [built] Saved views | Set keyword `QC` + a category → "Save this view", name `QC view` → Save. Clear filters; click the `QC view` chip; reload. | View chip saved (per user and per tab); clicking re-applies the same filters; "These filters are already saved" when re-saving; without filters "Pick at least one filter"; max 8 views; × deletes a view. | ☐ |
| PP2-020 | [built] Hide columns | Columns menu → hide "Offer price"; reload; "Show all columns". | Column hidden and remembered; show-all restores. | ☐ |
| PP2-021 | [built] Delete a product never ordered | Create a throw-away product (PP2-040); on Pending review click its trash → confirm. | Confirm dialog; success toast "deleted"; row disappears; tab count decreases. | ☐ |
| PP2-022 | [built] Delete an ordered product (FE-11) | Delete an Accepted product of provider1 that appears in past orders → confirm. | Success toast; product leaves the list; the order that contains it still opens and shows the line (its listing is kept inactive); the product no longer appears in the client app. | ☐ |
| PP2-023 | [built] Bulk delete | Tick 2 throw-away products → "Delete selected (2)" → confirm. | Progress "1/2…"; toast "2 deleted" (or "1 deleted, 1 failed" with a warning); list and counts refresh. Cancel keeps both. | ☐ |
| PP2-024 | [built] Select all on page | Tick the header checkbox. | All rows on the page selected (indeterminate when some); "Clear selection" unticks. | ☐ |
| PP2-025 | [built] Empty / error states | New QC store (no products) on each tab; then stop the API. | "No products yet" with a hint; API down → error state with Retry. | ☐ |
| PP2-026 | [built] Mobile cards | Resize < 992 px. | Each product as a card with chips, price/offer/stock grid, rejection reason, edit/delete. | ☐ |
| PP2-027 | [gap] Open product details from the list | Look for a "view" action on a list row. | None — only edit and delete (F217). The details page is reachable only via search/notifications. | ☐ |
| PP2-028 | [gap] Export products | Look for Export on the products lists. | Not available (only Orders and Wallet export) — F217. | ☐ |

## C. Product details page (`/products/show/:id`, URL-only)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-030 | [partial] Open from global search | Top-bar search → type one of provider1's product names → click the product result. | **Expected:** that product's details (gallery, price, offer, stock, limit, description, categories, variants table, Edit). **Actual:** the page looks the number up as a *store listing* id, not a product id, so it shows a different product (possibly another store's listing) or the "could not load" state (F214). Compare the name in the header with the one clicked. | ☐ |
| PP2-031 | [partial] Open from a product-verification notification | Bell → "Product verification approved" item. | Same defect as PP2-030 (F214). | ☐ |
| PP2-032 | [built] Details content (when the id matches a listing of provider1) | Open `/products/show/<listing id>` of provider1 (id from Admin > Providers > provider1 > products). | Breadcrumbs; name, code · #product id; "Pending update" chip when a revision waits; gallery with previous/next; tiles Price, Offer price ("no offer" when none), Stock (red "Almost sold out" at the minimum-stock level), Purchase limit; description; categories; variants table (colour, size, price, offer, quantity, limit); "Edit" button for own products. | ☐ |
| PP2-033 | [built] Unknown id | Open `/products/show/99999999`. | Error state "Could not load the product" with Retry. | ☐ |
| PP2-034 | [built] No accept/reject buttons | Look at the header actions on any details page. | No "Accept"/"Reject" buttons appear (dead code calling a non-existent route — F226). | ☐ |

## D. Add own product (S-035)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-040 | [built] Happy path | Products > Add product. Arabic name `منتج اختبار`, English `QC Test Product`, Arabic/English descriptions (≥ 2 chars each), keep the generated code, tick one sub-category, add 2 JPG images, Price `120`, Offer price `99`, Quantity `30`, Purchase limit `5` → Save. | Review panel ticks every row; Save shows "Saving…"; toast "sent for review / saved"; redirected to Pending review where the product appears with price 120, offer 99, stock 30, chip "Pending review". | ☐ |
| PP2-041 | [built] Form layout | Open `/products/form`. | Steps: 1 Basic info (names AR/EN, descriptions AR/EN, Code with "generate" button), 2 Category (tree, searchable, multi), 3 Images (drop zone, first image = "Main"), 4 Price & stock (Price*, Offer price, Quantity*, Purchase limit*), right-side review panel with Cancel/Save. | ☐ |
| PP2-042 | [built] Required fields | Clear the code and Save with everything empty. | Inline required errors on both names, both descriptions, code, category, images, price, quantity, limit; review panel rows marked missing and clickable (scroll to the field). | ☐ |
| PP2-043 | [built] Name / description lengths | Arabic name `م` (1 char); English name 256 chars; description 501 chars; then exactly 2 / 255 / 500. | Out-of-range values show "between 2 and 255" / "between 2 and 500"; the boundaries are accepted. | ☐ |
| PP2-044 | [built] Code rules | Code `ab` (2 chars) → Save; click the generate (↻) button. | "minimum 3 characters"; generate puts a new random 8-character code. | ☐ |
| PP2-045 | [built] Duplicate code | Code = the code of an existing product (any store, e.g. provider2's) → Save. | Error toast "code has already been taken"; nothing created. | ☐ |
| PP2-046 | [built] Numbers: zero / negative / decimal | Price `0`, Quantity `-1`, Limit `abc`; then Price `0.5`, Quantity `1`, Limit `1`. | 0/−1: "must be greater than 0"; text: "must be a number"; 0.5 / 1 / 1 are accepted. | ☐ |
| PP2-047 | [built] Offer price must be below price | Price `100`, Offer `100`; then Offer `150`; then Offer `0`; then empty. | 100/150: "offer must be lower than the price"; 0: "greater than 0"; empty = no offer (allowed). | ☐ |
| PP2-048 | [built] Image types and size | Drop a `.gif`, a `.webp` and a 25 MB JPG; then a 3 MB JPG. | GIF/WEBP not accepted (PNG/JPEG only; inline "PNG or JPG" if forced); 25 MB refused with "larger than 20 MB"; 3 MB accepted (compressed before sending). | ☐ |
| PP2-049 | [built] Remove a new image before saving | Add 3 images, click × on the second, Save. | Only 2 images stored (check the edit form / client app). The first image is labelled "Main". | ☐ |
| PP2-050 | [built] Categories from different main categories refused | Tick one sub-category under main A and one under main B → Save. | Error toast "Make sure that the added categories are in the same main category."; nothing created. | ☐ |
| PP2-051 | [built] Only the store's categories offered | Open the category tree. | Lists only provider1's categories (same as the Categories page). | ☐ |
| PP2-052 | [built] Draft autosave | Type names and a price, leave the page (confirm the unsaved prompt) and come back to Add product. | Draft banner "restore your draft?" → Restore fills the text fields, code, categories and offer (not images); Discard clears it. After a successful save no draft remains. | ☐ |
| PP2-053 | [built] Unsaved-changes guard | Type in a field, click Cancel. | Confirm "unsaved changes"; Cancel stays, OK leaves. | ☐ |
| PP2-054 | [built] Double-click Save | Fill a valid form, double-click Save. | One product created (button disabled while saving). | ☐ |
| PP2-055 | [gap] Variants (colour / size / features) | Look for colour/size/feature rows on Add product, with a clothes category ticked. | Not available — the variants section is commented out; one price/stock row only (F216). | ☐ |

## E. Edit own product (S-035, FE-11)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-060 | [built] Edit form prefilled | On Pending review click edit (pencil) on the product from PP2-040. | Title "Edit product"; names, descriptions, code, category ticks, existing images, price/offer/quantity/limit from the first variant; "Current variants" read-only table. | ☐ |
| PP2-061 | [built] Edit a pending product in place | Change English name to `QC Test Product v2` → Save. | Toast; lands on Pending review; the row shows the new name (no second copy). | ☐ |
| PP2-062 | [built] Edit a rejected product → back to review | On Rejected edit a rejected product (fix a field, e.g. description) → Save. | Toast; product moves from Rejected to Pending review (counts update). | ☐ |
| PP2-063 | [built] Edit a verified product → pending revision (FE-11) | On Accepted edit a product without a pending update: Price 120 → 130 → Save. | Toast "changes submitted for verification"; lands on Pending review, where the change appears as its own row (the revision, price 130); on Accepted the product still shows price 120 (live data unchanged) with the "Pending update" chip; the client app still shows 120. | ☐ |
| PP2-064 | [built] Second edit while a revision is pending | Edit the same verified product again (PP2-063) → change Quantity → Save. | Error toast "This product has pending changes that need to be reviewed first…" (English even in Arabic — F213); nothing changes. | ☐ |
| PP2-065 | [built] Verified product with no tracked change | Open edit on a verified product and Save without changing anything. | Saved directly (no new revision, no "Pending update" chip); you are still sent to the Pending review tab although the product stays on Accepted (F229). | ☐ |
| PP2-066 | [built] Offer price edit (FE-11) | Edit a pending product: Offer price `80` (price 120) → Save; then clear Offer price → Save. | Offer 80 shown in the list (green) — offers now save; after clearing, "—". | ☐ |
| PP2-067 | [built] Change the code (FE-11) | Edit a pending product: code `QCCODE123` → Save. | List shows the new code; for a verified product the new code appears after admin approval. | ☐ |
| PP2-068 | [built] Add images on edit | Edit a pending product, add one more JPG → Save. | The product now has one more image (existing ones kept). | ☐ |
| PP2-069 | [partial] Remove a saved image on edit | Edit a pending product with 2 images, click × on the second saved image → Save; reopen edit. | **Expected:** the removed image is gone. **Actual:** it is back — the picker never reports removed saved images and the API reads no "deleted images" field (F215). | ☐ |
| PP2-070 | [built] Price/quantity required on edit | Clear Price → Save. | Inline "price is required"; nothing sent. | ☐ |
| PP2-071 | [built] Edit with an unknown id | Open `/products/form/99999999`. | Error toast "could not load data"; redirected to `/products`. | ☐ |
| PP2-072 | [partial] Another store's product by URL | As provider1 open `/products/form/<id of a provider2 own product>` (id from provider2's list). | **Expected:** refused. **Actual:** the form loads provider2's product data (load is not limited to the owner — F218); clicking Save → error toast (not found) and nothing changes. | ☐ |
| PP2-073 | [built] Delete a product that has a pending revision | Delete (trash) a verified product with "Pending update". | Toast; the product and its pending revision disappear from all tabs. | ☐ |

## F. Orders list (S-045)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-080 | [built] Orders page | Sidebar > Orders. | Header + Export; status tabs All / Pending / Preparing / On the way / Finished with counts ("15+" when a full page); filter bar (Client, Status, Payment, From date, To date); Saved views; active-filter chips; table: Order no. (#id, item count), Client (avatar, name, #id), Total + currency, Payment (type + Paid/Not paid chip), Status chip, action buttons + view (eye). Newest first, 15 per page. | ☐ |
| PP2-081 | [built] Status tabs | Click each tab. | URL `?status=…`; only orders of that status; "All" removes the status. | ☐ |
| PP2-082 | [built] Status filter — every status | In the Status filter pick each option: pending, preparing, exit from the store, on the way, delivered, finished, rejected by store, cancelled by store, cancelled by client, cancelled (all three), returned. | Each lists matching orders only; "Cancelled" = client_cancel + provider_reject + provider_cancel; "Returned" = orders with a return request. | ☐ |
| PP2-083 | [built] Client filter | Client filter → pick a client from the list (clients who ordered from this store). | Only that client's orders; chip "Client: <name>". | ☐ |
| PP2-084 | [partial] Payment filter | Payment filter → Cash, then Card; look for Wallet. | Cash/Card filter correctly; **Wallet is not offered** although wallet orders exist (F221). | ☐ |
| PP2-085 | [built] Date range | From `<first day of last month>` To `<last day of last month>`. | Only orders created in that range (Riyadh days, inclusive). | ☐ |
| PP2-086 | [built] From date only / To date only | Set only From = today−7; then only To = today−7. | From only: orders from that day up to today. To only: no date narrowing (the API filters only when From is set). | ☐ |
| PP2-087 | [built] From after To | From = today, To = today−10. | Empty list "No search result". | ☐ |
| PP2-088 | [built] Active filter chips | With 3 filters on, click × on one chip; then "Reset". | That filter is removed; Reset clears all. | ☐ |
| PP2-089 | [built] Pager | With > 15 orders click Next, then Previous. | Page 2 / page 1; "Page N"; Next disabled on a short (last) page (no total available — F227). | ☐ |
| PP2-090 | [built] Saved views on orders | Save `Pending cash` (status pending + payment cash); reset; apply it. | Same as PP2-019 for the orders list. | ☐ |
| PP2-091 | [built] Export orders | Filter Status = finished → Export. | Progress "page N…", then `my-orders-<date>.csv` with columns order code, status, payment status, pay type, client, client phone, city, address, items count, subtotal, discount, VAT, shipping, commission, total, currency, returned — only the filtered orders (max 5000 rows; warning when truncated). | ☐ |
| PP2-092 | [built] Empty states | New QC store → Orders; then a filter with no match. | "No orders yet" / "No orders match these filters". | ☐ |
| PP2-093 | [built] Load error | Stop the API, reload Orders. | Error state with Retry. | ☐ |
| PP2-094 | [built] Accept from the list | On a pending order click Accept → confirm. | Dialog shows order no. + current → next status; payment warning when relevant (cash: "collect cash on delivery"; card not paid: "card not paid yet"); Confirm → toast "order #id updated"; row status becomes Preparing; tab counts refresh. | ☐ |
| PP2-095 | [built] Reject from the list needs a reason | On a pending order click Reject; Confirm with empty reason; then `X`; then a 226-character reason; then `Out of stock`. | Empty: "reason is required"; 1 char: "minimum 2"; 226 chars: "maximum 225"; valid → toast; status "Rejected by store". | ☐ |
| PP2-096 | [built] Buttons per status | Look at the action buttons for orders in each status. | pending: Accept + Reject · preparing: Ship + Cancel · in the way: Deliver + Cancel · delivered: Finish · finished / rejected / cancelled: none. | ☐ |
| PP2-097 | [partial] Orders "exit from the store" have no actions | Filter Status = exit from the store. | **Expected (FE-21):** Ship/Deliver/Cancel offered (the API allows in_the_way, delivered, provider_cancel). **Actual:** no buttons (F219). | ☐ |
| PP2-098 | [built] Mobile cards | Resize < 992 px. | Each order as a card with status, client, payment, total and the same action buttons. | ☐ |

## G. Order details & status actions (S-045, FE-21)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-100 | [built] Details layout | Open a delivered order of provider1. | Header: back arrow, "Order #id", item count, status chip, payment chip; action buttons; "Print invoice" and "Picking list"; Timeline; Items (image, name, colour/size, unit price, qty, line total); Notes (if any); Client (avatar, name, #id, e-mail link, phone masked `*******` + last 5 digits, country); Amounts (items total, discount, after discount, shipping, VAT %, total); Platform (commission %, after returns); Payment (type, status, distance). | ☐ |
| PP2-101 | [built] Accept (pending → preparing) | Pending order → Accept → Confirm. | Toast; status chip "Preparing"; buttons become Ship + Cancel. | ☐ |
| PP2-102 | [built] Ship (preparing → on the way) | Preparing order → Ship → Confirm. | Status "On the way"; buttons Deliver + Cancel. | ☐ |
| PP2-103 | [built] Deliver (on the way → delivered), no delivery agent | Pick an on-the-way order without a delivery agent (try several; seed ≈ 30 %) → Deliver → Confirm. | Status "Delivered"; button Finish. | ☐ |
| PP2-104 | [built] Deliver refused when a delivery agent is assigned (FE-21 #3) | On-the-way order that has a delivery agent → Deliver → Confirm. | Error toast (not found); status stays "On the way" (the client confirms delivery). | ☐ |
| PP2-105 | [built] Finish (delivered → finished) | Delivered order → Finish → Confirm. | Status "Finished"; no more buttons; provider wallet balance unchanged (FE-21 #4, see PP1-I06). | ☐ |
| PP2-106 | [built] Reject with reason (pending) | Pending order → Reject → reason `Item unavailable` → Confirm. | Status "Rejected by store"; red note "Rejection reason: Item unavailable"; timeline ends with the rejected marker; no buttons. | ☐ |
| PP2-107 | [built] Cancel requires a reason (provider_cancel, FE-21 #2) | Preparing order → Cancel → Confirm with empty reason; then reason `Customer unreachable`. | Empty: "reason is required". With reason: toast success (Laravel used to fail here); status "Cancelled by store" + reason note. | ☐ |
| PP2-108 | [built] Cancel an on-the-way order | On-the-way order → Cancel → reason `Damaged in transit`. | Status "Cancelled by store". | ☐ |
| PP2-109 | [built] Delivered order cannot be cancelled | Open a delivered order. | Only "Finish" (no Cancel button). | ☐ |
| PP2-110 | [partial] Stale action / double tap (FE-21 #1) | Open the same pending order in two tabs. Accept it in tab 1. In tab 2 (still showing Pending) click Accept → Confirm. | **Expected:** error toast "not found" (the step was already done) and the page refreshes. **Actual:** the portal reads the order back, sees it is already "Preparing" and shows the warning "saved, but the server reported an error" (F220). Repeat with Reject in tab 2 → error toast (not found), status stays Preparing. | ☐ |
| PP2-111 | [built] Dialog cannot be double-submitted | In the confirm dialog double-click Confirm. | One request; buttons disabled while saving; one toast. | ☐ |
| PP2-112 | [built] Cancel the dialog | Open any action dialog → Cancel / Esc. | Dialog closes; nothing changes. | ☐ |
| PP2-113 | [built] Refund on reject of a wallet-paid order (FE-21 #5) | Note the client's wallet balance (client app / Admin); reject a pending **wallet**-paid order of that client. | Client wallet credited with the order total once. Rejecting an **unpaid card** order credits nothing. | ☐ |
| PP2-114 | [built] Another store's order by URL | As provider1 open `/orders/show/<id of a provider2 order>`. | "Page not found" (404) view inside the layout; no data shown. | ☐ |
| PP2-115 | [built] Unknown order / load error | `/orders/show/99999999`; then stop the API and reload an order. | 404 view; API down → error state with Retry. | ☐ |
| PP2-116 | [partial] Timeline | Open a preparing order, then an on-the-way order. | Timeline lists the workflow steps; **only "Pending" is marked done** and the current step may not be highlighted as expected (owner decision pending, F222). Rejected/cancelled orders show the terminal marker with the reason. | ☐ |
| PP2-117 | [built] Print invoice | Click "Print invoice". | Browser print dialog with an invoice: logo, order no., date printed, client, address, payment, items with prices, amounts and total; Arabic UI prints RTL. "Save as PDF" works. | ☐ |
| PP2-118 | [built] Picking list | Click "Picking list". | Print view with items, colour/size, quantities and total pieces, **no prices**. | ☐ |
| PP2-119 | [built] Payment label in English | English UI on a cash order. | Payment shows "Cash" (app label), not a raw key like `api.orders.pay_type.cash`. | ☐ |
| PP2-120 | [gap] Reject/cancel with a predefined reason | Look for a reasons list in the Reject/Cancel dialog. | Free text only; the API's reject-reasons list is not offered (F225). | ☐ |

## H. Returns & ratings (S-047, S-048, FE-23, FE-24)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-130 | [built] Returned items on the order | Orders → Status filter "Returned" → open one. | "Returned" chip in the header; "Returned items" card with each line's product name, × returned quantity, returned price + currency and the return status (Pending / Accepted / Rejected). | ☐ |
| PP2-131 | [built] Commission & "after returns" | Same order, look at Amounts > Platform. | Commission with % and, when a return was accepted, "Total after returns". | ☐ |
| PP2-132 | [gap] Accept / reject a return line | Look for Accept/Reject on returned items. | Not available — no return-decision screen in the portal (F223; API `change_return_status/{item}` exists). | ☐ |
| PP2-133 | [gap] Returns list | Look for a "Returns" menu. | Not available (API `return_orders` exists — F223). | ☐ |
| PP2-134 | [gap] My ratings | Look for a ratings/reviews screen. | Not available (API `my_rates` exists — F224). | ☐ |

## I. Access & other stores' data (no staff roles in this portal)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-140 | [built] Lists show only own data | Signed in as provider1, compare Products and Orders with provider2's (Admin > Providers > provider2). | No provider2 order or product appears in any list, tab count, search or alert. | ☐ |
| PP2-141 | [built] Status change on another store's order | (Covered by PP2-114: the page itself is refused, so no action is reachable.) | Not found. | ☐ |
| PP2-142 | [partial] Another store's product | See PP2-072 (edit form loads) and PP2-030 (details page lookup). | Data of another store can be displayed (F214, F218); saving is refused. | ☐ |
| PP2-143 | [built] Signed out | Sign out; open `/products/form` and `/orders/show/1`. | Login page. | ☐ |

## J. Language & RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-150 | [built] Lists in both languages | Open Products and Orders in Arabic, then English. | Headers, tabs, chips, filters, empty states and toasts translated; table and pager mirror in RTL; product names follow the UI language. | ☐ |
| PP2-151 | [built] Status names | Compare order status chips in both languages. | Every status translated (pending … returned); no raw keys. | ☐ |
| PP2-152 | [built] Product form bilingual fields | Arabic UI on Add product. | Labels "Name (in Arabic)/(in English)"; Arabic text right-aligned, English left; numbers LTR. | ☐ |
| PP2-153 | [built] API messages follow the language | Trigger PP2-050 in Arabic and English. | Arabic message «تأكد من وجود الاقسام المضافه في نفس القسم الرئيسي» / English "Make sure that the added categories are in the same main category.". | ☐ |
| PP2-154 | [built] Print direction | Print an invoice in each language. | Arabic RTL invoice, English LTR. | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| PP2-I01 | [built] Admin approves a new product → client app | Create a product (PP2-040). Admin (superadmin/admin) → Products verification → approve it. | Provider: product moves Pending review → Accepted; bell "Product verification approved". Client app: the product appears in its category and in provider1's store with price 120 / offer 99. | ☐ |
| PP2-I02 | [built] Admin rejects with reason | Admin rejects a pending product with reason `Blurry photos`. | Provider: product on Rejected with "Rejection reason: Blurry photos"; bell notification with the reason; not visible in the client app. | ☐ |
| PP2-I03 | [built] Revision approval → live change | After PP2-063 admin approves the revision. | Provider: "Pending update" chip gone; Accepted shows price 130. Client app shows 130. | ☐ |
| PP2-I04 | [built] Revision rejection keeps live data | After another PP2-063-style edit, admin rejects the revision. | Live product unchanged in portal and client app; the revision shows on Rejected with the reason; a new edit is allowed again. | ☐ |
| PP2-I05 | [built] Accountant cannot approve products | Sign in to Admin as accountant and try to open Products verification. | Refused (Access denied page) — only superadmin/admin approve products. | ☐ |
| PP2-I06 | [built] Client order → provider list | In the Flutter app client1 orders a product of provider1 (cash). | Portal: new row on Orders > Pending; home "New orders" alert; bell notification (opens without an order link — F205). | ☐ |
| PP2-I07 | [built] Accept here → client app timeline | Provider accepts that order (PP2-101). | Client app order status "Preparing" (timeline per F222) and a push/notification to the client. | ☐ |
| PP2-I08 | [built] Reject here → client app | Provider rejects a pending order with reason `Out of stock`. | Client app shows the order rejected with the reason; paid amount refunded to the wallet if captured. | ☐ |
| PP2-I09 | [built] Client cancels → provider sees it | Client cancels a pending order in the app. | Portal: status "Cancelled by client" with the client's reason note; no action buttons; bell notification. | ☐ |
| PP2-I10 | [built] Client confirms delivery when an agent is assigned | For an order with a delivery agent (PP2-104) the client confirms receipt in the app. | Portal shows "Delivered"; Finish becomes available. | ☐ |
| PP2-I11 | [built] Return request → shown on the order | Client requests a return on a delivered order (client app). | Portal order shows "Returned" chip and the returned items (PP2-130); the order is listed under Status "Returned". | ☐ |
| PP2-I12 | [built] Admin views provider's orders | Admin → Providers → provider1 → Orders. | Same orders and statuses as the portal. | ☐ |
| PP2-I13 | [built] Deleted product in client app | After PP2-022 search the product in the client app. | Not found / not listed. | ☐ |
| PP2-I14 | [built] Category assignment by admin | Admin adds a new sub-category to provider1's store categories. | Portal Categories page and product-form tree show it after reload. | ☐ |

## Gaps / partials

- **No live UI (backend exists):** catalogue listings of platform products (`GET products`, `POST/PUT/DELETE products/{id}`, `DELETE product_detail/{id}`, `DELETE products/images/{image}`, `category/{id}/products`, `category/{id}/filter`, `product_categories`, `search`, search history) — FE-10's protected deletes and image 404 cannot be tested from this portal; returns list / decision (`return_orders`, `return_orders/{id}`, `change_return_status`, `delete_return_order`) — F223; ratings (`my_rates`) — F224; reject reasons (`reject_reasons`) — F225; product variants editing — F216.
- **Partial:** product details page keyed wrong (F214); image removal on edit not saved (F215); edit form of another store's product loads (F218); "exit from the store" orders have no buttons (F219); stale accept shows a misleading warning (F220); no Wallet payment filter (F221); timeline only marks pending (F222).
- **Excluded (not live / dead):** product accept/reject buttons on the details page (`products/{id}/update-status`, PN-4) — never rendered; `get_categories_features` (PN-5) — never called; generic attachment upload/delete (`general/attachments`, PN-6) — never fires from the product form; old deals/wholesalers screens (PN-1..PN-3) — not routed.

## Known limitations (findings F214–F227, F229)

| Finding | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F214 | High | Bug | both | `/products/show/:id` is linked (global search, product-verification notifications) with the **product** id but loads `GET products/{id}`, which looks up a **store listing** by id and is not limited to the signed-in store: it shows a different product, another store's listing, or "could not load". | PP2-030, PP2-031, PP1-079, PP1-142 |
| F215 | Medium | Bug | both | Removing an already-saved image on Edit product is not saved: the image picker never emits the removed id and the API has no `deleted_image_ids` field; the image reappears. | PP2-069 |
| F216 | Medium | Missing feature (gap) | FE | No colours / sizes / features variants on the product form (section commented out); only the first variant's price/stock/limit can be set. | PP2-055, PP2-060 |
| F217 | Low | Missing feature (gap) | FE | Products lists have no "view details" action and no export. | PP2-027, PP2-028 |
| F218 | Medium | Design-convention | BE | `GET own_products/{id}` is not limited to the owner (kept from Laravel): the edit form loads another store's product; saving is refused. | PP2-072, PP2-142 |
| F219 | Medium | Bug | FE | Orders in status `exit_from_the_store` show no action buttons, although the API allows on-the-way, delivered and cancel from it (FE-21). | PP2-097 |
| F220 | Low | Bug | FE | A stale/duplicate status change answered "not found" is read back and, when the order already has that status, reported as "saved but the server reported an error" instead of "not found" (the read-back is no longer needed — FE-21 #2). | PP2-110 |
| F221 | Low | Bug | FE | Orders Payment filter lacks "Wallet". | PP2-084 |
| F222 | Low | Design-convention | BE | Order timeline (`order_status`) marks only "pending" as done (owner decision pending, E-45a/FE-21). | PP2-116, PP2-I07 |
| F223 | Medium | Missing feature (gap) | FE | No returns list and no accept/reject of return lines in the portal; returns are read-only on the order (FE-23; the provider reason is never stored). | PP2-132, PP2-133 |
| F224 | Low | Missing feature (gap) | FE | No ratings screen (`my_rates`) in the portal (FE-24). | PP2-134 |
| F225 | Low | Missing feature (gap) | FE | Reject/cancel dialogs use free text only; predefined reject reasons are not offered. | PP2-120 |
| F226 | Low | Design-convention | FE | Dead accept/reject product buttons calling a non-existent route remain in the details page code (never rendered; PN-4). | PP2-034 |
| F227 | Low | Design-convention | BE | Provider orders list returns no total/last page: tab counts show "15+" and the pager is previous/next only. | PP2-080, PP2-089 |
| F229 | Low | Design-convention | FE | After any successful product save the portal always opens "Pending review", even when the product stayed Accepted. | PP2-065 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status (COVERED / PARTIAL / GAP) |
|---|---|---|---|
| GET /api/provider/categories/{category_id?} (categories page, filters, form tree) | S-022 | PP2-001..007, 016, 051, I14 | COVERED |
| GET /api/provider/provider/categories, /provider/categories/{id} | S-022 | — | GAP (no live UI) |
| GET /api/v2/provider/own_products (lists, tabs, counts, incomplete, search) | S-035 | PP2-010..020, 025, 026 | COVERED |
| GET /api/v2/provider/own_products/{id} (edit form, details extras) | S-035 | PP2-060, 071, 072, 032 | PARTIAL (F218) |
| POST /api/v2/provider/own_products (add) | S-035 | PP2-040..054 | COVERED |
| PUT/PATCH /api/v2/provider/own_products/{id} (edit, revision, offer, code, images) | S-035 (FE-11) | PP2-061..070 | PARTIAL (F215) |
| DELETE /api/provider/own_products/{id} (row + bulk delete) | S-035 (FE-11) | PP2-021..024, 073 | COVERED |
| GET /api/provider/own_products (V1 list), POST/PUT V1 | S-035 | — | GAP (no live UI; portal uses V2) |
| GET /api/provider/products/{product} (details page) | S-034 | PP2-030..034 | PARTIAL (F214) |
| GET /api/provider/products, POST /api/provider/products, PUT/PATCH/DELETE /api/provider/products/{product} | S-034 (FE-10) | — | GAP (no live UI) |
| DELETE /api/provider/product_detail/{id} | S-034 (FE-10) | — | GAP (no live UI) |
| DELETE /api/provider/products/images/{image} | S-034 (FE-10) | PP2-069 | GAP (no live UI; F215) |
| GET /api/provider/category/{id}/products, GET /api/provider/category/{id}/filter, GET product_categories | S-034 (FE-10) | — | GAP (no live UI) |
| GET /api/provider/search, get_search_history, clear_search_history | S-034 | — | GAP (no live UI; top-bar search is client-side) |
| Product variants (colours/sizes/features) | S-035 | PP2-055 | GAP (F216) |
| GET /api/provider/orders (list, tabs, filters, export, pager) | S-045 | PP2-080..093, 098 | PARTIAL (F221, F227) |
| GET /api/provider/provider_clients (client filter) | S-045 | PP2-083 | COVERED |
| GET /api/provider/orders/{order} | S-045 | PP2-100, 114..119 | COVERED |
| POST /api/provider/change_status/{order_id} | S-045 (FE-21) | PP2-094..097, 101..113 | PARTIAL (F219, F220) |
| Order timeline (`order_status`) | S-045 | PP2-116 | PARTIAL (F222) |
| Print invoice / picking list | UI | PP2-117, 118, 154 | COVERED |
| POST /api/provider/orders, PUT/PATCH/DELETE /api/provider/orders/{order} (500 by design) | S-045 | — | GAP (no live UI; never called) |
| GET /api/provider/reject_reasons | S-053 (FE-29) | PP2-120 | GAP (F225) |
| Return items on the order (`return_order_items`) | S-047 (FE-23) | PP2-130, 131, I11 | COVERED |
| GET /api/provider/return_orders, GET return_orders/{id}, POST change_return_status/{item_id}, POST delete_return_order/{id} | S-047 (FE-23) | PP2-132, 133 | GAP (F223) |
| GET /api/provider/my_rates | S-048 (FE-24) | PP2-134 | GAP (F224) |
| Product verification (admin) → portal tabs / client app | S-035 | PP2-I01..I05 | COVERED |
| Language / RTL | all | PP2-150..154 | COVERED |
