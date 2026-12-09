# Functional Tests — Client App: Catalogue, Search, Favourites, Cart, Coupons, Checkout

## Story objective

The shopper finds products (Home sections, Providers grid and provider store page, Categories → product list with
sub-category tabs, sort and filters, Search), opens a product, adds it to the cart, saves favourites, applies a coupon
and checks out (address → bill → pay by cash, wallet or card through Tap) until the Confirmation screen.

**Screens and routes:** Home tab · Providers tab ("All Providers") · ProviderScreen (pushed without a route name) ·
Categories tab · Products `/products` · Search `/home/search` · Product details `/product_details` (+ `/gallery_images`,
`/size_guide`, `/product_reviews`) · Wishlist `/profile/wishlist` · Cart `/cart` · Shipping `/cart/shipping` · Bill
`/cart/shipping/bill` · Payment `/cart/shipping/bill/payment_method` · Confirmation `…/confirmation` · Gift & Voucher `/profile/voucher`.

**Stories covered:** S-039 (catalogue, search; FE-15), S-040 (favourites; FE-16), S-041 (carts; FE-17), S-042 (coupons; FE-18),
S-043 (checkout; FE-19), S-016/S-017 (city filter), S-048 (review distribution on product pages).

> Run every row **through the app UI**. Tags: `[built]` testable now · `[partial]` works but not as intended, or blocked
> (actual behaviour + finding noted) · `[gap]` not built / not reachable. Mark each row ✅/❌ in Result.
> Setup (base URL, emulator, OTP 1111, Tap sandbox check) is in `client-app-account.md` §0. Accounts: clients
> `client1@ewan.test` … (+966 `510100000` …), demo password (see README); provider portal `provider1@ewan.test` …; Admin `superadmin@ewan.test`.

> **Blocker F100 (High):** this `release` build loads product details from `GET /api/v2/client/products/{id}`, which the
> .NET API does **not** implement (FN-1). Every product tap ends on an error page ("الصفحة غير موجودة" — page not found,
> always in Arabic). Add to cart, colour/size choice, size guide, gallery, related products and the reviews screen are
> therefore unreachable. **Cart workaround while F100 is open:** log in as a client that has a delivered/finished order
> (find one in Admin > Orders) → Profile > My Orders → **Repeat Order** — this replaces the cart with that order's lines.

## A. Home

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-001 | [built] Home sections render | Log in as client1 → Home | Sliders, category rows (only categories that have sub-categories) and product rails render from the server; prices with currency; no error widget | ☐ |
| CA2-002 | [built] Home as guest | As guest open Home | Same sections; favourite hearts reflect this device's guest favourites | ☐ |
| CA2-003 | [built] Category row "See all" | On a category row tap **See all** | Products screen opens for that category with its title | ☐ |
| CA2-004 | [built] Slider opens category or store | Tap a slider linked to a category, then one linked to a store | Category slider → Products for that category; store slider → that provider's store page | ☐ |
| CA2-005 | [built] Default address chip | client7 (has a default address) → look at the Home header address chip; tap it with no address as a new client | Shows the default address; new client → "Tap to get your location" opens Add address | ☐ |
| CA2-006 | [built] Pull to refresh / offline | Turn network off → pull to refresh Home; turn on → retry | "No connection check the quality of the internet" with retry; retry reloads | ☐ |
| CA2-007 | [partial] Product rail tap | Tap any product card on Home | **Intended:** product details. **Actual (F100):** error page (page not found). Record | ☐ |

## B. Providers grid and provider store page

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-010 | [built] All Providers grid | Tap the Providers tab | "All Providers" grid with store image, name, open/closed state; all active stores listed (no paging) | ☐ |
| CA2-011 | [built] Keyword search | Type the first 3 letters of provider1's store name; wait ~1 s | Grid narrows to matching stores (search fires ~0.7 s after you stop typing) | ☐ |
| CA2-012 | [built] Keyword with no match | Type `zzqq` | Empty state, no error | ☐ |
| CA2-013 | [built] City filter | Tap the city selector → "Select your City" lists all cities → pick provider1's city | Only stores in that city remain; combine with a keyword → both applied | ☐ |
| CA2-014 | [built] Open a store | Tap provider1's store | Store page with header and the store's categories → sub-categories → products; products show prices and hearts | ☐ |
| CA2-015 | [built] Store category with no products | In the store open a sub-category without products | "Sorry, there are no products here" | ☐ |
| CA2-016 | [partial] Store header data | Open provider1's store and compare with Provider portal profile | **Known (F128):** the store detail answers `store_name` empty / `user_id` 0 (Laravel parity), so header fields that read them stay blank; and a store category with **no** sub-category crashes the page. Record what shows | ☐ |
| CA2-017 | [built] Closed store | Provider portal: provider2 sets the store **closed** → app: Providers tab, pull to refresh | provider2 shows "Closed" | ☐ |

## C. Categories and product list

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-020 | [built] Categories tab | Tap Categories | Grid of categories ("Ewan Categories") from the server | ☐ |
| CA2-021 | [built] Products with sub-category tabs | Tap a category with sub-categories | Products screen: title, a tab per sub-category, product grid of the first tab | ☐ |
| CA2-022 | [built] Switch sub-category tab | Tap the second tab | Grid reloads with that sub-category's products | ☐ |
| CA2-023 | [built] Category without sub-categories | Open a category without sub-categories | "No sub categories in this category" (or its own products) — no crash | ☐ |
| CA2-024 | [built] Sort | Tap **Sort** → choose each option the server offers (e.g. newest, price low→high, price high→low, most popular) | Order changes accordingly; selected option highlighted; "most popular" lists only products that have been ordered, most ordered first | ☐ |
| CA2-025 | [built] Price filter | **Filter** → price range slider: set 50–150 → **Apply** | Only products priced 50–150 remain; slider max = the category's highest price (10000 if none) | ☐ |
| CA2-026 | [built] Price filter boundaries | Filter with min = max = an exact product price; then 0 – max | Exact price → that product included; 0–max → all products | ☐ |
| CA2-027 | [built] Reset filter | In the filter drawer tap reset/clear → Apply | Price back to 0–max; full list | ☐ |
| CA2-028 | [built] Infinite scroll | Open a category with more than one page of products → scroll to the bottom | Next page appends without duplicates; loader at the bottom while loading | ☐ |
| CA2-029 | [partial] Infinite scroll keeps filters | Apply price 50–150 → scroll to page 2 | **Intended:** page 2 also filtered. **Actual (F107):** page 2+ drops the price/sort filter (server "next" link carries only the page number). Record | ☐ |
| CA2-030 | [gap] Colour / size / feature filters | Open Filter on a category whose products have colours, sizes and features | **Intended (S-039, FE-15 feature-filter fix):** pick colours, sizes, feature values. **Actual (F106):** these sections are commented out; only the price slider exists. Mark gap | ☐ |
| CA2-031 | [built] Empty category | Open a sub-category without products | "Sorry, there are no products here" | ☐ |
| CA2-032 | [built] Only verified, active products listed | Provider portal: provider1 adds a new product (pending verification) → app: open its category | The pending product is **not** listed; after Admin > Products > Pending > Verify it appears | ☐ |

## D. Search

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-035 | [built] Open search | Home → search icon | Search screen "What are you looking for today!", Products / Providers chips, Recent Searches and "Search disovery" (popular) lists | ☐ |
| CA2-036 | [built] Product search | Products chip → type part of a known product name → search | Matching products (grid); "No search results" when nothing matches | ☐ |
| CA2-037 | [built] Provider search | Providers chip → type part of provider1's store name | Matching stores listed by name/image; tapping opens the store page | ☐ |
| CA2-038 | [built] Search history saved | Search `abaya` then `shirt` → leave and reopen Search | Recent Searches shows `shirt`, `abaya` (this device only) | ☐ |
| CA2-039 | [built] Tap a history entry | Tap `abaya` in Recent Searches | Runs that search again | ☐ |
| CA2-040 | [built] Clear history | Tap **clear all** | Recent Searches empty; reopening Search keeps it empty; Popular list unchanged | ☐ |
| CA2-041 | [built] History is private per device (FE-15) | On emulator A search `qa-private-a`; on emulator B (another device) open Search | B does not show `qa-private-a`; clearing on B does not clear A's | ☐ |
| CA2-042 | [built] Search hides unverified / inactive products (FE-15) | Admin: reject or deactivate a product whose description contains a unique word `qadescword` → app: search `qadescword` | No result (only active and verified products are returned, also for description matches) | ☐ |
| CA2-043 | [built] Search pagination | Search a common letter (e.g. `a`) → scroll to the bottom | More results load | ☐ |
| CA2-044 | [built] Camera text search | Tap the camera icon in the search bar → photograph printed text | The recognised text is put into the search box and searched | ☐ |

## E. Product details, reviews distribution (blocked)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-050 | [gap] Product details opens | Tap any product (Home, list, search, wishlist) | **Intended:** images, name, price/offer, colour and size choice, quantity, description, return policy, reviews preview, related "You may also like", Add to cart, heart. **Actual (F100):** error page with "الصفحة غير موجودة" (the app calls `v2/client/products/{id}`, not implemented in .NET). Mark gap — **High** | ☐ |
| CA2-051 | [gap] Variant choice | Product details → Select Color / Select Size | **Intended:** price/stock/images switch to the chosen variant; variants without features open fine (FE-15). Blocked by F100 | ☐ |
| CA2-052 | [gap] Quantity stepper on product page | Product details → + until stock reached | **Intended:** stops at stock with "You have reached the maximum limit for adding this product"; − stops at 1. Blocked by F100 | ☐ |
| CA2-053 | [gap] Add to cart | Product details → Add to cart | **Intended:** popup with Total Cart, **Continue Shopping** / **Checkout**; cart badge +1. Blocked by F100 | ☐ |
| CA2-054 | [gap] Add to cart — different store | Cart holds provider1's item → add provider2's item | **Intended (FE-17):** both lines kept, shipping counted per store. Blocked by F100 | ☐ |
| CA2-055 | [gap] Size guide / gallery / related products | Product details → Size Guide; tap an image; scroll to "You may also like" | **Intended:** size-guide image; zoomable gallery; related products of the same category (none for a product without category, FE-15). Blocked by F100 | ☐ |
| CA2-056 | [gap] Reviews distribution | Product details → Reviews | **Intended (S-048):** average, count, 5…1-star percentage bars, review list with emoji and images; half-star ratings count in the average (FE-24). Blocked by F100. When unblocked also check a review **with images** loads (F118) | ☐ |
| CA2-057 | [gap] Return policy text | Product details → Return Policy | **Intended:** the Return Policy setting (HTML). Blocked by F100 | ☐ |

## F. Favourites

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-060 | [built] Add favourite from list | client2 → a product grid → tap the empty heart | Heart fills; Profile > Wishlist count +1 | ☐ |
| CA2-061 | [built] Remove favourite from list | Tap the filled heart | Heart empties; item leaves Wishlist | ☐ |
| CA2-062 | [built] Wishlist screen | Profile → Wishlist | "Wishlist (N)" with image, name, price, offer price, rating | ☐ |
| CA2-063 | [built] Remove from Wishlist | In Wishlist tap the heart of an item | Item disappears, count decreases | ☐ |
| CA2-064 | [built] Empty wishlist | Remove all | "Your products will show here" with **Go to home** → Home | ☐ |
| CA2-065 | [built] Guest favourites by device | As guest heart 2 products → Profile > Wishlist | Both listed (kept per device) | ☐ |
| CA2-066 | [built] Guest favourites merged at login | Continue CA2-065 → log in as client3 → Wishlist | The 2 guest favourites now belong to client3 | ☐ |
| CA2-067 | [built] Favourite of a product later rejected (FE-16) | client2 favourites product P → Admin rejects/unverifies P → app: Wishlist | P is still listed (the app uses the v1 list); tapping its heart removes it without error | ☐ |
| CA2-068 | [partial] Open product from Wishlist | Tap a wishlist item | Opens product details → error page (F100). Record | ☐ |

## G. Cart

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-070 | [built] Fill cart via Repeat Order (workaround) | Log in as a client with a delivered order (Admin > Orders) → My Orders → **Repeat Order** on it | Cart opens with that order's lines (one line per variant); badge updated | ☐ |
| CA2-071 | [built] Cart content and invoice | Open Cart | "Cart (N)", each line: image, name, size, price, qty stepper, delete; invoice: Sub-Total, Vat (15%), Voucher, Shipping (or "Free" when 0), Total | ☐ |
| CA2-072 | [built] Increase quantity | Tap + on a line (stock ≥ 2) | Qty +1 after a short pause; totals recalculate; badge unchanged (lines, not units) | ☐ |
| CA2-073 | [built] Quantity capped at stock | Tap + until qty = the variant's stock, then + again | Further + does nothing (cap = stock) | ☐ |
| CA2-074 | [built] Decrease quantity to 1 | Tap − down to 1, then − again | Stops at 1 (use delete to remove) | ☐ |
| CA2-075 | [built] Delete a line — cancel/confirm | Delete icon → "You will delete the product! are you sure?" → Cancel; then Delete | Cancel keeps it; Delete removes it, totals and badge update | ☐ |
| CA2-076 | [built] Delete last line → empty cart (FE-17) | Delete the only remaining line | Empty-cart screen "Your shopping cart is empty!" / "Let's do some shopping" (no "Something went wrong"); its button returns to Home | ☐ |
| CA2-077 | [built] Open cart with no cart (FE-17) | New client (register) → open Cart | Empty-cart screen, no error | ☐ |
| CA2-078 | [built] Stock gate | Cart has qty 3 of a variant → Provider portal: set that variant's stock to 1 → app: reopen Cart | The line shows "Quantity of this product is not currently available (Available quantity is 1)"; **Checkout** does not proceed until qty is lowered | ☐ |
| CA2-079 | [built] Repeat Order replaces the cart | Cart has lines → My Orders → Repeat Order on another order | Cart now contains only that order's lines (previous lines replaced) | ☐ |
| CA2-080 | [partial] Multi-store shipping (FE-17) | Build a cart with lines from 2 stores | **Intended:** shipping charged per store. **Blocked (F100):** a second store's item can only be added from product details. Record blocked | ☐ |
| CA2-081 | [partial] Guest checkout requires login | As guest with a cart → Checkout | **Intended:** Login opens; after login the guest cart is merged and the app returns to the cart. **Blocked (F100):** a guest cannot add to cart (Repeat Order needs an account). Record blocked | ☐ |
| CA2-082 | [partial] Free-shipping threshold | Look for "Free express shipping on orders over …" and build a cart above it | **Known (F125):** the threshold shown is not applied at checkout (shipping still charged). Record | ☐ |

## H. Coupons: Gift & Voucher list and apply coupon (S-042, FE-18)

Prepare in Admin > Coupons (superadmin): `QAVALID10` (active, 10 %, dates covering today, max uses 100, per user 5);
`QAINACTIVE` (inactive); `QAEXPIRED` (end date yesterday); `QAUSEDUP` (max uses 1, then use it once in a checkout);
`QAPERUSER` (per-user limit 1). The seed also has a `welcome` coupon.

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-085 | [built] Coupon list | Profile → Gift & Voucher | Cards "Get N% Off …" "With Code: WELCOME" (codes shown upper-case), image when set | ☐ |
| CA2-086 | [built] Copy a code | Tap a coupon card | Toast "Copied successfully"; clipboard has the upper-case code | ☐ |
| CA2-087 | [built] Used-up coupons hidden (FE-18) | After `QAUSEDUP` reached its max uses → reopen Gift & Voucher | `QAUSEDUP` is not listed; `QAVALID10` is | ☐ |
| CA2-088 | [built] List pagination | With more than 6 coupons → scroll | Next page loads (6 per page) | ☐ |
| CA2-089 | [built] Empty list | (Only if no usable coupons) open the list | "Sorry there are no voucher here" | ☐ |
| CA2-090 | [built] Apply a valid coupon | client4 cart → type `qavalid10` (lower case) in "Add a Voucher (Optinal)" → **Apply** | Button turns **Applyed**; Voucher line shows the discount; Total reduced | ☐ |
| CA2-091 | [built] Unknown code | Apply `NOPE123` | Red error under the field (the selected code is invalid); totals unchanged | ☐ |
| CA2-092 | [built] Empty code | Tap Apply with an empty field | Field validation message; nothing sent | ☐ |
| CA2-093 | [partial] Inactive / expired coupon preview | Apply `QAINACTIVE`, then (fresh cart) `QAEXPIRED` | **Intended:** refused at once. **Actual (F120):** the cart preview accepts any existing code (shows Applyed + discount); the refusal comes only at Confirm Payment: "The coupon is not active" / "Ensure coupon start or end date". Record both points | ☐ |
| CA2-094 | [built] Inactive coupon refused at checkout | Continue CA2-093 with `QAINACTIVE` → checkout → Confirm Payment | Red toast "The coupon is not active"; no order created | ☐ |
| CA2-095 | [built] Expired coupon refused at checkout | `QAEXPIRED` → checkout | "Ensure coupon start or end date"; no order | ☐ |
| CA2-096 | [built] Used-up coupon refused | `QAUSEDUP` (already at max) → checkout | "coupon has expired"; no order | ☐ |
| CA2-097 | [built] Per-user limit | client5 completes one checkout with `QAPERUSER` → fills cart again → applies `QAPERUSER` → checkout | Second checkout refused: "You have exceeded the number of times you used"; another client can still use it | ☐ |
| CA2-098 | [partial] Guest applying a coupon | As guest with a cart tap Apply | **Intended:** Login opens; after login the cart reloads. **Blocked (F100):** guests cannot fill a cart. Record blocked | ☐ |
| CA2-099 | [built] Coupon counted once per checkout | Note `QAVALID10` uses in Admin → client6 checks out with it → Admin > Coupons | Uses +1 | ☐ |

## I. Checkout: address, bill, payment, confirmation (S-043, FE-19)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-100 | [built] Checkout opens Shipping Address | client7 (2 addresses) with a cart → **Checkout** | "Shipping Address" lists addresses with the default pre-selected; Add New Address available; shipping re-calculated for the chosen address | ☐ |
| CA2-101 | [built] No address selected | New client with a cart and no address → Checkout → Continue | Toast "Select Your Address"; add one via Add New Address → it becomes selectable | ☐ |
| CA2-102 | [built] Bill screen | Continue | "The Bill": items with Qty, address details, voucher field, notes, invoice; buttons **Cancel the order** and **Continue & Pay** | ☐ |
| CA2-103 | [partial] "Cancel the order" on Bill | Tap Cancel the order → confirm | Sheet "You Will cancel the order! are you sure?"; confirming just goes back to the cart (no order exists yet — F116 wording). Record | ☐ |
| CA2-104 | [built] Pay cash on delivery | Continue & Pay → Payment: **Cash on delivery** (default) → **Confirm Payment** | Confirmation: "Hi, <name> Thank you for your order!", items ordered, total, delivery date, order #id, **Track Your Order**; cart is now empty | ☐ |
| CA2-105 | [built] Track Your Order | On Confirmation tap Track Your Order | Order details opens for that order: status Pending, pay type cash | ☐ |
| CA2-106 | [built] Notes | On Bill type note `Leave at the door` → pay cash | Order details / Provider portal order show the note | ☐ |
| CA2-107 | [partial] One-character note | Note `x` → Confirm Payment | **Actual (F127):** red toast "note must be at least 2 characters" from the server (the app does not check). Record | ☐ |
| CA2-108 | [built] Pay with wallet — enough balance | Admin: top up client8's wallet to 1000 (Users > client8 > charge) → client8 checks out with **My Wallet** | Order created and paid; wallet balance reduced by the order total; a withdrawal line appears in My Wallet | ☐ |
| CA2-109 | [built] Pay with wallet — not enough balance (FE-19) | client9 wallet 0 (or less than total incl. shipping) → My Wallet → Confirm Payment | Red toast "There is not enough balance"; no order; cart kept | ☐ |
| CA2-110 | [built] Wallet just short because of shipping | Set client8's balance = items total but below items + shipping → pay by wallet | "There is not enough balance" (shipping counted); balance unchanged | ☐ |
| CA2-111 | [built] Pay online (Tap sandbox) — success | Confirm payment_mode is `"sandbox"` (Setup) → Pay online → Confirm → Tap sheet shows the order total in SAR → pay with a Tap sandbox test card (3-D Secure) | Confirmation screen; order details show card + paid; Admin/accountant payment list shows the card payment flagged for review | ☐ |
| CA2-112 | [partial] Pay online — cancelled/failed | Pay online → close the Tap sheet or use a declining test card | **Actual (F115):** the app still shows Confirmation; the order exists as card + **not paid** (Pay Order available in order details, CA3). Record | ☐ |
| CA2-113 | [built] Card payment not verified with Tap | (Note only) — any card checkout followed by the app's payment call is marked paid | **Known (F114, E1):** the server trusts the Tap source id without verifying with Tap; each card payment is flagged for the accountant. Record | ☐ |
| CA2-114 | [built] Oversold — last item (FE-19) | Stock of a variant = 1 → client10 on device A and client11 on device B both have it in the cart → both Confirm Payment nearly together | One order succeeds; the other gets "check the quantity of the products"; stock never negative | ☐ |
| CA2-115 | [built] Store closed at checkout | Cart from provider2 → Provider portal: provider2 closes the store → app: Confirm Payment | Red toast that the store is closed/unavailable; no order | ☐ |
| CA2-116 | [built] Empty cart at checkout (FE-19) | Open Payment on device A; on device B (same account) delete all cart lines → A: Confirm Payment | Red toast "cart is empty"; no order | ☐ |
| CA2-117 | [partial] Multi-store checkout (FE-19) | Cart with lines from 2 stores → pay by wallet / card / coupon | **Intended:** Confirmation and the Tap amount show the whole checkout total; wallet charged once for everything; each store gets its own order and notification; coupon counted once and its discount shared. **Blocked (F100).** Record blocked | ☐ |
| CA2-118 | [built] City shipping where the city does not ship (FE-19) | Admin: mark a city as not shipping → client address in that city → checkout | Order placed with shipping 0 (no error) | ☐ |
| CA2-119 | [built] Payment method selection | On Payment tap each option | Only one selected at a time: Pay online / Cash on delivery / My Wallet | ☐ |

## J. Access by account type

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-125 | [built] Guest can browse, search, favourite | As guest use Home, Providers, Categories, Search, hearts | All work without login | ☐ |
| CA2-126 | [built] Guest cart tab | As guest open the Cart | Empty-cart screen (no error); Apply/Checkout gating is covered by CA2-081/098 | ☐ |
| CA2-127 | [built] Logged-in client full flow | client1 | Every action in A–I available | ☐ |

## K. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-130 | [built] Catalogue in Arabic | Switch to Arabic → Home, Categories, Products, Search | Category/product names Arabic; RTL grids and tabs; prices with currency | ☐ |
| CA2-131 | [built] Cart and checkout in Arabic | In Arabic open Cart, Bill, Payment, Confirmation | Labels Arabic («الدفع» etc.), invoice right-aligned | ☐ |
| CA2-132 | [built] Server refusals in Arabic | In Arabic trigger "not enough balance" and an invalid coupon | «لا يوجد رصيد كافي», coupon messages in Arabic | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA2-140 | [built] App order appears in Provider portal | Place cash order (CA2-104) from provider1's items → Provider portal (provider1) > Orders | New pending order with the same items, total, address and note; provider gets a new-order notification | ☐ |
| CA2-141 | [built] App order appears in Admin Orders | Same order → Admin (superadmin and accountant) > Orders | Listed with client, store, pay type cash, total; accountant can open it (read-only) | ☐ |
| CA2-142 | [built] Stock decremented | Note a variant's stock in Provider portal → order 2 units in the app → Provider portal | Stock −2 | ☐ |
| CA2-143 | [built] Wallet order visible to Admin | After CA2-108 → Admin > Users > client8 > wallet transactions | The order debit is listed; balance matches the app | ☐ |
| CA2-144 | [built] Coupon usage visible to Admin | After CA2-099 → Admin > Coupons | Used count increased | ☐ |
| CA2-145 | [built] Admin product verification gates the catalogue | Admin rejects a verified product → app: its category and search | Product disappears from list and search | ☐ |
| CA2-146 | [built] Provider price change reflected | Provider portal: change a listed variant's price → app: refresh the product list and the cart (if present) | New price shown in list and cart totals | ☐ |

## Gaps / partials

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| CA2-150 | [gap] Flash sale / offers | Look for a Flash Sale section or "Remind Me" | **Intended:** flash-sale list and remind-me (`client/flash_sale`, `offer/{id}/products`, `remind_me`). **Actual:** UI commented out in the app; routes not in .NET. Excluded as dead (FN-4/FN-5) | ☐ |
| CA2-151 | [gap] Installment payment | Look for an installment option on Payment | Dead form with no server call (excluded) | ☐ |

## Known limitations (findings)

| ID | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F100 | **High** | Missing feature (gap) | BE | `GET /api/v2/client/products/{id}` (called by the `release` build for product details, FN-1/F-1) is not implemented in .NET → product page never opens; add to cart, variants, size guide, reviews screen and related products unreachable. Fix: add the v2 route returning the v1 `products/{id}` payload. | CA2-007, CA2-050…057, CA2-068, CA2-080, CA2-117 |
| F106 | Medium | Missing feature (gap) | FE | Product-list filter drawer offers only the price slider; colour, size and feature filters are commented out (FE-15's feature-filter fix unreachable). | CA2-030 |
| F107 | Medium | Bug | BE | Page 2+ of a filtered/sorted product list loses the filters: `links.next` carries only `page` (F-17, Laravel parity). | CA2-029 |
| F114 | High | Design-convention (security, escalation E1) | BE | Card payments (`is_payment`) and wallet top-ups trust the Tap source id without server-side verification; recorded and flagged for the accountant only. | CA2-113, CA3 |
| F115 | Low | Bug | FE | A failed/cancelled Tap payment still navigates to Confirmation as if paid. | CA2-112 |
| F116 | Low | Design-convention | FE | Bill screen "Cancel the order" only navigates back (no order exists yet). | CA2-103 |
| F118 | Low | Bug (to verify) | BE | Laravel returned a review's `images` as an object, which made the reviews screen fail (F-3). Verify the .NET shape once F100 is fixed. | CA2-056 |
| F120 | Medium | Design-convention | BE | Cart coupon preview (`check_coupon`) accepts any existing code without active/date/usage checks; refusal only at checkout (S-041 decision 4). | CA2-093…096 |
| F125 | Low | Bug | BE | Free-shipping threshold shown in the cart is not applied at checkout (E-43a). | CA2-082 |
| F127 | Low | Bug | FE | Checkout note: the app allows 1 character, server requires 2–10000 → late error toast. | CA2-107 |
| F128 | Low | Bug | both | Store page: `providers/{id}` answers `user_id` 0 / `store_name` null (F-4) and the app crashes when a store category has no sub-category. | CA2-016 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/client/home | S-039 | CA2-001…007 | COVERED |
| GET /api/client/providers | S-039 | CA2-010…013, CA2-017 | COVERED |
| GET /api/client/all_cities | S-017 | CA2-013 | COVERED |
| GET /api/client/providers/{user} | S-039 | CA2-014, CA2-016 | PARTIAL (F128) |
| GET /api/client/get_categories (and `?provider_id=`) | S-039 | CA2-014, CA2-020 | COVERED |
| GET /api/client/categories/{id} | S-039 | CA2-021…023 | COVERED |
| GET /api/client/category/{category_id}/filter | S-039 | CA2-024…027, CA2-030 | PARTIAL (F106) |
| GET /api/client/category/{id}/products (+ `links.next`) | S-039 | CA2-021…032 | PARTIAL (F107) |
| GET /api/client/products/search | S-039 | CA2-036, CA2-037, CA2-042, CA2-043 | COVERED |
| GET /api/client/get_search_history | S-039 | CA2-038, CA2-041 | COVERED |
| GET /api/client/clear_search_history | S-039 | CA2-040, CA2-041 | COVERED |
| GET /api/v2/client/products/{id} (app) | S-039 | CA2-050…057 | GAP (not in .NET — F100) |
| GET /api/client/products/{id} (v1; exists, app does not call it) | S-039 | — | GAP (no live UI on `release`) |
| GET /api/client/provider/{user}/category/{category}/products | S-039 | — | GAP (no live UI) |
| GET /api/client/provider_categories/{provider_id} | S-039 | — | GAP (no live UI) |
| GET /api/client/rates/{provider_product_detail_id} | S-048 | CA2-056 | GAP (reachable only via product details — F100) |
| POST /api/client/products/{id}/fav | S-040 | CA2-060, CA2-061, CA2-063, CA2-065, CA2-067 | COVERED |
| GET /api/client/favourites | S-040 | CA2-062…066 | COVERED |
| GET /api/v2/client/favourites, POST /api/v2/client/products/{id}/fav | S-040 | — | GAP (no live UI; app uses v1) |
| POST /api/client/carts (`_method=GET` get cart) | S-041 | CA2-071, CA2-076, CA2-077 | COVERED |
| POST /api/client/carts (`_method=POST` add) | S-041 | CA2-053, CA2-054 | GAP (blocked — F100) |
| PUT /api/client/carts/update_count (app: POST + `_method=PUT`) | S-041 | CA2-072…074 | COVERED |
| DELETE /api/client/carts/{item_id} (app: POST + `_method=DELETE`) | S-041 | CA2-075, CA2-076 | COVERED |
| DELETE /api/client/carts (clear) | S-041 | — | GAP (no live UI) |
| GET /api/client/carts (plain GET) | S-041 | — | GAP (app always uses POST + `_method=GET`) |
| POST /api/client/carts/reorder/{order_id} | S-041 | CA2-070, CA2-079 | COVERED |
| POST /api/client/check_coupon | S-042 | CA2-090…093, CA2-098 | PARTIAL (F120) |
| GET /api/client/coupons | S-042 | CA2-085…089 | COVERED |
| POST /api/client/orders (checkout) | S-043 | CA2-100…119 | COVERED (multi-store PARTIAL — blocked by F100) |
| POST /api/client/orders/{id}/is_payment | S-043 | CA2-111, CA2-113 | COVERED (F114) |
| GET /api/client/addresses (shipping step) | S-027 | CA2-100, CA2-101 | COVERED |
| Tap goSell SDK + `payment_mode.json` | S-043 | CA2-111, CA2-112 | COVERED (sandbox only) |
