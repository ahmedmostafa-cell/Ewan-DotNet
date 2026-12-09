# Functional Tests — Admin People: Clients & Providers (Vue Admin)

## Story objective

Staff look after the marketplace's people from the Vue Admin unified shell: clients (buyers) and providers (stores). They search and page through accounts, open an account with its wallet and orders (and, for providers, their store and products), add and edit accounts, deactivate them through the form, delete them, and move money in or out of a wallet ("Transfer balance").

Screens (branch `feature/ui-unified-shell`, `src/router/index.ts` + `src/layouts/default/Sidebar.vue`):

| Screen | Route | How it is reached |
|---|---|---|
| Clients list | `/users` | Sidebar > Partners > Users |
| Client page | `/users/show/:id` | Eye icon / name on the list; client links on orders, ratings, withdrawals |
| Add / edit client | `/users/form`, `/users/form/:id` | "+" next to Users; "Add client"; pencil icon; "Edit" on the client page |
| Providers list | `/providers` | Sidebar > Partners > Providers |
| Join requests (legacy) | `/providers/requests` | URL-only (no menu entry) |
| Provider page | `/providers/show/:id` | Eye icon / name on the list; provider links on products, orders, ratings, withdrawals |
| Add / edit provider | `/providers/form`, `/providers/form/:id` | "+" next to Providers; "Add provider"; pencil; "Edit" on the provider page |

Stories: S-033 (dashboard clients/providers), S-036 decisions 7–9 (provider store/update/products), S-049 (wallets), S-044/S-045 (client/provider order tabs), FE-1 (permissions). Handoffs: FE-12, FE-25.

Main calls: `GET client` (`keyword`, `country_id`, `status` active|not_active, `page`; 15 a page), `GET client/{id}`, `POST client` / `POST client/{id}` + `_method=PUT`, `DELETE client/{id}`; `GET provider` (+ `city_id`), `GET provider/{id}`, `POST provider[/{id}]`, `DELETE provider/{id}`; `GET transactions/{user}` (wallet, 15 movements), `POST charge/{user}` (`type` charge|withdrawal, `amount`); `GET client_orders/{id}`, `GET provider_orders/{id}`, `GET provider_products/{id}`. Lookups: `countries_without_pagination`, `cities_without_pagination`, `countries` (phone codes), `category_tree`, `country/{id}/cities`, `city/{id}/districts`.

Seed data: clients `client1@ewan.test` … `client30@ewan.test` (code 966, phones `510100000`…`510100029`; **client30 is banned**, reason "Simulation: repeated fake orders"); providers `provider1@ewan.test` … `provider6@ewan.test` (966, `510001000`…`510001005`), each with a store, deposit wallet and withdrawals. Saudi phone numbers are 9 digits.

> **Tags:** `[built]` = run it now · `[partial]` = works but not as intended (finding) · `[gap]` = not built / backend missing (finding).
> **Accounts:** `superadmin@ewan.test`, `admin@ewan.test`, `accountant@ewan.test` — demo password (see README).
> **Access-denied page:** a 403 opens `/402`: lock icon, "Error 403", **"You don't have access to this page"** (ar «لا تملك صلاحية لفتح هذه الصفحة»), buttons Back to home / Go back. Menus and buttons are not filtered by role (F501).
> **Refused-delete popup:** a failed delete shows a "Sorry!" popup for 2 seconds with the server's text.

---

## A. Clients list `/users`

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-001 | [built] List opens with columns and count | Sign in as superadmin; Sidebar > Users. | Header "Clients" with "Export to Excel" and "Add client"; tabs All clients / Active / Inactive with counts; "N clients" counter; columns Client (avatar, name, #id → client page), Contact (`+966 510…` tel link, email mailto link), Country, Orders (count), Status (Activated/Inactivated chip), actions eye / pencil / trash. Newest accounts first. | ☐ |
| AD6-002 | [built] Search by name, email and phone | Search "client12", then "client12@ewan.test", then "510100011". | Each search returns client12 only (name, email and phone all match); the keyword shows as an active-filter chip "Search: …" with ×. | ☐ |
| AD6-003 | [built] Search with no result | Search `nobody-qa-000`. | Empty state "No Search result" with the filtered description. | ☐ |
| AD6-004 | [built] Filter by country | Country filter > Saudi Arabia; then a country with no clients. | Saudi: all seeded clients; other country: empty filtered state; chip "Country: …"; "Reset" clears all filters but keeps the tab. | ☐ |
| AD6-005 | [built] Status tabs | Click Active, then Inactive (first deactivate one client via AD6-022). | Active lists active accounts; Inactive lists the deactivated one; counts on the tabs match each list's total. | ☐ |
| AD6-006 | [built] Pagination (15 a page) | All clients tab (30+ seeded), go to page 2. | 15 rows per page; page 2 continues; counter shows the total. | ☐ |
| AD6-007 | [built] Export to Excel | With the Saudi filter set, click "Export to Excel". | Progress "Exporting x/y", then a CSV download (opens in Excel) with ID, Name, Phone, Email, Country, Orders, Status for every filtered client (all pages); toast "Exported N rows". With a no-result filter: "Nothing to export with these filters". | ☐ |
| AD6-008 | [partial] Banned client is not marked | Find client30 in the list and open the client page. | Actual: client30 shows "Activated" like any other client; no banned state or ban reason is shown anywhere, and there is no ban/unban action (the old accept/refuse `change-user-status` buttons were retired). Expected: a visible "Banned" marker. F516. | ☐ |

## B. Client page `/users/show/:id` (wallet + orders)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-009 | [built] Client page content | Open client1's page. | Header with name, email, status chip, Edit button; KPI cards Current balance (+ currency), Orders (total), Platform commission; Account card (avatar, #id, phone, email, country, currency); Location card (address text + map + "Get Directions", or "No location"); Wallet card; Orders table. | ☐ |
| AD6-010 | [built] Wallet section | On client1's page look at the Wallet card. | Current balance with 2 decimals and currency; list of movements (Deposit/Withdrawal, amount, balance before/after, date), newest first; "No transactions found" for a client without movements. | ☐ |
| AD6-011 | [built] Orders tab of a client (S-044) | On a client with >15 orders (pick the client with most orders from the Orders column). | Orders table: #id (→ order page), product names with ×qty, total + currency, payment method + paid state, status chip; Previous / Next pager "1 / N" when more than 15; Platform commission KPI shows the sum for these orders. | ☐ |
| AD6-012 | [built] One failing section does not blank the page | In DevTools block the `client_orders` request, open a client page. | Account and wallet load; only the Orders section shows "Couldn't load orders" with Retry. | ☐ |
| AD6-013 | [built] Unknown client | Open `/users/show/999999`. | The not-found page. | ☐ |

## C. Add / edit client

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-014 | [built] Create a client | "+" next to Users. Upload an avatar JPG; Full name "QA Client One"; Email `qa.client1@example.com`; phone code +966, phone `512345678`; Country Saudi Arabia; Password `Qa#12345`, confirm same; address "Riyadh, Olaya St"; drop a pin on the map; Activated on; Save. | Toast "added successfully"; back on the list the client is first with Activated; the client page shows the address and map pin; a wallet with balance 0.00. | ☐ |
| AD6-015 | [built] Required fields | Add client, click Save empty. | Inline errors on avatar, name, email, phone, phone code, country, password; nothing sent. | ☐ |
| AD6-016 | [built] Name length boundaries | Name "QA" (2) → error; "QAb" (3) ok; 250 chars ok; 251 → error. | Inline "name must be 3–250 characters"-type message; boundaries accepted. | ☐ |
| AD6-017 | [built] Password rule | Password `qa123456` (no upper/symbol) → error; `Qa123456` (no symbol) → error; `Qa#1234` (7 chars) → error; `Qa#12345` ok; confirm `Qa#12346` → "passwords do not match". | Inline rule message (8+ chars, upper and lower case, digit, symbol); mismatch message on confirmation. | ☐ |
| AD6-018 | [built] Phone length by country | Phone `51234567` (8 digits) with +966. | Inline "phone must be 9 digits" (country limit); 10 digits also refused. | ☐ |
| AD6-019 | [built] Duplicate email / phone | Create a client with email `client2@ewan.test`; then with phone 966 `510100001`. | Red toast with the API text "The email has already been taken." / "The phone has already been taken."; nothing created. | ☐ |
| AD6-020 | [built] Address length | Address "ab" (2 chars) → error; empty → allowed (location optional). | Inline "address must be 3–250 characters" for 2 chars; saving with no address and no pin works. | ☐ |
| AD6-021 | [built] Edit keeps the client's own phone code and location | Edit client1; change only the full name to "Client One QA"; Save; reopen. | Saved; phone code, phone, country, address and pin unchanged (an update keeps location fields it did not send — S-033 decision 2); password left empty keeps the old password (client can still log in to the app). | ☐ |
| AD6-022 | [built] Deactivate through the form | Edit client3, switch to Inactivated, Save. | List shows "Inactivated"; client3 appears under the Inactive tab. | ☐ |
| AD6-023 | [built] Avatar replaced on edit | Edit client4, pick a new PNG, Save; open the client page. | The new avatar shows (S-033 decision 3: uploads are kept). | ☐ |
| AD6-024 | [built] Unsaved changes guard | Edit client5, type in the name, click Users in the sidebar. | Confirm "You have unsaved changes. Leave this page without saving?"; Cancel keeps the form. | ☐ |
| AD6-025 | [partial] Avatar required by the form only | Create a client without an avatar. | Actual: inline "avatar is required" blocks saving, although the API accepts no avatar. F517. | ☐ |

## D. Delete client

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-026 | [built] Delete a client | List > trash on "QA Client One" > "This client's account will be deleted. Continue?" > Delete. | Toast "deleted successfully"; row removed; counter and tab counts −1; its page now shows not-found. | ☐ |
| AD6-027 | [built] Bulk delete clients | Tick two test clients, "Delete (2)", confirm. | Toast "2 items deleted."; list refreshes. | ☐ |

## E. Wallet transfer (charge / debit) — S-049, FE-25

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-028 | [built] Deposit into a client wallet | client6 page > Wallet > "Transfer Balance" > Type Deposit, Amount 100 > Save. | Toast "wallet charged successfully"; balance +100.00; a new "Deposit" movement (100, before/after) at the top. | ☐ |
| AD6-029 | [built] Withdraw from a client wallet | On client6 (balance ≥100) Transfer Balance > Withdrawal, 40 > Save. | Toast "withdrawal successfully"; balance −40; a "Withdrawal" movement. | ☐ |
| AD6-030 | [built] Withdrawal above the balance is refused (FE-25) | On a client with balance 0.00 (e.g. the new client from AD6-014 before deletion, or any zero-balance client) Transfer > Withdrawal, 10 > Save. | Red toast "User balance is not enough" (ar «رصيد المستخدم لا يكفي»); balance unchanged; no movement added. | ☐ |
| AD6-031 | [built] Two debits at the same time cannot overdraw (FE-25) | Give client7 a balance of exactly 50. Open client7's page in two tabs; in both open Transfer > Withdrawal 50; click Save in both as close together as possible. | One succeeds ("withdrawal successfully"), the other gets "User balance is not enough"; final balance 0.00, never negative; one movement only. | ☐ |
| AD6-032 | [built] Amount boundaries | Transfer > Deposit with: empty; 0; −5; `abc`; 0.5; 1; 10000; 10001. | Empty → "Amount is required"; 0/−5/abc → "The amount must be a number above zero" (form). 0.5 passes the form but the API refuses (min 1) with a red validation toast — F519. 1 and 10000 succeed; 10001 → red toast "may not be greater than 10000" (max charge setting). | ☐ |
| AD6-033 | [built] Type is required | Transfer > leave Type empty, amount 10 > Save. | Inline "Type is required". | ☐ |

## F. Providers list `/providers`

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-034 | [built] List opens | Sidebar > Providers. | Header "Providers" + "Add provider"; tabs All / Active / Inactive with counts; columns Provider, Contact, Country, Orders, Status, actions; 6 seeded providers. | ☐ |
| AD6-035 | [built] Search and filters | Search "provider3"; then clear and filter Country = Saudi Arabia, City = the city of provider1's store. | Search returns provider3; country/city filters show providers whose **store** is in that country/city; chips for each filter; Reset clears them. | ☐ |
| AD6-036 | [built] Status tabs and pagination | Deactivate provider6 via the form (AD6-049); open the Inactive tab. | provider6 listed under Inactive; counts updated. (Pagination at 15 a page applies once >15 providers exist.) | ☐ |

## G. Provider page `/providers/show/:id` (store, wallet, orders, products)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-037 | [built] Provider page content | Open provider1's page. | Account card (avatar, phone, email, country, currency); Store card (store image, name, Open/Closed chip, store phone, store email, city, district, address, directions hint, map); Wallet card with balance and movements (seed deposit and withdrawal); Orders table with pager and Platform commission KPI; Products table with pager. | ☐ |
| AD6-038 | [built] Orders tab of a provider (S-045) | On provider1's page page through Orders. | Each row: #id → order page, client, total + currency, payment, status chip; Previous/Next pager independent from the Products pager. | ☐ |
| AD6-039 | [built] Products tab of a provider | On provider1's page page through Products; click one. | Product name/image and variant count; clicking opens `/products/show/<id>`. | ☐ |
| AD6-040 | [gap] Search inside the provider's products (FE-12) | No search box on the Products section (the page sends no `keyword`). Intended: type part of a product name/description. | Intended: only matching products of this provider (the API now filters by name/description; before it always returned nothing). F512. | ☐ |
| AD6-041 | [built] Provider wallet transfer | provider2 page > Transfer Balance > Deposit 75 > Save; then Withdrawal larger than the balance. | Deposit: toast + balance +75; oversized withdrawal: "User balance is not enough", balance unchanged. | ☐ |
| AD6-042 | [built] Unknown provider | Open `/providers/show/999999`. | Not-found page. | ☐ |

## H. Add / edit provider

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-043 | [built] Create a provider with a store phone (FE-12) | "+" next to Providers. Avatar JPG; Full name "QA Provider One"; Email `qa.provider1@example.com`; phone `513000001`; Country Saudi Arabia; Password `Qa#12345` ×2; Store image JPG; Store name "QA Store"; Store email `qa.store1@example.com`; Store phone `513000002`; Categories: tick two sub-categories; Open on; Store country Saudi Arabia → City → District; address "King Fahd Rd"; directions "Gate 2"; pin on the map; Activated on; Save. | Toast "added successfully"; provider listed first; the provider page shows the store phone **513000002** (not the account phone — before the fix the user phone was copied); both images kept. | ☐ |
| AD6-044 | [built] Required store fields and map pin | Add provider, fill only the account section, Save. | Inline errors on store image, store name, store email, store phone, categories, country, city, district, address, directions; "map location is required" note; nothing sent. City is disabled until a country is chosen and District until a city. | ☐ |
| AD6-045 | [built] Location text boundaries | Address "a" (1 char) → error; "ab" ok; directions 226 chars → API error. | Inline required/length message for 1 char; 2 chars accepted; 226 chars refused by the API with a red validation toast (max 225). | ☐ |
| AD6-046 | [built] Duplicate store phone / email | Create a provider whose store phone equals provider1's store phone, then one whose store email equals provider1's store email. | Red toast "The provider phone has already been taken." / "provider email has already been taken." (wording per locale); nothing created. | ☐ |
| AD6-047 | [built] Only sub-categories are sent | Tick only a main category (all its children ticked automatically) and save; then try a tree where nothing under a main category is ticked. | Sub-category ids are sent; with nothing ticked → "Categories is required" inline. | ☐ |
| AD6-048 | [built] Edit keeps the phone code (FE-12) | Edit provider1; change only the store name to "Store P1 QA"; Save; reopen. | Saved; the account phone still shows `+966 510001000`, country unchanged (an update no longer clears the phone code); password unchanged. | ☐ |
| AD6-049 | [built] Deactivate provider / close store | Edit provider6: Inactivated, store Closed; Save. | List: provider6 Inactivated; provider page: store chip "Closed". | ☐ |
| AD6-050 | [built] Editing a provider deleted meanwhile → not found (FE-12) | Open `/providers/form/<qa provider id>`; in another tab delete that provider (AD6-053); back in the form change the name and Save. | Red toast with the not-found text «لم يتم العثور علي بيانات» (standard not-found; before the fix: 500); nothing created. Opening `/providers/form/999999` directly shows the error card "Couldn't load…" with Retry. | ☐ |
| AD6-051 | [built] Draft for a new provider | Start Add provider, choose country/city/district and categories, leave via the sidebar (confirm), come back. | Draft banner restores the choices (images and passwords are not restored). | ☐ |
| AD6-052 | [partial] Avatar and store image required by the form only | Create a provider without avatar or store image. | Actual: inline "required" errors block saving although the API accepts both as optional. F517. | ☐ |

## I. Delete provider, provider categories, join requests

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-053 | [built] Delete a provider | Providers > trash on "QA Provider One" > "Delete this provider's account permanently? This can't be undone." > Delete. | Toast "deleted successfully"; row removed; provider page now not-found; the provider can no longer sign in to the provider portal. | ☐ |
| AD6-054 | [gap] Remove a main category from a provider | No UI calls `delete_provider_category`. API-level: `POST /api/dashboard/delete_provider_category` with `user_id=<provider1 id>&category_id=<one of its main categories>`. | Intended UI: a remove icon on the provider's categories → that main-category link is removed; its sub-categories stay. F515. | ☐ |
| AD6-055 | [partial] Join requests screen lists every provider | Open `/providers/requests` (URL-only). | Actual: the table lists all providers (active ones too) — it sends `status=pending`, which the API ignores. Expected: only providers waiting for approval. F511. | ☐ |
| AD6-056 | [gap] Accept / reject a join request | On `/providers/requests` click the green accept icon on a row and confirm; on another row click the red reject icon, type "Missing CR", Save. | Intended: the provider becomes active / is refused with the reason. Actual: both call the retired `change-provider-status/{id}`, which the .NET API does not have (empty 404) → accept shows an empty "Sorry!" popup, reject an empty red toast; nothing changes. F511 (AN-7). | ☐ |
| AD6-057 | [gap] Activation switch and delete on join requests | On `/providers/requests` toggle the Activation switch of a row; click its trash icon and confirm. | Intended: activation toggles / provider deleted. Actual: calls to `providers/{id}/toggle-active-user` and `DELETE providers/{id}` (plural) hit no route (empty 404) — the delete shows an empty "Sorry!" popup, the switch flips back or shows an error; the row and its status stay. F511 (AN-5/AN-6). Use the main Providers list instead. | ☐ |

## J. Roles & permissions (FE-1)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-058 | [built] Superadmin and admin full access | As superadmin, then as admin: list/search clients and providers, open pages, create, edit, delete, transfer balance. | Everything succeeds for both roles. | ☐ |
| AD6-059 | [partial] Accountant opens the Clients list | Sign in as accountant; Sidebar > Users. | Intended: the list loads read-only. Actual: the list request is allowed but the Country filter loads `countries_without_pagination` (needs `countries.index`), which is refused, so the accountant is sent to the access-denied page right after the list starts loading. F500. | ☐ |
| AD6-060 | [partial] Accountant opens the Providers list | As accountant, Sidebar > Providers. | Same as AD6-059: the Country and City filter lookups are refused → access-denied page. F500. | ☐ |
| AD6-061 | [built] Accountant opens a client page with wallet and orders | As accountant open `/users/show/<client1 id>` directly (e.g. from an order's client link). | Account, wallet movements and orders load (client.show, wallet.index, client.index allowed). | ☐ |
| AD6-062 | [built] Accountant opens a provider page | As accountant open `/providers/show/<provider1 id>` (e.g. from an order's provider link). | Account, store, wallet, orders and products sections load. Clicking a product in the Products section → access-denied page (no product permission). | ☐ |
| AD6-063 | [partial] Accountant cannot charge a wallet | As accountant on client1's page click "Transfer Balance", Deposit 10, Save. | Actual: the button and dialog are shown (F501); Save lands on the access-denied page; the balance is unchanged (verify by reopening as admin). Expected: the button hidden for the accountant. | ☐ |
| AD6-064 | [partial] Accountant cannot add, edit or delete clients/providers | As accountant: click "Edit" on a client page; open `/users/form`; open `/providers/form`; on the Orders > client link of any order open the client page and use the browser back to the Clients list if it loads (it usually does not, F500) and click a trash icon. | Actual: Edit/Add/trash are visible (F501); each form lands on the access-denied page as soon as its lookups load; a confirmed delete lands on the access-denied page; nothing is changed (check as admin). Expected: controls hidden. | ☐ |

## K. Language & RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-065 | [built] Arabic layout | Switch to Arabic; open the Clients list, a client page and the provider form. | RTL layout; Arabic labels and tabs ("كل العملاء"/Arabic tab names); phone numbers, emails and IBANs stay left-to-right inside the RTL text; map controls usable. | ☐ |
| AD6-066 | [built] Arabic API messages | In Arabic: save a duplicate client email; debit more than the balance; delete a client. | Arabic validation text; «رصيد المستخدم لا يكفي»; «تم الحذف بنجاح». | ☐ |
| AD6-067 | [built] English API messages | In English repeat AD6-066. | "The email has already been taken."; "User balance is not enough"; "deleted successfully". | ☐ |

---

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| AD6-068 | [built] Admin deposit visible in the client app | Deposit 100 into client8's wallet (AD6-028). Sign in to the Flutter app as client8 > Wallet. | Balance +100 and a deposit movement (latest four list + full history). | ☐ |
| AD6-069 | [built] Admin debit visible in the provider portal | Withdraw 20 from provider3's wallet. Sign in to the provider portal as provider3 > Transactions. | Balance −20 and a withdrawal movement. | ☐ |
| AD6-070 | [built] Deactivated / deleted client cannot use the app | Deactivate client9 (or delete a test client); try to sign in to the Flutter app with that account. | Sign-in refused (inactive/deleted account message). | ☐ |
| AD6-071 | [built] Client page orders match the client app | Compare client10's Orders section with "My orders" in the Flutter app as client10. | Same orders, same statuses and totals. | ☐ |
| AD6-072 | [built] Provider store data in the client app | Rename provider1's store (AD6-048) and open provider1's store in the Flutter app. | The app shows the new store name and the store phone. | ☐ |

## Gaps / partials

- **No live UI:** provider products keyword search (AD6-040, F512); remove a provider main category (AD6-054, F515); ban/unban and accept/reject of clients (AD6-008, F516).
- **Live screen calling routes missing in .NET:** `/providers/requests` (URL-only) → `change-provider-status/{id}`, `providers/{id}/toggle-active-user`, `DELETE providers/{id}`; and its `status=pending` is ignored (AD6-055…057, F511; AN-5/6/7).
- **Retired and not carried over (verified absent):** `change-user-status` (AN-8) — no client accept/refuse buttons on the unified-shell list or page.
- **Accountant** cannot actually use the Clients/Providers lists (F500); controls not hidden by role (F501).

## Known limitations (findings)

| ID | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F500 | High | Bug | both | Background lookups the accountant may not call (`countries_without_pagination`, `cities_without_pagination` in the list filters) answer 403 and the axios interceptor sends the user to the access-denied page, so the accountant cannot use the Clients and Providers lists it is entitled to. | AD6-059, AD6-060 |
| F501 | Medium | Missing feature | FE | Permissions never loaded: Add/Edit/Delete/Transfer Balance are shown to every role; refusal only after the click. | AD6-063, AD6-064 |
| F511 | Medium | Bug | FE | `/providers/requests` (URL-only legacy page) calls routes that do not exist (`change-provider-status/{id}`, `providers/{id}/toggle-active-user`, `DELETE providers/{id}`) and lists all providers because `status=pending` is not an API filter. | AD6-055…057 |
| F512 | Low | Missing feature | FE | The provider page's Products section has no search, so the fixed `provider_products?keyword=` (FE-12) is unused. | AD6-040 |
| F515 | Low | Missing feature | FE | `delete_provider_category` has no live UI. | AD6-054 |
| F516 | Low | Missing feature | FE | Banned state (and ban reason) is not shown for clients; no ban/unban or accept/refuse action in the unified shell (the old `change-user-status` calls were retired). | AD6-008 |
| F517 | Low | Design-convention | FE | Forms require fields the API treats as optional: client/provider avatar, provider store image (and, in Coupons, the image, total uses and per-client limit). | AD6-025, AD6-052 |
| F519 | Low | Design-convention | FE | Wallet transfer accepts amounts between 0 and 1 (e.g. 0.5) but the API requires at least 1, so the user gets a server validation toast instead of an inline message. | AD6-032 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/client (keyword, country_id, status, page) | S-033 | AD6-001…007, AD6-059 | PARTIAL (F500 for accountant) |
| GET /api/dashboard/client/{client} | S-033 | AD6-009, AD6-013, AD6-021, AD6-061 | COVERED |
| POST /api/dashboard/client | S-033 | AD6-014…020, AD6-025 | COVERED |
| PUT/PATCH /api/dashboard/client/{client} | S-033 | AD6-021…024 | COVERED |
| DELETE /api/dashboard/client/{client} | S-033 | AD6-026, AD6-027 | COVERED |
| GET /api/dashboard/clients_without_pagination | S-033 | (Orders/Returns filters — AD7) | COVERED |
| GET /api/dashboard/client_orders/{id} | S-044 | AD6-011, AD6-012, AD6-071 | COVERED |
| GET /api/dashboard/provider (keyword, country_id, city_id, status, page) | S-033 | AD6-034…036, AD6-055, AD6-060 | PARTIAL (F500, F511) |
| GET /api/dashboard/provider/{provider} | S-036 | AD6-037, AD6-042, AD6-062 | COVERED |
| POST /api/dashboard/provider (provider_phone) | S-036 | AD6-043…047, AD6-051, AD6-052 | COVERED |
| PUT/PATCH /api/dashboard/provider/{provider} (keeps phone code; missing → 404) | S-036 | AD6-048…050 | COVERED |
| DELETE /api/dashboard/provider/{provider} | S-033 | AD6-053 | COVERED |
| GET /api/dashboard/providers_without_pagination | S-033 | (Products/Orders/Returns filters) | COVERED |
| GET /api/dashboard/provider_orders/{id} | S-045 | AD6-038 | COVERED |
| GET /api/dashboard/provider_products/{id} (+ keyword) | S-036 | AD6-039, AD6-040 | PARTIAL (keyword: GAP, F512) |
| POST /api/dashboard/delete_provider_category | S-033 | AD6-054 | GAP (no live UI) |
| GET /api/dashboard/transactions/{user_id} | S-049 | AD6-010, AD6-037, AD6-061 | COVERED |
| POST /api/dashboard/charge/{user_id} | S-049 | AD6-028…033, AD6-041, AD6-063 | COVERED |
| POST change-provider-status/{id}, providers/{id}/toggle-active-user, DELETE providers/{id} (legacy requests page) | — | AD6-056, AD6-057 | GAP (route missing in .NET; F511) |
| POST change-user-status/{id} | — | AD6-008 | GAP (retired; not called by the unified shell) |
| Lookups GET countries_without_pagination, cities_without_pagination, countries, category_tree, country/{id}/cities, city/{id}/districts | S-016…S-019, S-028 | AD6-004, AD6-035, AD6-043, AD6-059, AD6-060 | PARTIAL (refused for accountant, F500) |
| Dashboard permissions (403 → access-denied page) | FE-1 | AD6-058…064 | PARTIAL (F500, F501) |
