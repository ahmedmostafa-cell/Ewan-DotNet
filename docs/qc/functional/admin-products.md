# Functional Tests — Admin Products (Vue Admin)

## Story objective

Staff manage the marketplace catalogue from the Vue Admin unified shell: they browse products by verification state, open a product, approve or reject what providers submitted (new products and edits of live products, called "revisions"), add products on a provider's behalf, edit and delete them.

Screens (branch `feature/ui-unified-shell`, `src/router/index.ts` + `src/layouts/default/Sidebar.vue`):

| Screen | Route | How it is reached |
|---|---|---|
| Verified products | `/products/accepted` | Sidebar > Catalog > Products > Verified Products |
| Pending products | `/products/pending` | Sidebar > Products > Pending Products; Home quick action "Review products" |
| Rejected products | `/products/rejected` | Sidebar > Products > Rejected Products |
| All products (legacy v1 list) | `/products` | URL-only: the Products menu entry is a toggle, not a link. Also opened by the top-bar global search "See all" for products |
| Product details + review queue | `/products/show/:id` (`?review=1` = review mode) | Eye icon on any list; "Start review" on Pending |
| Add product | `/products/form` | "+" next to Products in the sidebar; "Add product" on the lists; Home quick action "Add product" |
| Edit product | `/products/form/:id` | Pencil icon on a list; "Edit" on the details page |

Stories: S-036 (dashboard products v1), S-037 (dashboard products v2), S-038 (product verification), FE-1 (permissions). Handoffs: FE-12, FE-13, FE-14.

Main calls: list `GET /api/v2/dashboard/products` (`verification_status`, `keyword`, `category_id`, `provider_id`, `sort=created_at`, `order=desc`, `page`; 16 a page); legacy list `GET /api/dashboard/products`; details `GET /api/dashboard/products/{id}` + `GET /api/v2/dashboard/verification/products/{id}`; verify/reject `POST /api/v2/dashboard/verification/products/{id}/verify|reject`; save `POST /api/v2/dashboard/products[/{id}]` (multipart, `_method=PUT` on edit); delete `DELETE /api/dashboard/products/{id}`; lookups `get_all_category`, `providers_without_pagination`, `category_tree`, `get_categories_features`.

Seed data used below: products are coded `PRD-00001`…; clothing products (categories with colours and sizes) carry variant features stored as plain ids. There are **no pending new products** in the seed: the Pending tab holds **two pending revisions** (codes `PRD-xxxxx-R`, chip "Update to an existing product") and the Rejected tab holds **one rejected revision** with reason "Images do not match the description.". To get a pending **new** product, sign in to the Vue Provider portal as `provider1@ewan.test` and add a product (it lands in Pending).

> **Tags:** `[built]` = screen/control exists, run it now · `[partial]` = works but not as intended (actual behaviour + finding) · `[gap]` = not built / backend missing; the intended case is written and linked to a finding.
> **Accounts:** staff `superadmin@ewan.test`, `admin@ewan.test`, `accountant@ewan.test`, all with the demo password (see README).
> **Access-denied page:** a refused call (HTTP 403) makes the axios interceptor open route `/402`, which shows a lock icon, "Error 403", the title **"You don't have access to this page"** (ar «لا تملك صلاحية لفتح هذه الصفحة»), the text "This page isn't available for your account. If you need it, ask a system admin for access." and the buttons **Back to home** / **Go back**. The unified shell never loads the user's permissions (F501), so menus and buttons are shown to every role and the refusal only appears after the click.

---

## A. Product lists — tabs, columns, counts

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-001 | [built] Verified list opens with its columns | Sign in as superadmin. Sidebar > Catalog > Products (expand) > Verified Products. | Page header "Products"; three status tabs Verified / Pending / Rejected, Verified highlighted; table columns Product (image, name, `code · #id`, first 25 characters of the description with full text on hover), Provider (avatar, name, #id, links to the provider page), Stock (sum of variant quantities + "N variants"), Ordering, Activation (Activated/Inactivated chip), Verification status (green "Verified Products" chip), actions eye / pencil / trash. Rows are newest first. | ☐ |
| AD5-002 | [built] Tab counts equal each tab's total | On Verified Products note the number on each tab. Click Pending, then Rejected. | Each tab badge equals the "total" of that tab's list (pagination total). Seed: Pending = 2, Rejected = 1 (plus anything created during testing). Counts refresh after a verify/reject/delete. | ☐ |
| AD5-003 | [built] Pending list shows revisions with their marker | Products > Pending Products. | The two seeded revisions show the chip "Update to an existing product" next to the status; each pending row shows Verify and Reject buttons in the Verification column; a "Start review" button appears in the header because the tab count > 0. | ☐ |
| AD5-004 | [built] Rejected list shows the reason | Products > Rejected Products. | The seeded rejected revision shows a red "Rejected Products" chip and, below it, "Rejection reason: Images do not match the description." No Verify/Reject buttons. | ☐ |
| AD5-005 | [built] Original with a waiting edit is marked | Products > Verified Products; find the two originals of the seeded pending revisions (their codes are the revision codes without `-R`). | The originals show the chip "Edit awaiting review" (has a pending update). | ☐ |
| AD5-006 | [built] Empty tab state | Products > Pending; verify every pending row (AD5-030) so the tab is empty; reload. | Empty state "No products in this status" with the description text; tab badge 0; "Start review" hidden. | ☐ |
| AD5-007 | [built] Column chooser keeps hidden columns | On Verified Products click "Columns" above the table, untick "Ordering" and "Stock". Reload the page. | Both columns stay hidden after reload ("2 hidden" shown); "Show all columns" brings them back. | ☐ |
| AD5-008 | [built] Mobile card layout | Narrow the browser below 992 px (or open on a phone) on Verified Products. | Each product renders as a card (image, name, status chips, provider, stock, view/edit/delete icons); pending cards on the Pending tab show Verify/Reject. | ☐ |
| AD5-009 | [built] Load error and retry | Stop the API (or go offline in DevTools) and open Verified Products; then restore and click "Retry". | An error card ("Couldn't load products" + description + Retry) replaces the table; Retry reloads the rows. | ☐ |

## B. Search, filters, sort, pagination (FE-12 / FE-13)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-010 | [built] Keyword search by name | Verified Products, type part of a seeded product name (e.g. the English word of its category, "Shirt" or similar from the first row) in the search box and press Enter. | Only products whose Arabic/English name or description contains the text are listed; the keyword is kept in the URL (`?keyword=`). | ☐ |
| AD5-011 | [built] Keyword search by exact code (v2) | Search `PRD-00001`. | The product with that exact code is listed (v2 also matches the code exactly). A partial code such as `PRD-0000` does not match by code. | ☐ |
| AD5-012 | [built] Keyword narrows inside the other filters (FE-12/FE-13) | Pick Provider = provider1 in the Provider filter; note the count. Then type a keyword that matches products of several providers. | The list shows only provider1's products that match the keyword — never another provider's product (before the fix the keyword widened the provider filter). | ☐ |
| AD5-013 | [built] Keyword with no match | Search `zzqx-no-such-product`. | Empty state titled "No Search result" (no description). | ☐ |
| AD5-014 | [built] Filter by main category | Category filter > pick a main category (e.g. a clothing category). | Products of that category and all its sub-categories are listed. "All" clears the filter. | ☐ |
| AD5-015 | [built] Filter by a last-level category (FE-12) | Category filter > pick a sub-category that has no children and holds seeded products. | That category's products are listed (before the fix a leaf category gave an empty list). | ☐ |
| AD5-016 | [built] Filter by provider | Provider filter > provider2. | Only provider2's products; every Provider cell shows provider2; the filter persists in the URL. | ☐ |
| AD5-017 | [built] Pagination (16 a page) | Verified Products with no filter; go to page 2 with the pager, then back to page 1. | 16 rows per page; page number in the URL; page 2 shows the next 16 newest products; totals match the tab count. | ☐ |
| AD5-018 | [built] Saved view | Set Category = a clothing category and Provider = provider1, click "Save this view", name it "P1 clothes", save. Clear filters, then click the "P1 clothes" chip. | The chip restores both filters. Saving without any filter shows "Pick at least one filter to save it as a view"; saving the same filters twice shows "These filters are already saved". Views are kept per tab and per signed-in user. | ☐ |
| AD5-019 | [gap] Unknown sort column no longer crashes (FE-12) | No UI control sends a sort column (the lists always send `sort=created_at`). API-level check: as superadmin call `GET /api/v2/dashboard/products?sort=price_xyz&order=asc` with the bearer token. | 200 with products sorted by id ascending (any `order` other than `asc` sorts descending). Before the fix: 500. No live UI → F515. | ☐ |
| AD5-020 | [gap] Unknown category in "category products" returns an empty list (FE-12) | No screen in this area calls it (only the Sliders form uses `category/{id}/products`). API-level: `GET /api/v2/dashboard/category/999999/products`. | 200 with an empty list (was 500). F515. | ☐ |

## C. Legacy "All products" list `/products` (URL-only)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-021 | [built] Open via global search "See all" | In the top-bar search type the name of a seeded product, then click "See all" in the Products group. | `/products?keyword=<text>` opens the older table (columns Product, Description, Provider, Ordering, Code, Activation, actions, Verification status) filtered by the keyword. | ☐ |
| AD5-022 | [partial] Status dropdown does not narrow the list | On `/products`, choose Status = Pending, then Verified, then Rejected. | Actual: the list stays the same — the page sends `status=` which the API ignores (it filters on `verification_status`). Expected: only rows in that state. F505. | ☐ |
| AD5-023 | [partial] Verify from the legacy list | On `/products`, find a pending row (create one via the provider portal first) and click Verify. | Product becomes verified, toast "Product has been verified successfully". Note: if the call fails (e.g. the product was deleted in another tab) the page still shows a green success toast "Product Verified Successfully" — F506. | ☐ |
| AD5-024 | [partial] Reject from the legacy list without a reason | On `/products`, click Reject on a pending row, leave the reason empty, click Confirm. | Actual: no inline "required" message; the request is sent and refused, a red toast "Error Occurred During Verification" appears; the product stays pending. Expected (as on the unified lists): an inline required-reason error. F506. | ☐ |

## D. Product details `/products/show/:id`

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-025 | [built] Details page content | From Verified Products click the eye icon on a clothing product (e.g. the first `PRD-` row in a clothing category). | Header with name in the current language, `code · #id · Created at: …`, Verified + Activated chips and an Edit button; image gallery (prev/next arrows); tiles Price (min–max across variants), Offer price ("No offer" when none), Stock (red when 0), Orders count with "Rating: x / 5"; Description; Categories (chips with images); Provider card (avatar, email, `+966 …` phone, "Open provider page"); Variants table (colour, size, price, offer, quantity, limit). | ☐ |
| AD5-026 | [built] Product whose variant features are plain ids opens (FE-12) | Open any seeded clothing product (its variants' features are stored as plain ids such as `[3]`). | The page loads fully; no error card. (Before the fix every list/show containing such a product answered 500.) | ☐ |
| AD5-027 | [built] Revision page links to its original | Pending Products > eye on a seeded pending revision. | Info note "This is an edited copy of an existing product; it is applied to the original when approved." with link "Open original #<id>"; the "What changes" comparison table (section F) is shown; Verify/Reject buttons in the header. | ☐ |
| AD5-028 | [built] Original page links to its waiting edit | Open the original of a pending revision (link from AD5-027). | Note "An update to this product is waiting for review." with link "Open update #<id>"; the comparison table is shown; chip "Edit awaiting review". | ☐ |
| AD5-029 | [built] Unknown product id | Open `/products/show/999999`. | The not-found page appears (both calls answer 404); no endless skeleton. | ☐ |

## E. Verification — verify, reject, review queue, bulk (S-038 / FE-14)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-030 | [built] Verify a pending new product from the list | Precondition: provider1 added product "QA Verify 1" in the provider portal. Admin: Products > Pending > Verify on that row. | Toast "Product has been verified successfully"; the row leaves Pending, Pending count −1, Verified count +1; it appears under Verified with a green chip. | ☐ |
| AD5-031 | [built] Verify a pending revision applies it to the original | Pending > Verify on a seeded pending revision. Then open its original. | Toast "Product update has been verified and applied successfully"; the revision leaves Pending; the original now shows the revision's values (e.g. the +10 price on its first variant in the Variants table) and no longer shows "Edit awaiting review". | ☐ |
| AD5-032 | [built] Reject requires a reason | Pending > Reject on a pending row, leave "Rejection reason" empty, click Reject. | Inline error "Rejection reason is required" (wording per locale); dialog stays open; nothing sent. | ☐ |
| AD5-033 | [built] Reject with a reason (boundary 1000 chars) | Reject a pending product with reason "Blurry photos". Then reject another with a 1000-character reason; try a third with 1001 characters. | First two: toast "Product has been rejected" (revision: "Product update has been rejected"); row moves to Rejected with "Rejection reason: Blurry photos". 1001 characters: inline max-length error, nothing sent. | ☐ |
| AD5-034 | [built] Verify / reject from the details header | Open a pending product's details, click Reject, enter "Wrong category", confirm. Repeat with another pending product using Verify. | Toasts as in AD5-030/033; the page reloads showing the new status chip; a rejected product shows the red reason banner. | ☐ |
| AD5-035 | [built] Review queue walks the pending products oldest first | Ensure ≥3 pending products. Pending > "Start review". | The oldest pending product opens with the review bar "Review mode · Remaining: N". After Verify or Reject the next pending product opens automatically and "Remaining" decreases. | ☐ |
| AD5-036 | [built] Skip and finish in the review queue | In review mode click "Skip" on the current product, continue until none are left. | Skipped products are not offered again in this session; when none remain the panel "No products left" + "Back to pending products" shows. "End review" returns to the Pending list at any time. | ☐ |
| AD5-037 | [built] Bulk approve selected pending products | Precondition: ≥2 pending products. Pending tab, tick 2 pending rows. Click "Approve (2)", confirm. | Dialog "2 pending products will be approved and their providers notified. Continue?" (+ "N of the selected items are not pending review and won't be affected" when applicable); progress "Working: x of y"; toast "Done for 2 products."; list and counts refresh. | ☐ |
| AD5-038 | [built] Bulk reject with one reason | Tick 2 pending rows, "Reject (2)", enter "Missing size guide", confirm. | Hint "The same reason will be sent to the providers of 2 products…"; toast "Done for 2 products."; both appear under Rejected with that reason. Empty reason → inline required error. | ☐ |
| AD5-039 | [built] Bulk partial failure | Tick 2 pending rows; in another tab delete one of them (AD5-055); back in the first tab click "Approve (2)". | Toast "Succeeded for 1, failed for 1."; the surviving product is verified. | ☐ |
| AD5-040 | [built] Change list: basic info and pricing | Open a seeded pending revision. | "What changes" card lists groups Basic information / Pricing / Inventory with Before (struck, red) and After (green) values; numeric changes show the delta, e.g. "(+10 · x%)" on price. | ☐ |
| AD5-041 | [built] Change list: categories (FE-14) | As provider1 in the provider portal, edit a verified product and change its sub-category; save (creates a pending revision). Admin: open that revision. | Group "Categories" lists the old and new category **names** in the current language. (Before the fix the page answered 500.) | ☐ |
| AD5-042 | [partial] Change list: images (FE-14) | As provider1 edit a verified product and replace one image; admin opens the revision. | Group "Images" shows the old and new image lists. Actual: they appear as text URLs, not thumbnails — F514. | ☐ |
| AD5-043 | [built] Change list: size guide only when the file changed (FE-14) | As provider1 edit a product without touching its size guide (change only the description); admin opens the revision. | No "Size guide" row (before the fix it was always listed). Repeat with a new size-guide file → a "Size guide" row with old/new URLs. | ☐ |
| AD5-044 | [gap] Provider private codes are not exposed | No UI shows them. In DevTools > Network open the `verification/products/{id}` response of any product. | `product.provider.reset_code` and `verified_code` are `null`. F515 (no UI; security check). | ☐ |
| AD5-045 | [gap] Verification stats | No screen calls `GET /api/v2/dashboard/verification/stats` (tab counts come from list totals). API-level: call it as superadmin. | 200 with pending / new / update / verified-today / rejected-today counts (Riyadh day). F515. | ☐ |

## F. Add product `/products/form` (v2)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-046 | [built] Create a verified product with two variants | Sidebar "+" next to Products. Fill Name (ar) "قميص اختبار", Name (en) "QA Shirt", Description ar/en "وصف تجريبي" / "Test description", keep the generated code, Ordering 5, switch Activated on, Provider = provider1, Categories: tick one clothing sub-category, upload 2 JPG images, variant 1 colour Red / size M, "Add variant" → colour Blue / size L. Review panel shows all rows ticked. Save. | Toast "added successfully"; redirected to Verified Products where "QA Shirt" appears (admin-created products are saved verified — note "Products added by the admin are saved as approved"). Details page shows 2 variants, 2 images, ordering 5. | ☐ |
| AD5-047 | [built] Required fields | Open Add product and click Save with everything empty. | Inline errors on Name ar/en, Description ar/en, Provider, Categories, Product images; Code is pre-filled; review panel rows show "Not set"; nothing sent. | ☐ |
| AD5-048 | [built] Name/description length boundaries | Name en "A" (1 char) → error; "AB" (2) → ok; 255 chars ok; 256 chars → error "…between 2 and 255". Description 501 chars → error; 500 ok. | Inline messages from the form; values at the boundary are accepted. | ☐ |
| AD5-049 | [built] Code rules | Clear Code → "Code is required"; type "AB" → minimum 3 error; click the refresh icon inside the field → a new 8-character code. Save a product with code `PRD-00001` (already used). | Inline errors for empty/short; duplicate code → red toast with the API validation text "The code has already been taken." (wording per locale); nothing created. | ☐ |
| AD5-050 | [built] Categories from different main categories are refused | Tick one sub-category under a clothing main category and one under another main category; fill the rest; Save. | Red toast "Make sure that the added categories are in the same main category." (ar equivalent); nothing created. | ☐ |
| AD5-051 | [built] Colours/sizes follow the chosen categories | Before ticking a category, look at the variant rows; then tick a non-clothing category; then tick a clothing category. | No category: note "Choose a category first…", colour/size disabled. Non-clothing category: colour/size lists empty or limited. Clothing category: the category's colours and sizes are offered. A colour on a category that does not allow colours is refused by the API with "You cannot add color to this category". | ☐ |
| AD5-052 | [built] Ordering is stored (FE-12) | Create a product with Ordering 0, another with 12, another with ordering empty. | Ordering column shows 0, 12 and 0 (empty stores nothing → 0); value persists after reload. A non-numeric value cannot be typed (number field). | ☐ |
| AD5-053 | [built] Draft and unsaved-changes guard | Start Add product, type names and pick a provider, then click another menu item. Confirm leave. Re-open Add product. | A confirm "You have unsaved changes. Leave this page without saving?" appears; after leaving, the form offers the saved draft banner (text and choices restored, images not restored). | ☐ |
| AD5-054 | [gap] Price, offer, stock and order limit on admin products | The admin form has no price, offer price, quantity, limit, features or size-guide fields (they are commented out). Intended: set price 199, offer 149, quantity 20 on a variant and save. | Intended: the details page shows Price 199, Offer 149, Stock 20, and the client app shows the offer. Actual: not possible from the admin panel — variants are created without price/stock. F507. | ☐ |

## G. Edit product `/products/form/:id` (v2, FE-13)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-055 | [built] Edit basic fields of a verified product | Verified > pencil on a product without revisions (pick one whose code is not among the revision originals). Change Name en to "QA Edited", Ordering 3, switch Inactivated; Save. | Toast "update successfully"; back on Verified Products the row shows the new name, ordering 3 and "Inactivated". | ☐ |
| AD5-056 | [built] Edit shows current variants read-only and adds new ones | Edit a clothing product. | "Current variants" table lists the existing variants; note "The rows below add new variants on save; they don't change the current ones". Add a row Green / XL and save → the details page shows one more variant; existing variants unchanged. | ☐ |
| AD5-057 | [partial] Colour/size options on edit | Edit a clothing product and open the colour dropdown of the new variant row without touching the categories. | Actual: the list is empty until a category is un-ticked/re-ticked (options load only on category change). Expected: the product's categories' colours/sizes are offered at once. F509. | ☐ |
| AD5-058 | [built] Editing a pending revision approves it (FE-13) | Pending > pencil on a seeded pending revision; change Name en to "Rev approved by edit"; Save. Open its original. | Toast "update successfully"; the revision leaves Pending; the **original** now carries "Rev approved by edit", its images are the revision's (all of them, displayed — not broken), and prices/stock/orders stay on the original. | ☐ |
| AD5-059 | [built] A verified original with a revision cannot be edited | Verified > pencil on the original of a seeded revision (pending or rejected — any revision blocks it); change the name; Save. | Red toast "Cannot edit verified product that has children" (ar «لا يمكن تعديل منتج موثق يحتوي على منتجات فرعية»); nothing saved. | ☐ |
| AD5-060 | [built] Edit without touching categories still saves (FE-12/13) | Edit a product, change only the Arabic description; Save. | Saved with a success toast (the old API answered 500 when variants were sent without categories). | ☐ |
| AD5-061 | [partial] Removing an existing image in the edit form | Edit a product with 3 images, click the × on the second image, Save; reopen the details page. | Actual: the image is still on the product — the × only hides it in the form (no delete call; the form loads image URLs without ids). Expected: the image is removed. F508. | ☐ |
| AD5-062 | [built] Add images on edit | Edit a product, drop 1 new PNG; Save. | The details gallery shows the extra image; a WEBP/JPG is accepted, a PDF is refused by the picker. | ☐ |
| AD5-063 | [built] Edit an unknown id | Open `/products/form/999999`. | The form shows the error card "Couldn't load the product" with Retry; nothing can be saved. | ☐ |

## H. Delete product / variant / image

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-064 | [built] Delete a product from a list | Verified > trash on "QA Edited" (AD5-055) > confirm "Are you sure about the delete?" > Delete. | Toast "deleted successfully"; the row disappears; tab count −1; the product no longer opens (`/products/show/<id>` → not found). | ☐ |
| AD5-065 | [built] Cancel delete | Click trash, then Cancel. | Dialog closes; nothing deleted. | ☐ |
| AD5-066 | [built] Bulk delete | Tick 2 test products, "Delete (2)", confirm "2 items will be permanently deleted…". | Toast "2 items deleted."; list and counts refresh. If one was already deleted in another tab: "1 deleted, 1 could not be deleted." | ☐ |
| AD5-067 | [gap] Delete a single variant | The admin panel has no control for it (variants are read-only in the edit form; the old dead call targeted a non-existent `feature/{id}/details/{id}` route). API-level: `DELETE /api/v2/dashboard/products/{id}/details/{variantId}`. | Intended UI: a delete icon per variant → the variant and its images are removed. F510. | ☐ |
| AD5-068 | [gap] Add stock to a variant | No UI. API-level: `PATCH /api/v2/dashboard/products/{id}/details/{variantId}` with `quantity=5` (and `quantity=0` → validation error). | Intended: stock +5; 0 refused "must be at least 1". F510. | ☐ |
| AD5-069 | [gap] Delete one image; another product's image is not found | No UI deletes images (F508). API-level: `DELETE /api/v2/dashboard/products/images/{imageId}`; and an update of product A whose `products_image[0][image_id]` belongs to product B. | Intended: image removed; the cross-product id answers 404 and product B's image is untouched (FE-12). F508. | ☐ |

## I. Roles & permissions (FE-1)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-070 | [built] Superadmin full access | Sign in as superadmin; run AD5-001, AD5-030, AD5-046, AD5-055, AD5-064. | All succeed. | ☐ |
| AD5-071 | [built] Admin full access to products | Sign in as admin; open each tab, a details page, verify one product, add one, edit one, delete one. | All succeed (admin has every product permission). | ☐ |
| AD5-072 | [partial] Accountant sees the Products menu but is refused | Sign in as accountant. Sidebar > Products > Verified Products. | Actual: the Products menu, its "+" and the Home "Review products"/"Add product" quick actions are visible (F501); opening a list immediately lands on the access-denied page (`/402`, "You don't have access to this page"). Expected: the menu entry is hidden. | ☐ |
| AD5-073 | [built] Accountant opening a product URL directly | As accountant open `/products/show/<any id>` and `/products/form`. | Both land on the access-denied page; "Go back" returns to the previous page, "Back to home" to the dashboard. | ☐ |
| AD5-074 | [partial] Accountant using the global search | As accountant type a product name in the top-bar search. | Actual: the background product (and category) searches are refused and the user is sent to the access-denied page while typing (F500). Expected: only the allowed groups (orders, clients, providers) are searched. | ☐ |
| AD5-075 | [gap] Client or provider token on the dashboard product API | API-level: call `GET /api/v2/dashboard/products` with a client app token (`client1@ewan.test`) and with a provider token. | 403 (before .NET any token could read/edit products — FE-13). | ☐ |

## J. Language & RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-076 | [built] Arabic layout | Switch the panel to Arabic; open Verified Products and a details page. | Layout flips right-to-left (sidebar on the right, arrows mirrored); labels Arabic ("مقبولة", "قيد المراجعة", "مرفوضة"); product names/descriptions in Arabic; codes and phone numbers stay left-to-right. | ☐ |
| AD5-077 | [built] Arabic API messages | In Arabic, delete a product and save one with a duplicate code. | Toasts in Arabic ("تم الحذف بنجاح", Arabic validation text). | ☐ |
| AD5-078 | [partial] Verification messages are English-only | In Arabic, verify and reject a product. | Actual: toasts "Product has been verified successfully" / "Product has been rejected" in English (kept from Laravel). Expected for a bilingual panel: Arabic text. F513. | ☐ |

---

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD5-079 | [built] Verified product becomes visible in the client app | Provider1 adds "QA Visible" in the provider portal (pending). In the Flutter client app (client1) search "QA Visible" → not found. Admin verifies it (AD5-030). Search again in the app. | After verification the product is found in the app search and its provider's store page with the provider's price. | ☐ |
| AD5-080 | [built] Rejected product shows in the provider portal with the reason | Admin rejects provider1's pending product with "Blurry photos". Provider1 opens the provider portal > Products > Rejected tab. | The product is listed under Rejected with "Blurry photos"; provider1 also gets a notification (push + bell) in their language. | ☐ |
| AD5-081 | [built] Approved revision visible to clients | Approve a revision (AD5-031) whose name changed; open the product in the client app. | The client app shows the new name/description/images; price, stock and existing cart lines keep working. | ☐ |
| AD5-082 | [built] Product rating tile follows rating deletes | Note "Rating: x / 5" on a product that has ratings; delete one rating in Rates (AD7 rates section); reload the product. | The rating average is recalculated (FE-24). | ☐ |
| AD5-083 | [built] Deleted product disappears from the client app | Delete a verified product (AD5-064) that is visible in the app; search it in the client app. | It is no longer found. (S-036 keeps provider listings rows; if the app still shows it, log against F515.) | ☐ |

## Gaps / partials

- **No live UI (backend exists):** variant delete and add-quantity (`products/{id}/details/{detail}` DELETE/PATCH), single image delete (`products/images/{image}`), `products_without_paginate`, `verification/stats`, unknown `sort` and `category/{id}/products` behaviour, provider private-code check → AD5-019/020/044/045/067/068/069 (F508, F510, F515).
- **Admin form lacks price/offer/stock/limit/features/size guide** → AD5-054 (F507).
- **Legacy `/products` list** reached from global search: status filter ignored, verify-failure shows success → AD5-022/023/024 (F505, F506).
- **Permissions never loaded in the shell** → everything visible to the accountant until the click (F501); background searches bounce the accountant (F500).

## Known limitations (findings)

| ID | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F500 | High | Bug | both | Any 403 from a background lookup sends the user to the access-denied page. The accountant role lacks lookup keys (`countries.index`, `cities.index`, `products.index`, `category.index`) that the Clients/Providers filters, the Home ops alerts and the global search call on load, so the accountant is bounced away from screens it may use. | AD5-074 (also AD6/AD7) |
| F501 | Medium | Missing feature | FE | The unified shell never loads the staff member's permissions (`setRolesSettings` is never called), so every menu item, "+" shortcut, quick action and add/edit/delete/transfer button is shown to every role; a refusal is only discovered after clicking (FE-1 optional improvement not done). | AD5-072 |
| F505 | Medium | Bug | FE | Legacy `/products` list sends `status=` which the API ignores (`verification_status` expected); the Status dropdown never narrows the list. It is the page opened by global search "See all". | AD5-021, AD5-022 |
| F506 | Low | Bug | FE | Legacy `/products` list: a failed Verify shows the green "Product Verified Successfully" toast; its Reject dialog has no required-reason check (the API refuses, generic error toast). | AD5-023, AD5-024 |
| F507 | Medium | Missing feature | FE | Admin product form has no price, offer price, quantity, order limit, features or size-guide inputs (commented out), so admin-created products have unpriced variants and offers cannot be set from the panel. | AD5-054 |
| F508 | Medium | Bug | FE | Edit form: removing an existing image only hides it locally (images are loaded as URLs without ids, so the delete call never fires); the image stays after Save. Image delete endpoint has no live UI. | AD5-061, AD5-069 |
| F509 | Low | Bug | FE | Edit form: colour/size options for new variant rows are not loaded until a category is re-ticked. | AD5-057 |
| F510 | Low | Missing feature | FE | No UI to edit/delete an existing variant or add stock; the dead delete call still targets the non-existent `feature/{id}/details/{id}` (AN-10). | AD5-067, AD5-068 |
| F513 | Low | Design-convention | BE | Verification success messages are English-only (kept from Laravel, S-038). | AD5-078 |
| F514 | Low | Design-convention | FE | "What changes" shows image and size-guide changes as raw URL text instead of thumbnails. | AD5-042 |
| F515 | Low | Missing feature | FE | Backend features in the products area with no live UI: verification stats, `products_without_paginate`, `category/{id}/products` (Sliders only), provider private-code redaction (not visible), unknown-sort hardening. | AD5-019, AD5-020, AD5-044, AD5-045, AD5-083 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/v2/dashboard/products (verification_status, keyword, category_id, provider_id, page) | S-037 | AD5-001…018, AD5-035, AD5-074 | COVERED |
| GET /api/v2/dashboard/products — unknown `sort` | S-036/S-037 | AD5-019 | GAP (no live UI) |
| GET /api/v2/dashboard/products — `needs_verification` (Home ops alerts) | S-037 | AD7 home alerts case | COVERED |
| GET /api/dashboard/products (legacy list) | S-036 | AD5-021, AD5-022 | PARTIAL |
| GET /api/dashboard/products/{product} | S-036 | AD5-025…029 | COVERED |
| GET /api/v2/dashboard/products/{product} | S-037 | AD5-055…063 | COVERED |
| POST /api/v2/dashboard/products | S-037 | AD5-046…053 | COVERED |
| PUT /api/v2/dashboard/products/{product} (incl. revision approval) | S-037 | AD5-055…062 | PARTIAL (F508, F509) |
| POST /api/dashboard/products, PUT/PATCH /api/dashboard/products/{product} (v1 save) | S-036 | — | GAP (no live UI; the shell saves through v2) |
| DELETE /api/dashboard/products/{product} | S-036 | AD5-064…066 | COVERED |
| DELETE /api/v2/dashboard/products/{product} | S-037 | — | GAP (no live UI; lists delete through v1) |
| DELETE /api/{v2/}dashboard/products/images/{image} | S-036/S-037 | AD5-061, AD5-069 | GAP |
| DELETE /api/{v2/}dashboard/products/{product}/details/{detail} | S-036/S-037 | AD5-067 | GAP |
| PATCH /api/{v2/}dashboard/products/{product}/details/{detail} | S-036/S-037 | AD5-068 | GAP |
| GET /api/{v2/}dashboard/products_without_paginate | S-036/S-037 | — | GAP (no live UI) |
| GET /api/{v2/}dashboard/category/{id}/products | S-036/S-037 | AD5-020 | GAP (Sliders form only) |
| GET /api/v2/dashboard/verification/products/{id} (changes, codes hidden) | S-038 | AD5-027, AD5-028, AD5-040…044 | PARTIAL (F514) |
| GET /api/v2/dashboard/verification/stats | S-038 | AD5-045 | GAP |
| POST /api/v2/dashboard/verification/products/{id}/verify | S-038 | AD5-023, AD5-030, AD5-031, AD5-034…037, AD5-039 | COVERED |
| POST /api/v2/dashboard/verification/products/{id}/reject | S-038 | AD5-024, AD5-032…034, AD5-038 | COVERED |
| GET /api/dashboard/get_all_category, providers_without_pagination, category_tree, get_categories_features (lookups) | S-028/S-033 | AD5-014…016, AD5-046, AD5-051 | COVERED |
| POST verification/products/{id}/update-status, products/{id}/update-status, products/{id}/toggle-active-product (dead code in legacy list) | — | — | GAP (dead UI, never reachable; not in .NET) |
| Dashboard permissions on product routes (403 → access-denied page) | FE-1 / S-037 | AD5-070…075 | PARTIAL (F500, F501) |
