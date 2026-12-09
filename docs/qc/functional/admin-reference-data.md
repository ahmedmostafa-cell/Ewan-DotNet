# Functional Tests — Admin Dashboard: Reference Data (geography, catalogue lookups, cancel reasons, sliders)

## Story objective (what we're verifying)

Staff use the Vue admin dashboard to maintain the reference lists the whole marketplace depends on: **countries**
(phone code, phone digit count, continent, flag), **cities** (country, postal code, shipping on/off and price),
**districts** (city), the **category tree** (main + sub categories with colour/size/provider flags, image, active flag,
ordering), **colors**, **sizes**, product **features** with their values, and the **cancellation / rejection reasons**
clients and providers pick from. The **Sliders** (home banners) screen is live in the menu but has **no .NET backend**
(S-021 not ported), so its cases are written as `[gap]`. Rate titles have a .NET backend but **no admin screen** (GAP).

Since the .NET rewrite several destructive deletes are **refused** instead of cascading (FE-3 countries, FE-4 cities,
FE-5 districts, FE-6 colors/sizes); district edits now accept partial data (FE-5); feature value lists are mandatory
(FE-7); clearing a reject-reason name is refused (FE-8).

**Screens / routes** (Vue admin, branch `feature/ui-unified-shell`):

| Screen | Menu path | Route |
|---|---|---|
| Countries list / add / edit | Settings (hub) > Countries | `/scope-settings/countries/all`, `/scope-settings/countries/form`, `/scope-settings/countries/form/:id` |
| Cities list / add / edit | Settings (hub) > Cities | `/scope-settings/cities/all`, `.../cities/form`, `.../cities/form/:id` |
| Districts list / add / edit | Settings (hub) > Districts | `/scope-settings/districts/all`, `.../districts/form`, `.../districts/form/:id` |
| Main categories / add / edit | Catalog > Categories (+ quick "+" add link) | `/categories`, `/categories/form`, `/categories/form/:id` |
| Sub categories / add / edit | Categories > row "N sub-categories" link | `/categories/:id/sub-categories`, `.../form`, `.../form/:sub_id` |
| Colors / add / edit | Catalog > Colors | `/colors`, `/colors/form`, `/colors/form/:id` |
| Sizes / add / edit | Catalog > Sizes | `/sizes`, `/sizes/form`, `/sizes/form/:id` |
| Product features / add / edit | Catalog > Product Features | `/features`, `/features/form`, `/features/form/:id` |
| Cancellation reasons / add / edit | Settings group > Cancellation reasons | `/cancel-reasons`, `/cancel-reasons/form`, `/cancel-reasons/form/:id` |
| Sliders / add / edit `[gap]` | Marketing > Sliders | `/sliders`, `/sliders/form`, `/sliders/form/:id` |

**Stories covered:** S-016 countries, S-017 cities, S-018 districts, S-021 sliders (not ported), S-022 categories,
S-023 colors & sizes, S-024 features, S-025 rate titles & reject reasons. Handoffs: FE-1, FE-3, FE-4, FE-5, FE-6, FE-7,
FE-8, FE-15.

**Tester notes**
- Sign in at `/auth/login` with `superadmin@ewan.test` (or `admin@ewan.test` / `accountant@ewan.test` for role cases) and the demo password (see README).
- Seed data you can rely on: countries **Saudi Arabia** (code 966, 9 digits, Asia) and **Egypt** (code 20, 10 digits, Africa); cities Riyadh 25, Jeddah 30, Dammam 30, Makkah 35 (Saudi), Cairo 40, Alexandria 45 (Egypt) — all shipping, prices in SAR; each city has districts **Al Nakheel, Al Rawdah, Al Olaya** (18 districts); main categories **Women's Clothing** (Dresses, Abayas), **Men's Clothing** (Thobes, Shirts), **Kids** (Kids' Wear, Toys), **Perfumes & Beauty** (Perfumes, Care); colors Black #000000, White #FFFFFF, Red #C0392B, Blue #2E86C1, Green #239B56, Beige #D5C4A1; sizes S, M, L, XL; feature **Material** (ordering 1); client reasons "Changed my mind", "Ordered by mistake", "Delivery too late"; provider reasons "Out of stock", "Outside coverage", "Store closed". The "shipping on" setting is **city**.
- Every list page has: a search box (keyword), a result count, the shared data table (checkbox column + bulk "Delete (n)" bar), pagination under the table, an empty state and a load-error state with **Retry**. On phones the table becomes cards.
- Every form has: a "* = required" hint, numbered sections, a sticky **Cancel / Save** bar (Save shows "Saving…" and is disabled while sending) and an **unsaved-changes guard** (leaving a dirty form asks "You have unsaved changes. Leave this page without saving?").
- Images are picked in the form and sent inside the same save request (no separate upload service). Images are shrunk in the browser (longest side 1600 px) and files above 20 MB are refused with a toast before sending.
- Use unique test values per run (e.g. suffix `QA<date>`) — names, phone codes, hex codes and ordering numbers are unique in the database and collide on re-runs.

> Run every row **through the UI**. Tags: `[built]` testable now · `[partial]` works but not as intended (note actual behaviour) · `[gap]` not built (case written for when it is).
> Mark each row ✅/❌ in Result.

## A. Countries — list, search, pagination (S-016)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-001 | `[built]` Countries list loads with real data | As superadmin open Settings > Countries card | Breadcrumb Home > Settings > Countries; header "Countries" with **Add country**; count "2 countries"; rows Saudi Arabia (flag, short name SA, phone "+966", "9 digits", currency, nationality "Saudi", continent chip "Asia") and Egypt (+20, 10 digits, Africa); newest first | ☐ |
| AD3-002 | `[built]` Search by name (partial) | Type `Saud` in the search box → apply | Only Saudi Arabia listed; an "active filters" chip "Search: Saud" appears; count updates | ☐ |
| AD3-003 | `[built]` Search by currency / slug | Search a fragment of Egypt's currency name (as shown in the row), then a fragment of its slug | Egypt is found by each | ☐ |
| AD3-004 | `[built]` Search with no match → filtered empty state | Search `zzzz` | Empty state "No Search result" / "No results match the search."; removing the chip (x) or **Reset** restores both countries | ☐ |
| AD3-005 | `[built]` Pagination at 15 per page | Precondition: at least 16 countries (create test countries with codes 901…914). Open the list, go to page 2 | Page 1 shows 15 rows, page 2 the rest; URL carries `page=2`; refresh keeps page 2 | ☐ |
| AD3-006 | `[built]` Load-error state | Stop the API (or go offline in DevTools) → reload the list | Error card "couldn't load countries" with **Retry**; after restoring the API, Retry loads the rows | ☐ |
| AD3-007 | `[built]` Mobile card view | Narrow the browser to phone width | Each country is a card (name, +code · currency, continent chip, edit / delete icons) | ☐ |

## B. Countries — add / edit / validation (S-016, FE-3)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-010 | `[built]` Create a country (happy path) | Add country → Name AR `دولة اختبار`, Name EN `QA Land`, Nationality AR `اختباري`/EN `QAian`, Currency AR `ريال`/EN `QA Riyal`, Phone code `977`, Digits `9`, Short name `QL`, Continent Asia, Flag = a 200 KB PNG → Save | Toast "added successfully"; back on the list, QA Land is the first row with +977, "9 digits", Asia | ☐ |
| AD3-011 | `[built]` Required fields on create | Open Add country, leave everything empty → Save | Inline errors on Name AR/EN, Nationality AR/EN, Currency AR/EN ("… is required"), Phone code, Continent and Flag; nothing is sent | ☐ |
| AD3-012 | `[built]` Name length boundaries 2–45 | Name EN = `Q` (1 char) → Save; then 2 chars `QA`; then 45 chars; then 46 chars | 1 and 46 chars: inline "The text must be 2 to 45 characters"; 2 and 45 chars: accepted. Same rule on nationality and currency fields | ☐ |
| AD3-013 | `[built]` Optional slugs, length rule only when filled | Leave both slugs empty → Save; on another country type a 1-char slug | Empty slugs save fine; a 1-char slug shows "2 to 45 characters" | ☐ |
| AD3-014 | `[built]` Phone code format | Phone code `9771` (4 digits), then `+97`, then `ab` | Inline "The phone code is 1 to 3 digits" for each; `1`, `97`, `977` are accepted by the form | ☐ |
| AD3-015 | `[built]` Duplicate phone code refused | Create a country with phone code `966` (Saudi's) | Form passes, Save returns an error toast (server: phone code already taken); no new row | ☐ |
| AD3-016 | `[built]` Phone digit count bounds 4–15 (whole numbers) | Digits = `3`, `16`, `9.5`, `abc`, then `4` and `15` | 3, 16, 9.5 and abc: inline "The digit count must be 4 to 15"; 4 and 15 accepted; empty is allowed (optional) | ☐ |
| AD3-017 | `[gap]` Fractional digit count rounds (FE-3 #4) | (API-level, no UI path: the form refuses decimals) `PUT /api/dashboard/countries/{QA Land id}` with `phone_number_limit=9.5` | **Intended:** stored as 10 (half away from zero). **Actual:** unreachable from the dashboard — the form only accepts whole numbers 4–15 (F409) | ☐ |
| AD3-018 | `[built]` Flag image type and size | Add country with a GIF as flag; then a 25 MB JPG | GIF: inline image-type error; 25 MB: toast that the file is larger than 20 MB, file not attached. PNG/JPG/WebP/SVG accepted | ☐ |
| AD3-019 | `[built]` Edit loads all stored values | Edit QA Land | Every field shows the saved value (names, nationalities, currencies, slugs, +977, 9, QL, Asia) and the flag preview; flag is not required on edit (no `*`) | ☐ |
| AD3-020 | `[built]` Full-field edit round-trip | Edit QA Land → change every text field, Continent → Europe, Digits → 10, new flag → Save → reopen | Toast "update successfully"; reopening shows every new value and the new flag | ☐ |
| AD3-021 | `[built]` Clearing optional fields on edit | Edit QA Land → clear Slug AR/EN, Short name and Digits → Save → reopen | Slugs, short name and digit count are empty (cleared); required fields unchanged | ☐ |
| AD3-022 | `[built]` Required fields cannot be emptied on edit (FE-3 #3) | Edit QA Land → clear Name EN and Phone code → Save | Inline required errors; nothing sent; list still shows the old values | ☐ |
| AD3-023 | `[gap]` Null keeps stored value (FE-3 #3) | (API-level) `PUT /api/dashboard/countries/{id}` with `en[name]=null`, `continent=null`, `phone_code=null` | **Intended/BE:** 200 and the stored values are kept. No UI path (the form never sends null for required fields) | ☐ |
| AD3-024 | `[built]` Changing a phone code moves its accounts | Precondition: create client `qa-move` under QA Land (Clients > Add, country QA Land, phone `555000111`). Edit QA Land phone code 977 → 978 → Save | Saved; open Clients > qa-move: phone shows +978 555000111 (accounts with the old code follow the country) | ☐ |
| AD3-025 | `[built]` Code change that would duplicate a login is refused (FE-3 #2) | Precondition (needs dev data setup): a client exists with phone code `979` + phone `555000111` and no country uses 979; QA Land (978) has client qa-move `555000111`. Edit QA Land code → `979` → Save | Error toast; **nothing changes** (QA Land keeps 978, qa-move keeps +978). Note: toast text is the raw key `dashboard/api.update.fail` (F404) | ☐ |
| AD3-026 | `[built]` Unsaved-changes guard | Edit QA Land, type in Name EN, click Cancel (or the breadcrumb) | Browser confirm "You have unsaved changes. Leave this page without saving?"; Cancel stays on the form; OK leaves without saving. Opening the form and leaving without typing does not ask | ☐ |
| AD3-027 | `[built]` Double-click Save sends once | Fill a valid new country, double-click Save quickly | Button turns to "Saving…" and is disabled; exactly one new country appears | ☐ |
| AD3-028 | `[built]` Edit a non-existing id | Open `/scope-settings/countries/form/999999` | Error state "couldn't load" with Retry (no blank form) | ☐ |

## C. Countries — delete (S-016 US4, FE-3 #1)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-030 | `[built]` Delete an unused country | Create `QA Delete` (code 976, no cities/users) → row trash icon → confirm | Confirm dialog shows the delete text; after confirming: toast "deleted successfully", row disappears, count −1 | ☐ |
| AD3-031 | `[partial]` In-use country delete refused (FE-3) | Trash icon on **Saudi Arabia** (has cities, users, providers) → confirm | **Expected:** refused, nothing deleted — Saudi Arabia, its cities and clients' addresses remain (verify Cities list still shows Riyadh). **Actual UI (F402):** a "Sorry!" pop-up with an **empty message** flashes for ~2 s and the confirm dialog stays open; the confirm text wrongly says "Its cities and accounts stay linked to it" (F405) | ☐ |
| AD3-032 | `[built]` Cancel the delete dialog | Trash on QA Land → Cancel | Dialog closes, nothing deleted | ☐ |
| AD3-033 | `[built]` Bulk delete mixed (in-use + unused) | Create `QA Bulk` (code 975). Tick Saudi Arabia and QA Bulk → "Delete (2)" → confirm | Progress "Working: n of 2"; toast "1 deleted, 1 could not be deleted."; QA Bulk gone, Saudi Arabia stays | ☐ |

## D. Cities (S-017, FE-4)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-040 | `[built]` Cities list loads | Settings > Cities | Columns City (name + short name), Postal code, Shipping chip ("Shipping 25 SAR" green for Riyadh), Created at, actions; 6 seeded cities; count shown. Note: no country column (API does not return it) | ☐ |
| AD3-041 | `[built]` Search a city | Search `Jed` | Only Jeddah; chip "Search: Jed"; `zzzz` → "No Search result" empty state | ☐ |
| AD3-042 | `[built]` Pagination at 10 per page | Precondition: 11+ cities (create 5 QA cities). Page 2 | 10 rows on page 1, remaining on page 2 | ☐ |
| AD3-043 | `[built]` Create a shipping city | Add city → Name AR `مدينة اختبار`, EN `QA City`, Country = Saudi Arabia (dropdown lists all countries), Postal `12345`, Short `QC`, switch "Ships" on → Shipping price `22.5` → Save | Toast "added successfully"; row QA City with chip "Shipping 22.5 SAR" | ☐ |
| AD3-044 | `[built]` Shipping price shown only when shipping is on | Toggle the shipping switch off and on | Off: price field hidden, label "No shipping"; On: "Shipping price *" appears | ☐ |
| AD3-045 | `[built]` Shipping price required and not negative | Ships on, price empty → Save; then `-1`; then `0`; then `abc` | Empty: "Shipping price is required"; −1: "can't be negative"; abc: "must be a number"; `0` accepted | ☐ |
| AD3-046 | `[built]` Non-shipping city | Add `QA NoShip` with shipping off → Save | Row chip "No shipping" (grey) | ☐ |
| AD3-047 | `[built]` Required fields and lengths | Empty form → Save; Name EN 1 char / 46 chars | Errors on Name AR/EN, Country; "2 to 45 characters" for 1 and 46 chars | ☐ |
| AD3-048 | `[built]` Postal code digits only | Postal code `12A45` | Inline "postal code must be digits" error; `12345` and empty accepted | ☐ |
| AD3-049 | `[built]` Edit round-trip incl. country change | Edit QA City → Country Egypt, Postal `54321`, price `18` → Save → reopen | All values persisted; list chip "Shipping 18 SAR" | ☐ |
| AD3-050 | `[built]` Clearing optional fields | Edit QA City → clear short name, postal code, slugs → Save → reopen | Those fields are empty; names/country kept | ☐ |
| AD3-051 | `[built]` Turning shipping off saves price 0 | Edit QA City → shipping off → Save → reopen | Chip "No shipping"; reopening shows shipping off | ☐ |
| AD3-052 | `[built]` Delete an unused city | Delete `QA NoShip` | Toast "deleted successfully"; row removed | ☐ |
| AD3-053 | `[partial]` In-use city delete refused (FE-4) | Delete **Riyadh** (has districts, addresses, users) → confirm | **Expected:** refused; Riyadh and its 3 districts and client addresses remain. **Actual UI:** empty "Sorry!" pop-up (F402), dialog stays open | ☐ |
| AD3-054 | `[built]` Unsaved guard and load error | Edit Jeddah, type, Cancel → confirm prompt; open `/scope-settings/cities/form/999999` | Prompt appears; invalid id shows error state with Retry | ☐ |

## E. Districts (S-018, FE-5)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-060 | `[built]` Districts list + pagination with seed data | Settings > Districts | 18 districts, 10 per page (2 pages); columns District, City chip, Postal code, Created at; short names (e.g. "AN") and postal codes visible | ☐ |
| AD3-061 | `[built]` Filter by city | Open the filter, pick city **Jeddah** | Only Jeddah's 3 districts; chip "City: #<id>" (shows the id, not the name); remove chip → all 18 | ☐ |
| AD3-062 | `[built]` Search + city filter combined | City Riyadh + search `Olaya` | Exactly one row (Al Olaya, Riyadh); `zzzz` → filtered empty state | ☐ |
| AD3-063 | `[built]` Create a district | Add district → Name AR `حي الاختبار`, EN `QA District`, City = QA City (or Riyadh), Postal `11564`, Short `QD` → Save | Toast "added successfully"; row with city chip | ☐ |
| AD3-064 | `[built]` Required + lengths | Empty → Save; Name EN 1 / 46 chars | Errors on names and City; length message for 1 and 46 | ☐ |
| AD3-065 | `[built]` Partial edit works (FE-5 #1) | Edit QA District → change only Postal code to `11565` → Save | Saved with toast "update successfully" (no 422 about city/name); reopen: postal changed, names and city unchanged | ☐ |
| AD3-066 | `[built]` Move district to another city | Edit QA District → City Jeddah → Save | List shows city chip Jeddah; filter by Jeddah now includes it | ☐ |
| AD3-067 | `[gap]` Map area (polygon) | Look for a map / polygon drawing on the district form | **Intended (spec S-018 keeps `area`):** draw the district boundary. **Actual:** the form has no map — area cannot be set or edited from the dashboard (F408); an existing area is kept because it is not sent | ☐ |
| AD3-068 | `[built]` Delete an unused district | Delete QA District | Toast "deleted successfully"; row removed | ☐ |
| AD3-069 | `[partial]` District assigned to a provider is refused (FE-5 #2) | Find provider1's district (Providers > provider1 > profile shows district, e.g. Al Nakheel / Riyadh) → delete that district | **Expected:** refused, provider keeps its district. **Actual UI:** empty "Sorry!" pop-up (F402) | ☐ |
| AD3-070 | `[gap]` Null keeps city / name (FE-5 #3) | (API-level) `PUT /api/dashboard/districts/{id}` with `city_id=null` | **BE:** 200, stored city kept. No UI path | ☐ |

## F. Categories & sub-categories (S-022)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-080 | `[built]` Main categories list | Catalog > Categories | Header "Categories" + "Add main category"; 4 seeded roots, newest first; each row: image, name, "slug · #id", short description, "N sub-categories" link, product count, ordering, settings chips (Providers add / Has color / Has size or "—"), status chip Activated/Inactivated | ☐ |
| AD3-081 | `[built]` Open sub-categories | Click "2 sub-categories" on Women's Clothing | Route `/categories/<id>/sub-categories`; title "Sub-categories of Women's Clothing"; path "Categories > Women's Clothing"; rows Dresses, Abayas; **Back to parent** returns to Categories | ☐ |
| AD3-082 | `[built]` Third level navigation | In Dresses click "0 sub-categories" | Empty state "No sub-categories yet"; path shows Categories > Women's Clothing > Dresses | ☐ |
| AD3-083 | `[built]` Search main categories by name | Search `Kids` on the main list | Kids listed; a matching sub-category (if any) shows "Parent: …" under its name | ☐ |
| AD3-084 | `[partial]` Search on a sub-category list leaks other parents (F413) | Inside Women's Clothing sub list, search a word from **Toys'** description | **Intended:** only children of Women's Clothing. **Actual:** categories from any level whose description contains the word also appear | ☐ |
| AD3-085 | `[built]` Pagination 15 per page | Precondition: 16+ main categories. Page 2 | 15 rows on page 1, rest on page 2 | ☐ |
| AD3-086 | `[built]` Create a main category with flags | Add main category → Name AR/EN `قسم اختبار`/`QA Cat`, Slug AR/EN `qa-cat-ar`/`qa-cat`, Desc AR/EN (≥2 chars), place = "Add as main category", Image 300 KB JPG, Ordering `50`, Active on, tick **Enable service providers to add products**, **Has color**, **Has size** → Save | Toast "added successfully"; row QA Cat with chips Providers add / Has color / Has size, Activated, ordering 50 | ☐ |
| AD3-087 | `[built]` Required fields | Empty form → Save | Errors on Name, Slug, Desc (AR and EN), Ordering (main page only) and Image | ☐ |
| AD3-088 | `[built]` Length boundaries | Name / slug 1 char and 46 chars; Desc 1 char | Length error (2–45 for name/slug, 2–10000 for desc); 2 and 45 accepted | ☐ |
| AD3-089 | `[built]` Image type | Pick a WebP or GIF as category image | Inline image-type error (PNG/JPG only) | ☐ |
| AD3-090 | `[built]` Create a sub-category from the parent's list | In QA Cat > sub list → Add sub-category → names/slugs/descs, image, place pre-set "Add as sub category" with QA Cat ticked in the tree → Save | Back on QA Cat's sub list with the new child; ordering optional (no `*`); no colour/size/provider checkboxes shown for a sub | ☐ |
| AD3-091 | `[built]` Sub-category needs a parent | Add sub-category, switch place to sub and clear the tree selection → Save | Inline "Category is required" | ☐ |
| AD3-092 | `[built]` Edit round-trip | Edit QA Cat → change names, descs, ordering 51, untick Has size, new image → Save → reopen | All values persisted; settings chips updated | ☐ |
| AD3-093 | `[built]` Deactivate / reactivate (active toggle) | Edit QA Cat → switch to Inactivated → Save | Status chip "Inactivated"; QA Cat no longer offered in tree pickers (Sizes/Features/Category parent tree) and not on the client app home; switch back → reappears | ☐ |
| AD3-094 | `[built]` Move a sub-category to another parent | Edit QA Cat's child → tree pick Kids → Save | Warning note "In case of moving the sub-section… review the products" visible while editing; child now under Kids | ☐ |
| AD3-095 | `[built]` A category can't be its own parent | Edit QA Cat, choose "Add as sub category", pick QA Cat itself in the tree → Save | Error toast ("verify the data"); nothing changes | ☐ |
| AD3-096 | `[partial]` Turning a sub into a main from the sub page | On a sub list (e.g. Women's Clothing) edit Dresses, switch place to "Add as main category" (leave the flags unticked) → Save | **Intended:** Dresses becomes a main category. **Actual (F421):** error toast "It is not possible to specify a color or size with a sub category" — the sub page never clears the parent but sends the colour/size flags; Dresses stays a sub | ☐ |
| AD3-097 | `[built]` Delete an empty category | Delete QA Cat's child (no products) → confirm | Toast "deleted successfully"; row removed; QA Cat shows 0 sub-categories | ☐ |
| AD3-098 | `[partial]` Delete a category in use | Delete **Women's Clothing** (has sub-categories and products) → confirm | Deleted (soft delete, per S-022 FR-004) with success toast — **no in-use warning**; Dresses and Abayas now appear as **main** categories in the list and products keep their links (F412). Record what the client app shows | ☐ |
| AD3-099 | `[built]` Edit a missing id | Open `/categories/form/999999` | Error state with Retry | ☐ |

## G. Colors (S-023, FE-6)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-110 | `[built]` Colors list | Catalog > Colors | 6 seeded colors with swatch, name, hex, ordering; count; search box | ☐ |
| AD3-111 | `[built]` Search colors | Search `Bl` | Black and Blue; `zzzz` → "No Search result" | ☐ |
| AD3-112 | `[built]` Create a color (201) | Add color → Name AR `بنفسجي`, EN `QA Violet`, hex `#7D3C98`, ordering `40` → Save | Live preview swatch shows the colour and the name; toast "added successfully"; row appears | ☐ |
| AD3-113 | `[built]` Hex format | Hex `7D3C98` (no #), `#7D3C9`, `#GGGGGG` | Inline "The color code must be in #RRGGBB format" | ☐ |
| AD3-114 | `[built]` Duplicate name / hex / ordering refused | New color with EN name `Black`; then hex `#000000`; then ordering equal to an existing color's ordering | Each Save returns an error toast naming the taken field; nothing created | ☐ |
| AD3-115 | `[built]` Ordering must be a whole number ≥ 1 | Ordering `0`, `-1`, `1.5` | Inline ordering error; empty ordering allowed | ☐ |
| AD3-116 | `[built]` Edit round-trip | Edit QA Violet → names, hex `#6C3483`, ordering 41 → Save → reopen | Values persisted; keeping its own name/hex does not trigger "taken" | ☐ |
| AD3-117 | `[built]` Delete an unused color | Delete QA Violet | Toast "deleted successfully"; row removed | ☐ |
| AD3-118 | `[partial]` Color used by a product variant is refused (FE-6 #1) | Delete **Black** | **Expected:** refused, Black stays, products keep it. **Actual UI:** empty "Sorry!" pop-up (F402) | ☐ |

## H. Sizes (S-023, FE-6)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-120 | `[built]` Sizes list | Catalog > Sizes | S, M, L, XL with tag, categories chips shown as "Parent › Child", ordering | ☐ |
| AD3-121 | `[built]` Create a size (201) | Add size → Name AR `كبير جدا`, EN `QA XXL`, Tag AR/EN `XXL`, categories tick Dresses + Thobes, ordering 60, desc empty → Save | Toast "added successfully"; row with chips "Women's Clothing › Dresses", "Men's Clothing › Thobes" | ☐ |
| AD3-122 | `[built]` Required fields | Empty → Save | Errors on names, tags and "Choose at least one category" | ☐ |
| AD3-123 | `[built]` Length / optional description | Name 46 chars; desc `ab` (2 chars); desc empty | 46 chars: length error (1–45); desc 2 chars: "3 to 10000"; empty desc saves | ☐ |
| AD3-124 | `[built]` Duplicate ordering refused | New size with ordering equal to M's ordering | Error toast; not created | ☐ |
| AD3-125 | `[built]` Edit re-links categories | Edit QA XXL → untick Thobes, tick Abayas → Save → reopen | Only Dresses + Abayas ticked; list chips updated | ☐ |
| AD3-126 | `[built]` Delete an unused size | Delete QA XXL | Deleted; its category links go too | ☐ |
| AD3-127 | `[partial]` Size used by a variant is refused (FE-6) | Delete **M** | **Expected:** refused, M keeps its category links. **Actual UI:** empty "Sorry!" pop-up (F402) | ☐ |

## I. Product features + values (S-024, FE-7)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-130 | `[built]` Features list | Catalog > Product Features | Material listed with categories chips, status chip Active, ordering 1 | ☐ |
| AD3-131 | `[partial]` Search matches the whole name only | Search `Material`, then `Mat` | `Material` finds it; `Mat` returns the empty state (no partial match, F414) | ☐ |
| AD3-132 | `[built]` Create a feature with values | Add feature → Name AR `النمط`/EN `QA Pattern`, active on, categories Dresses, ordering 70, values: (`مخطط`,`Striped`), **Add value** (`منقوش`,`Printed`) → Save | Toast; row QA Pattern; editing shows both values | ☐ |
| AD3-133 | `[built]` At least one value, both languages (FE-7) | New feature with one value row filled only in Arabic → Save | Inline "Enter the value in both languages"; the remove button is hidden while only one value row exists, so the list can never be empty | ☐ |
| AD3-134 | `[built]` Categories required, name unique | No category ticked → Save; then name EN `Material` | "Choose at least one category"; duplicate name → error toast | ☐ |
| AD3-135 | `[built]` Remove a saved value (deferred delete) | Edit QA Pattern → Remove "Printed" | Note "1 saved value(s) will be deleted when you save" with undo; Cancel → value still there; repeat and Save → reopen shows only Striped | ☐ |
| AD3-136 | `[built]` Edit a value and add one | Edit QA Pattern → Striped → `Stripes`, add (`سادة`,`Plain`) → Save | Both stored; values keep their ids (product links on Stripes unaffected) | ☐ |
| AD3-137 | `[built]` Deactivate a feature | Edit QA Pattern → active off → Save | Status chip Inactive | ☐ |
| AD3-138 | `[built]` Delete a feature | Delete QA Pattern | Deleted with its values and category links | ☐ |
| AD3-139 | `[gap]` Append values endpoint without a list (FE-7) | (API-level; no screen calls it) `POST /api/dashboard/feature/{id}/values` with no `values` | **BE:** 422 fail body (was 500). No live UI — the form adds values through Save | ☐ |

## J. Cancellation / rejection reasons (S-025, FE-8)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-150 | `[built]` Reasons list | Settings group > Cancellation reasons | 6 seeded reasons; "For" chip Client (blue) or Provider (accent); description; created at; newest first | ☐ |
| AD3-151 | `[built]` Search | Search `mind`, then `stock`, then `zzzz` | "Changed my mind"; "Out of stock"; filtered empty state | ☐ |
| AD3-152 | `[built]` Create a client reason | Add reason → For **Client**, Name AR `السعر مرتفع`, EN `QA Price too high`, Desc empty → Save | Toast; row with chip Client | ☐ |
| AD3-153 | `[built]` Create a provider reason | For **Provider**, names `QA Courier unavailable` → Save | Row with chip Provider | ☐ |
| AD3-154 | `[built]` Type and names required; lengths | Empty → Save; Name 1 char / 251 chars; Desc 1 char | "type required"; name length 2–250; desc length 2–10000 | ☐ |
| AD3-155 | `[built]` Clearing a name is refused (FE-8) | Edit QA Price too high → clear Name EN → Save | Inline required error; nothing sent; stored name intact | ☐ |
| AD3-156 | `[gap]` Empty name via API (FE-8) | (API-level) `PUT /api/dashboard/reject_reason/{id}` with `en[name]=""` | **BE:** 422 fail body, nothing saved (was 500). In English the message is Arabic text (F403) | ☐ |
| AD3-157 | `[built]` Edit round-trip incl. type switch | Edit QA Price too high → For Provider, desc `QA desc` → Save → reopen | Persisted; clearing desc later saves it empty | ☐ |
| AD3-158 | `[built]` Delete an in-use reason succeeds | Delete **Changed my mind** (used by seeded cancelled orders) | Deleted with success toast; open a client-cancelled order in Orders: the order still exists, reason now blank | ☐ |
| AD3-159 | `[built]` Legacy reason without a type | If a row shows chip "Nobody (no type)" (warning colour), edit it | Form opens with no type selected and requires choosing one before Save | ☐ |

## K. Sliders (S-021 — not ported to .NET)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-170 | `[gap]` Sliders list | Marketing > Sliders | **Intended:** banners list (image, name, type provider/category, link, ordering, active). **Actual (F410):** load-error card with Retry — the API has no slider endpoint | ☐ |
| AD3-171 | `[gap]` Create a slider | Sliders > Add → images AR/EN, titles, type Category = Kids + products, ordering 1, active → Save | **Intended:** saved, appears in client home carousel by ordering. **Actual (F410):** error toast "Couldn't save" (404) | ☐ |
| AD3-172 | `[gap]` Provider-type slider | Type Provider → pick provider1 → Save | **Intended:** banner opens provider1's store in the app. **Actual (F410):** save fails | ☐ |
| AD3-173 | `[gap]` Validation | Empty form → Save | Front-end validation still shows required errors (names, images on create, ordering, link) — it runs before any request | ☐ |
| AD3-174 | `[gap]` Edit / delete / active toggle | Open `/sliders/form/1`; delete from list | **Intended:** load, edit, delete. **Actual (F410):** error state / nothing to delete | ☐ |

## L. Permissions / roles (FE-1)

> Superadmin and **admin** have every permission used by these screens. **Accountant** has none of them. The Vue admin
> never loads the user's permissions (F400), so menus, hub cards and Add/Edit/Delete buttons are **visible to everyone**;
> the refusal comes from the API (403) and sends the browser to `/402`, which shows the access-denied page:
> lock icon, code 403, "You don't have access to this page" / "This page isn't available for your account. If you need
> it, ask a system admin for access." with **Home** (and **Back** if there is history).

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-180 | `[built]` Superadmin full CRUD | As superadmin run AD3-010, AD3-043, AD3-063, AD3-086, AD3-112, AD3-121, AD3-132, AD3-152 | All succeed | ☐ |
| AD3-181 | `[built]` Admin full CRUD | Sign in as `admin@ewan.test`; create, edit and delete one QA item in each of Countries, Cities, Districts, Categories, Colors, Sizes, Features, Cancellation reasons | All succeed exactly as for superadmin | ☐ |
| AD3-182 | `[partial]` Accountant opens a list | Sign in as `accountant@ewan.test` → menu Catalog > Colors (also Categories, Sizes, Product Features, Cancellation reasons; Settings > Countries/Cities/Districts) | **Intended:** item hidden from the menu. **Actual (F400):** item visible; clicking it lands on the access-denied page (URL `/402`); no data shown | ☐ |
| AD3-183 | `[partial]` Accountant opens an edit form | As accountant open `/scope-settings/cities/form/<Riyadh id>` | Redirected straight to the access-denied page (the load is refused) | ☐ |
| AD3-184 | `[partial]` Accountant opens an add form | As accountant use the "+" next to Colors (or open `/colors/form`), fill the form, Save | **Intended:** no "+" offered. **Actual (F400):** empty form opens; on Save the API refuses → the unsaved-changes confirm appears → after OK the access-denied page; nothing created (verify as admin) | ☐ |
| AD3-185 | `[built]` Accountant cannot delete | (After AD3-184) no list is reachable for the accountant, so no delete is possible; as a cross-check, a delete request from the accountant session (DevTools copy of a DELETE) is refused | Refused (403 → access-denied page); row still there when checked as admin | ☐ |
| AD3-186 | `[built]` Signed-out user | Sign out, open `/colors` | Sent to `/auth/login` | ☐ |

## M. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-190 | `[built]` Arabic labels + RTL on lists | Switch the dashboard to Arabic, open Countries, Cities, Categories, Colors | Layout flips right-to-left; names show in Arabic (السعودية, الرياض, ملابس نسائية, أسود); chevrons mirror; phone codes stay left-to-right ("+966") | ☐ |
| AD3-191 | `[built]` Arabic validation and toasts | In Arabic, Save an empty country form; then save a valid city | Inline errors in Arabic; success toast from the server in Arabic ("تمت الإضافة بنجاح") | ☐ |
| AD3-192 | `[built]` English | Switch back to English | Same screens in English names/labels; server toasts in English ("added successfully") | ☐ |
| AD3-193 | `[built]` Bilingual data both ways | Create a reason with AR and EN names, view the list in each language | The list shows the name of the current language; the other language is shown as secondary text | ☐ |
| AD3-194 | `[partial]` Raw / wrong-language server texts | In English trigger AD3-025 | Toast shows the raw key `dashboard/api.update.fail` (F404) | ☐ |

## N. Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD3-200 | `[built]` New country appears in phone-code pickers | Create QA Land (+977, 9 digits). Open the Flutter client app sign-up phone field country picker, the provider web Register / Login phone picker, and the admin Clients > Add country dropdown | QA Land / +977 offered in all; the phone field accepts exactly 9 digits for it | ☐ |
| AD3-201 | `[built]` Digit count drives provider phone validation | Edit QA Land digits 9 → 10. Admin Providers > Add (or provider web Register) with country +977 and a 9-digit phone, then a 10-digit phone | 9 digits refused with a phone-length error; 10 digits accepted. (The Flutter client app does not use the digit count.) | ☐ |
| AD3-202 | `[built]` New city appears in address forms | Create QA City (Saudi Arabia, shipping 22.5). In the client app add an address → city picker; in the provider web registration "Details" step pick Saudi Arabia → city list | QA City offered in both | ☐ |
| AD3-203 | `[built]` New district appears in provider pickers | Create QA District under QA City. Provider web Register > Details: country Saudi Arabia → QA City → district list; admin Providers > Add warehouse district | QA District offered. (Client app addresses have no district field) | ☐ |
| AD3-204 | `[built]` City shipping price drives cart shipping | With "shipping on" = city: client1 sets a default address in **Jeddah**, adds a product to the cart → note shipping 30; admin edits Jeddah price to 33 → client refreshes the cart | Cart invoice shipping changes from 30 to 33 SAR; turning Jeddah shipping off → shipping 0 | ☐ |
| AD3-205 | `[built]` Inactive / deleted city or country disappears | Delete QA City (unused) → reopen the client address city picker | QA City no longer offered | ☐ |
| AD3-206 | `[built]` Category flags drive the product variant fields | Create main QA Cat with Has color on, Has size off, plus a sub-category; as admin open Products > Add and choose the sub-category; add a variant with colour Black and size M → Save | Refused with "You cannot add size in this category"; with only a colour it saves; after ticking Has size on QA Cat the size is accepted | ☐ |
| AD3-207 | `[partial]` "Enable service providers to add products" | Untick the flag on Kids → as provider1 open the product form category tree | **Intended:** Kids not offered to providers. **Actual (F415):** flag stored and shown as a chip but nothing reads it — Kids still offered | ☐ |
| AD3-208 | `[built]` Active category shows in the client app | Deactivate Perfumes & Beauty → client app home categories / "main category" step | Hidden while inactive; visible again after reactivation | ☐ |
| AD3-209 | `[built]` Feature values in the client category filter (FE-15) | Ensure Material is linked to Dresses → client app Dresses → Filter | Filter shows "Material" with its values; picking one narrows the products | ☐ |
| AD3-210 | `[partial]` New client reason in the client cancel dialog | Create client reason QA Price too high → client1 cancels a pending order in the app | QA Price too high offered. **Also check (F416):** provider-type reasons (Out of stock…) are wrongly offered too because the app asks without a type | ☐ |
| AD3-211 | `[gap]` New provider reason in the provider reject dialog | Create provider reason QA Courier unavailable → provider1 rejects a pending order in the provider web app | **Intended:** pick from provider reasons. **Actual (F417):** the provider web dialog only has a free-text "Rejection reason" box | ☐ |
| AD3-212 | `[built]` Deleted reason on old orders | After AD3-158 open the affected order in admin Orders and in the client app order details | Order opens normally; cancel reason shown blank | ☐ |
| AD3-213 | `[built]` Colors / sizes in product forms | Create QA Violet and QA XXL (linked to Dresses) → admin Products > Add under Dresses | QA Violet and QA XXL offered in variant pickers | ☐ |
| AD3-214 | `[gap]` Slider in client home | Create a slider (AD3-171) → client app home carousel | **Intended:** banner shown by ordering. **Actual:** cannot be created (F410) | ☐ |

## Gaps / partials (record, don't pass)

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| AD3-220 | `[gap]` Rate titles admin screen | Search the menu, settings hub and quick search for "Rate titles" | **Intended (S-025):** list/add/edit/delete rate titles ("Excellent", "Good", "Poor") used by the client rating screen. **Actual (F411):** backend exists, no dashboard screen | ☐ |
| AD3-221 | `[gap]` Rate title delete in use | (API-level) `DELETE /api/dashboard/rate_titles/{Excellent id}` as superadmin | **BE:** success; ratings keep their rows with the title cleared. No UI | ☐ |
| AD3-222 | `[gap]` Country / city lookups without pagination | (API-level) `GET /api/dashboard/districts_without_pagination`, `colors_without_pagination`, `sizes_without_pagination`, `all_reject_reason`, `category/{id}/get_root`, `get_all_main_category` (used only by Sliders) | **BE:** answer lists; no live screen of this area uses them | ☐ |

## Known limitations found while testing (report, don't pass)

- **F400** — Medium · Bug · FE — the dashboard never loads the user's permissions (`setRolesSettings` is never called), so every menu item, hub card and Add/Edit/Delete button shows for every role; accountant only learns on click (403 → access-denied page). AD3-182…185.
- **F401** — Low · Design-convention · FE — route permission keys do not match the API keys (`colors`/`color`, `sizes`/`size`, `features`/`feature`, `categories`/`category`, `sliders`/`slider`, `cancel_reasons`/`reject_reason`, `pages`/`about|terms|privacy`) and the cancel-reasons add/edit keys are swapped; harmless today (F400) but will hide screens wrongly once permissions are wired.
- **F402** — Medium · Bug · FE — a refused row delete (in-use country/city/district/color/size) shows a "Sorry!" pop-up with an empty message for 2 s and leaves the confirm dialog open: the API puts the text in `messages`, the Deleter reads `message`. AD3-031, 053, 069, 118, 127.
- **F403** — Low · Bug · BE — the English text of `dashboard.messages.something_went_wrong_please_try_again` is Arabic, so English users get Arabic failure texts. AD3-156.
- **F404** — Low · Bug · BE — raw translation keys shown as messages: `dashboard/api.update.fail` (country code clash) and `app/driver.auth.personal_info_added_successfully` (settings save, see AD4). AD3-025, AD3-194.
- **F405** — Low · Bug · FE — the country delete confirmation says "Its cities and accounts stay linked to it", but an in-use country is now refused (FE-3). AD3-031.
- **F408** — Low · Missing feature (gap) · FE — the district form dropped the map/polygon area; the area cannot be drawn or changed. AD3-067.
- **F409** — Low · Design-convention · both — the form only allows whole digit counts 4–15 while the API accepts any number (rounding 9.5 → 10); the FE-3 rounding is unreachable from the UI and the API accepts values like 2 or 99. AD3-016, AD3-017.
- **F410** — High · Missing feature (gap) · BE — Sliders (S-021) are not implemented in .NET: the live Sliders screen cannot list, create, edit or delete, and the client home carousel cannot be managed. AD3-170…174, AD3-214.
- **F411** — Medium · Missing feature (gap) · FE — rate titles have a .NET backend but no dashboard screen. AD3-220.
- **F412** — Medium · Bug · BE — deleting a main category (soft delete) gives no in-use warning; its sub-categories become main categories and its products keep the link to a deleted category. AD3-098.
- **F413** — Low · Bug · BE — category search is `(level AND name) OR description`, so a sub-category list also shows unrelated categories whose description matches. AD3-084.
- **F414** — Low · Bug · BE — feature search matches the whole name only (no partial match). AD3-131.
- **F415** — Medium · Missing feature (gap) · BE — the category flag "Enable service providers to add products" is stored but never read; it does not restrict providers. AD3-207.
- **F416** — Medium · Bug · FE (Flutter) — the client cancel dialog loads reject reasons without `type`, so provider reasons are listed too. AD3-210.
- **F417** — Medium · Missing feature (gap) · FE (Vue provider) — the provider reject/cancel dialog is free text; dashboard provider reasons are never offered. AD3-211.
- **F421** — Low · Bug · FE — on the sub-categories page, switching a sub to "main" does not clear its parent, so saving with colour/size flags fails with "It is not possible to specify a color or size with a sub category". AD3-096.
- **F422** — Low · Design-convention · FE — the cities list has no country column or country filter (the API list does not return the country), so same-named cities in two countries cannot be told apart. AD3-040.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/countries | S-016 | AD3-001…007 | COVERED |
| POST /api/dashboard/countries | S-016 | AD3-010…018, 027 | COVERED |
| GET /api/dashboard/countries/{country} | S-016 | AD3-019, 028 | COVERED |
| PUT/PATCH /api/dashboard/countries/{country} (POST + _method=PUT) | S-016 | AD3-020…025 | COVERED |
| PUT /api/dashboard/countries/{country} null-keeps / 9.5 rounding | S-016 / FE-3 | AD3-017, 023 | GAP (no UI path) |
| DELETE /api/dashboard/countries/{country} | S-016 / FE-3 | AD3-030…033 | PARTIAL (F402) |
| GET /api/dashboard/countries_without_pagination | S-016 | AD3-043, 200 | COVERED |
| GET /api/dashboard/country/{country}/cities | S-016 | AD3-202 (admin Providers form) | COVERED |
| GET /api/client/countries, GET /api/provider/countries | S-016 | AD3-200, 201 | COVERED |
| GET /api/dashboard/cities | S-017 | AD3-040…042 | COVERED |
| POST /api/dashboard/cities | S-017 | AD3-043…048 | COVERED |
| GET /api/dashboard/cities/{city} | S-017 | AD3-049, 054 | COVERED |
| PUT/PATCH /api/dashboard/cities/{city} | S-017 / FE-4 | AD3-049…051 | COVERED |
| DELETE /api/dashboard/cities/{city} | S-017 / FE-4 | AD3-052, 053 | PARTIAL (F402) |
| GET /api/dashboard/cities_without_pagination | S-017 | AD3-061, 063 | COVERED |
| GET /api/dashboard/city/{city}/districts | S-017 | AD3-203 | COVERED |
| GET /api/client/all_cities, GET /api/client/country/{country_id}/cities, GET /api/provider/country/{country_id}/cities | S-017 | AD3-202, 204, 205 | COVERED |
| GET /api/dashboard/districts | S-018 | AD3-060…062 | COVERED |
| POST /api/dashboard/districts | S-018 | AD3-063, 064 | COVERED |
| GET /api/dashboard/districts/{district} | S-018 | AD3-065 | COVERED |
| PUT/PATCH /api/dashboard/districts/{district} | S-018 / FE-5 | AD3-065, 066, 070 | COVERED (null case GAP) |
| District map area | S-018 | AD3-067 | GAP (F408) |
| DELETE /api/dashboard/districts/{district} | S-018 / FE-5 | AD3-068, 069 | PARTIAL (F402) |
| GET /api/dashboard/districts_without_pagination | S-018 | AD3-222 | GAP (no live UI) |
| GET /api/provider/city/{city_id}/districts | S-018 | AD3-203 | COVERED |
| GET /api/dashboard/category | S-022 | AD3-080…085 | COVERED (search PARTIAL F413) |
| POST /api/dashboard/category | S-022 | AD3-086…091 | COVERED |
| GET /api/dashboard/category/{category} | S-022 | AD3-081, 092, 099 | COVERED |
| PUT/PATCH /api/dashboard/category/{category} | S-022 | AD3-092…096 | COVERED (F421) |
| DELETE /api/dashboard/category/{category} | S-022 | AD3-097, 098 | PARTIAL (F412) |
| GET /api/dashboard/category_tree | S-022 | AD3-090, 093, 121 | COVERED |
| GET /api/dashboard/get_all_main_category | S-022 | AD3-171, 222 | GAP (only Sliders, itself a gap) |
| GET /api/dashboard/get_all_category | S-022 | — (Products screens, other area) | GAP in this area (covered by products file) |
| GET /api/dashboard/get_categories_features | S-022 / S-023 | AD3-206, 213 | COVERED |
| GET /api/dashboard/category/{id}/get_root | S-022 | AD3-222 | GAP (no live UI) |
| GET /api/client/main_category, GET /api/client/provider_categories/{provider_id} | S-022 | AD3-208 | COVERED |
| GET /api/provider/categories/{category_id?}, GET /api/provider/provider/categories(/{category_id}), GET /api/provider/provider_clients | S-022 | AD3-207 | PARTIAL (F415) |
| Category flags have_color / have_size / provider_add_product | S-022 | AD3-086, 206, 207 | PARTIAL (F415) |
| GET /api/dashboard/color | S-023 | AD3-110, 111 | COVERED |
| POST /api/dashboard/color (201) | S-023 / FE-6 | AD3-112…115 | COVERED |
| GET /api/dashboard/color/{color} | S-023 | AD3-116 | COVERED |
| PUT/PATCH /api/dashboard/color/{color} | S-023 | AD3-116 | COVERED |
| DELETE /api/dashboard/color/{color} | S-023 / FE-6 | AD3-117, 118 | PARTIAL (F402) |
| GET /api/dashboard/colors_without_pagination | S-023 | AD3-222 | GAP (no live UI) |
| GET /api/dashboard/size | S-023 | AD3-120 | COVERED |
| POST /api/dashboard/size (201) | S-023 / FE-6 | AD3-121…124 | COVERED |
| GET /api/dashboard/size/{size} | S-023 | AD3-125 | COVERED |
| PUT/PATCH /api/dashboard/size/{size} | S-023 | AD3-125 | COVERED |
| DELETE /api/dashboard/size/{size} | S-023 / FE-6 | AD3-126, 127 | PARTIAL (F402) |
| GET /api/dashboard/sizes_without_pagination | S-023 | AD3-222 | GAP (no live UI) |
| GET /api/dashboard/feature | S-024 | AD3-130, 131 | COVERED (search F414) |
| POST /api/dashboard/feature | S-024 | AD3-132…134 | COVERED |
| GET /api/dashboard/feature/{feature} | S-024 | AD3-135 | COVERED |
| PUT/PATCH /api/dashboard/feature/{feature} | S-024 / FE-7 | AD3-135…137 | COVERED |
| DELETE /api/dashboard/feature/{feature} | S-024 | AD3-138 | COVERED |
| POST /api/dashboard/feature/{feature}/values | S-024 / FE-7 | AD3-139 | GAP (no live UI) |
| DELETE /api/dashboard/feature/{feature}/values/{value} | S-024 | AD3-135 | COVERED |
| GET /api/client/category/{category_id}/filter (feature names) | S-039 / FE-15 | AD3-209 | COVERED |
| GET /api/dashboard/reject_reason | S-025 | AD3-150, 151 | COVERED |
| POST /api/dashboard/reject_reason | S-025 | AD3-152…154 | COVERED |
| GET /api/dashboard/reject_reason/{reject_reason} | S-025 | AD3-157, 159 | COVERED |
| PUT/PATCH /api/dashboard/reject_reason/{reject_reason} | S-025 / FE-8 | AD3-155…157 | COVERED (empty-name API case GAP) |
| DELETE /api/dashboard/reject_reason/{reject_reason} | S-025 | AD3-158, 212 | COVERED |
| GET /api/dashboard/all_reject_reason | S-025 | AD3-222 | GAP (no live UI) |
| GET /api/client/reject_reasons, GET /api/provider/reject_reasons | S-025 | AD3-210, 211 | PARTIAL (F416, F417) |
| GET/POST /api/dashboard/rate_titles, GET/PUT/PATCH/DELETE /api/dashboard/rate_titles/{rate_title} | S-025 | AD3-220, 221 | GAP (no live UI, F411) |
| GET /api/client/rate_titles | S-025 | — (client rating screen, ratings file) | COVERED elsewhere |
| GET/POST /api/dashboard/slider, GET/PUT/DELETE /api/dashboard/slider/{slider}, POST/PUT /api/v2/dashboard/slider | S-021 | AD3-170…174, 214 | GAP (not implemented in .NET, F410) |
| GET /api/dashboard/providers_without_pagination, GET /api/v2/dashboard/category/{id}/products (slider pickers) | S-021 | AD3-171, 172 | GAP (form unusable) |
| Permissions countries/cities/districts/category/color/size/feature/reject_reason .* | FE-1 | AD3-180…186 | PARTIAL (F400) |
| File upload via /api/general/attachments | — | (not used: every form sends the image inside its own save request) | N/A |
