# 10 — Contract reconciliation: frontends vs. Laravel backend (authoritative)

> **Purpose.** Reconcile, endpoint by endpoint and field by field, what the three frontends that must stay unchanged actually call and read against what the Laravel 8 backend actually serves. This is the checklist the .NET rewrite is built and tested against.
> **Hard rule.** Flutter (`D:\Ewan-Flutter\Ewan-Flutter`), Vue Admin (`D:\Ewan-Vue-Admin\Ewan-Vue-Admin`) and Vue Provider (`D:\Ewan-Vue-Provider\Ewan-Vue-Provider`) must need **zero changes**.
> **Read-only.** No project file was modified. Secrets are not reproduced.

## 0. Method, evidence and headline numbers

### 0.1 Ground truth used

| Source | What | How it was used |
|---|---|---|
| `php artisan route:list --json` (Laravel repo, branch `chore/speckit-init`, run 2026-12-04) | **362 routes**: 78 `api/client`, 2 `api/v2/client`, 176 `api/dashboard`, 16 `api/v2/dashboard`, 73 `api/provider`, 5 `api/v2/provider`, 12 web/legacy | The only definition of "a backend route exists". `routes/api/v2/client.php` was checked on **every** Laravel branch (`main`, `release`, `phase2-sprint1-*`, `order-cycle-feature`): all have only `favourites` + `products/{id}/fav`. |
| Vue Admin `src/` @ `73c8eca` (branch `release`) | 526 code files | Import-graph walk from `src/main.ts` (static `import`, lazy `import()` in the router): **321 live / 205 dead** files. URL literals were matched both forward (call sites → route table) and in reverse (route skeleton → call sites), then disputed rows were opened by hand. |
| Vue Provider `src/` @ `78e8a83` (branch `release`) | 463 code files | Same method: **282 live / 181 dead** files. |
| Flutter `lib/` @ `15ae214` (branch `release`; `main` @ `216cc74` compared where relevant) | all `ServerGate` call sites | Every `url:` literal and dynamic URL builder resolved by hand (cart `client/$path`, `_buildUrl` v2 rewrite, pagination `links.next`). |
| Reports 02–09 in this folder | inventories, probes | Used as the starting inventory. **Source wins**: report errors are listed in §0.4. |

"LIVE" means reachable from a routed screen that renders the trigger. "DEAD-UI" means the code is in a live file but the trigger never renders (e.g. a commented table column). "DEAD" means unreachable file or commented code. "URL-only" means routed but not linked from any menu.

### 0.2 Headline numbers

| Bucket | Count | Meaning for .NET |
|---|---|---|
| Backend routes used by live frontend code | **257** | Must be byte/shape-compatible (§1, §3, §7) |
| Backend route used only by older installed app builds | **1** (`GET api/client/products/{id}`) | Must be kept (Flutter `main`-branch builds call it) |
| Backend routes referenced only by dead code | **5** | Port anyway (cheap; §5) |
| Backend routes no frontend calls | **87** | Recommend port all (§5) |
| Web/Blade routes (`/`, `password/*`, `dashboard/login`, `broadcasting/auth`, `test`, …) | **12** | Not part of the API contract; see §5.3 |
| Frontend call patterns with **no** backend route (live code) | Flutter **2** live (+4 dead), Admin **≈60** path templates, Provider **≈75** path templates | All already fail today (404) except where noted in §2; .NET must keep them failing **the same way** (§7 rule 25) |

### 0.3 The five leads from the brief — verdicts

| Lead | Verdict (evidence) |
|---|---|
| (a) `{host}/api/general/attachments` + `multi-attachments` | **No service serves it; it is 404 today.** `VITE_GENERAL_URL` has always been the **same Laravel host** + `/api` (current `.env`: `http://127.0.0.1:8000/api`; committed `release` `.env`: `https://ewan-stg-0fe5245bfb95.herokuapp.com/api`; history: `https://aywan.alqasim.phpv8.aait-d.com/public/api`, the "Alamya delivered version" template). Laravel has no `general` route, controller or attachments table on any branch. **Every** caller (`BaseFile.vue:183-187`, `BaseFileMulti.vue:189-195` without `returnFile`) sits on a screen whose own entity endpoint is also missing (blogs, events, brands, facility, banks, shipping, themes, structure, services, un-goals, home/about/governance CMS, provider-copy admins/users/wholesalers/sliders/countries). The two screens that upload images and *do* work (admin `products/Form.vue:17`, provider `products/Form.vue:11`) use `:returnFile="true"` (file goes inside the entity multipart) and never hit `/api/general`. Provider product-edit previews are URL strings without `id`, so the `/general/attachments/{id}` delete button never renders. **Verdict: template leftover, broken today, no live impact.** |
| (b) Flutter `contributor/fcm_update` | **404 today on every branch** (no `contributor` prefix anywhere in Laravel). Call: `lib/config/firebase_notifications.dart:38-44`, fired at start-up when logged in and the FCM token changed; only `statusCode == 200` is logged and the pref is updated regardless (`:26`). Effect today: refreshed FCM tokens are only stored on the next `login`/`verify`/`register`/`logout`. **Verdict: broken today, silently. .NET may add the route as a pure addition** (§2.1). |
| (c) Admin calls with no route | `DELETE delete_return_order/{id}` (`returned-orders/index.vue:225`), `GET all_transations` (`transactions/index.vue:324`) and `POST charge` (`transactions/charge/Form.vue:87`) are **404 today** (these exist only under `api/client` / `api/provider`; the provider `delete_return_order` is a **POST**). **`DELETE products/images/{id}` is NOT missing**: `routes/api/dashboard.php:120` defines it in v1 (report 07 §6.10 is wrong). It is unreachable in practice because product previews carry no `id`. Also missing: `DELETE feature/{id}/details/{detailId}` via `apiV1` (`products/Form.vue:395`) — unreachable in practice. Full list §2.2. |
| (d) socket.io tickets server | **No ticket backend exists in Laravel**: no `tickets`/`replies`/`ticket_types` tables (only `contacts`), no routes, models or controllers. `BROADCAST_DRIVER` is set but the only channels in `routes/channels.php` are template leftovers (`ma7ta_mobile-*`, referencing a non-existent `App\Models\Chat`). `VITE_BASE_SOCKET_URL` is **undefined** in both portals, so `io(undefined)` connects to the SPA's own origin and retries forever. **Verdict: the tickets module (REST + socket) is non-functional today; nothing to port.** |
| (e) Base URLs | Full host inventory in §6.1. Key fact not in the earlier reports: Flutter **`main`** (the 2025-10 production line) reads its API base URL **at runtime** from Firebase RTDB `aywan-alqasim-default-rtdb …/base_url_client.json` (`BASE_URL = result.data`), whereas `release` hard-codes the herokuapp staging host. The `main` builds can therefore be cut over to .NET by editing that RTDB value. |

### 0.4 Errors and gaps found in reports 02–09 (source wins)

| Report | Claim | Correction |
|---|---|---|
| 07 §6.10 | "`DELETE products/images/{id}` … Laravel defines it in v2" | Defined in **both** v1 (`routes/api/dashboard.php:120`) and v2. Not a missing route. |
| 07 §0.8, §6.10 | 174 "LIVE" admin path templates; only 4 have no Laravel route | ≈60 live admin path templates have **no** route (whole template modules: blogs, events, brands, deals, stories, tickets, contacts, joins, zones, banks, CMS singletons, provider-registration calls on the dashboard prefix, all `toggle-*` URLs, `change-*-status`, …). They are routed screens but 404 today. See §2.2. (04 §4.49 hints at this.) |
| 09 §0 rule 1, §3.4 C10 | Product details is `GET v2/client/products/{id}` | True for `release`, but **that route does not exist in Laravel on any branch** → 404 → the product-details screen fails on `release` builds. `main` builds still call v1 `client/products/{id}`. |
| 09 §1.3 | The RTDB base-URL lookup is a dead path | Dead on `release`/HEAD only. On `main` the RTDB value **is** the base URL. |
| 09 §3.4 C11 / §6 Review | Review `images: array<{url}>` | Backend emits an **object keyed "1","2",…** when non-empty (`ProviderProductRate::getImagesAttribute`, `$arr[$i]` from 1). Flutter `product_detail_reviews.dart:42-43` calls `.map((e)=>…)` on it → TypeError → the **whole reviews call fails** when any review has images (§3.1 F-3). |
| 08 §6.a row 45 | `GET get_categories_features` listed among live endpoints | Function `get_sizes_colors_featuers()` (`products/Form.vue:322`) is **never called**; the call is dead (08 Part II says so). There is no provider route for it either. |
| 03 §5.2 | "Which provider endpoints the Vue portal / Flutter app actually call" unknown | Resolved here: Vue Provider uses 34 v1 + 4 v2 provider routes; Flutter uses none. 39 provider routes have no consumer in scope (§5). |
| 07 §6.3 / §6.5 | `POST categories/{id}/toggle-active-item`, `toggle-latest-category`, `slider/{id}/toggle-active-item` are LIVE | The switches are inside `<!-- -->` (`components/cards/Categories/Category.vue:~80-95`, `components/cards/SliderCard.vue:20-30`): DEAD-UI. (They would 404 anyway: the backend resource is `category`, and no toggle routes exist.) |
| 02 §2.5 / gotcha 16 | (correct) GET carts with no cart → 500 | Confirmed in source (`Client/Cart/CartController.php:22-25`); listed as F-8 because it hits every first-time guest cart view. |
| 07 §2.1 / 08 §2.1 | apiV1/apiV2 auth | Confirmed: admin `api.ts` reads `token_ewan_admin` (never written) and provider `api.ts` sets no header; both inherit `Authorization` only via the axios-defaults snapshot at first import. The .NET side needs nothing special, but a stale token after re-login must still get a plain 401. |

---

## 1. Master endpoint matrix (one row per backend route)

Legend: **Flutter** = `ewan_client` `release` build (IDs refer to 09 §3). **Admin/Provider** = live Vue code (file:line where useful). **Status**: LIVE · LIVE (legacy app builds) · DEAD-CODE ONLY · UNUSED · WEB. Method shown is the route method; when a frontend reaches it through `_method` spoofing, the cell says so. Report references are per group header (02/03/04 = backend contract, 07/08/09 = consumer contract).

#### `web (non-API)` (refs: 06 §2.2)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 1 | GET | `/` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 2 | GET | `activate/{confirmationCode}` | — | — | — | **WEB (non-API, Blade/legacy)** |

#### `api/client` (refs: 02 §1/§4, 09 §3)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 3 | GET | `api/client/about` | LIVE (S1 static_pages/view.dart:30) | — | — | **LIVE** |
| 4 | POST | `api/client/add_phone` | LIVE (A15) | — | — | **LIVE** |
| 5 | GET | `api/client/addresses` | LIVE (D2) | — | — | **LIVE** |
| 6 | POST | `api/client/addresses` | LIVE (D1 create) | — | — | **LIVE** |
| 7 | POST | `api/client/addresses/{address_id}/is_default` | LIVE (D3) | — | — | **LIVE** |
| 8 | GET | `api/client/addresses/{address}` | — | — | — | **UNUSED** |
| 9 | PUT|PATCH | `api/client/addresses/{address}` | LIVE (D1 edit = POST + `_method=put`) | — | — | **LIVE** |
| 10 | DELETE | `api/client/addresses/{address}` | LIVE (D4) | — | — | **LIVE** |
| 11 | GET | `api/client/all_cities` | LIVE (R2) | — | — | **LIVE** |
| 12 | GET | `api/client/all_transations` | LIVE (P2) | — | — | **LIVE** |
| 13 | GET | `api/client/carts` | LIVE (K1 = POST + `_method=GET`) | — | — | **LIVE** |
| 14 | POST | `api/client/carts` | LIVE (K2 = POST + `_method=POST`) | — | — | **LIVE** |
| 15 | DELETE | `api/client/carts` | — | — | — | **UNUSED** |
| 16 | POST | `api/client/carts/reorder/{order_id}` | LIVE (K6) | — | — | **LIVE** |
| 17 | PUT | `api/client/carts/update_count` | LIVE (K3 = POST + `_method=PUT`) | — | — | **LIVE** |
| 18 | DELETE | `api/client/carts/{item_id}` | LIVE (K4 = POST + `_method=DELETE`) | — | — | **LIVE** |
| 19 | GET | `api/client/categories/{id}` | LIVE (R3) | — | — | **LIVE** |
| 20 | GET | `api/client/category/{category_id}/filter` | LIVE (C7) | — | — | **LIVE** |
| 21 | GET | `api/client/category/{id}/products` | LIVE (C4/C5) | — | — | **LIVE** |
| 22 | POST | `api/client/charge` | LIVE (P3) | — | — | **LIVE** |
| 23 | POST | `api/client/check_code` | LIVE (A3) | — | — | **LIVE** |
| 24 | POST | `api/client/check_coupon` | LIVE (K5) | — | — | **LIVE** |
| 25 | GET | `api/client/clear_search_history` | LIVE (C13) | — | — | **LIVE** |
| 26 | GET | `api/client/contact` | LIVE (S2) | — | — | **LIVE** |
| 27 | POST | `api/client/contact` | LIVE (S3) | — | — | **LIVE** |
| 28 | GET | `api/client/count_of_values` | LIVE (R4) | — | — | **LIVE** |
| 29 | GET | `api/client/countries` | LIVE (R1) | — | — | **LIVE** |
| 30 | GET | `api/client/country/{country_id}/cities` | LIVE (R2) | — | — | **LIVE** |
| 31 | GET | `api/client/coupons` | LIVE (S4) | — | — | **LIVE** |
| 32 | DELETE | `api/client/delete_all_notifications` | — | — | — | **UNUSED** |
| 33 | DELETE | `api/client/delete_my_account` | LIVE (A13) | — | — | **LIVE** |
| 34 | POST | `api/client/edit_number` | LIVE (A5) | — | — | **LIVE** |
| 35 | POST | `api/client/edit_password` | LIVE (A17) | — | — | **LIVE** |
| 36 | GET | `api/client/favourites` | LIVE (W1) | — | — | **LIVE** |
| 37 | POST | `api/client/forgot_password` | LIVE (A6) | — | — | **LIVE** |
| 38 | GET | `api/client/get_categories` | LIVE (R3, also `?provider_id=` baked into path) | — | — | **LIVE** |
| 39 | GET | `api/client/get_search_history` | LIVE (C12) | — | — | **LIVE** |
| 40 | GET | `api/client/home` | LIVE (C1) | — | — | **LIVE** |
| 41 | POST | `api/client/is_allow_notification` | LIVE (A11) | — | — | **LIVE** |
| 42 | POST | `api/client/login` | LIVE (A8) | — | — | **LIVE** |
| 43 | POST | `api/client/logout` | LIVE (A10) | — | — | **LIVE** |
| 44 | GET | `api/client/main_category` | LIVE (R3 stepper) | — | — | **LIVE** |
| 45 | GET | `api/client/my_rates` | LIVE (V2) | — | — | **LIVE** |
| 46 | GET | `api/client/notifications` | LIVE (N1/N2) | — | — | **LIVE** |
| 47 | GET | `api/client/notifications/unread_notifications_count` | — | — | — | **UNUSED** |
| 48 | GET | `api/client/notifications/{notification}` | LIVE (N3, GET marks read) | — | — | **LIVE** |
| 49 | DELETE | `api/client/notifications/{notification}` | LIVE (N4) | — | — | **LIVE** |
| 50 | POST | `api/client/orders` | LIVE (K7) | — | — | **LIVE** |
| 51 | GET | `api/client/orders` | LIVE (O1/O2) | — | — | **LIVE** |
| 52 | POST | `api/client/orders/cancel_order/{order_id}` | LIVE (O3) | — | — | **LIVE** |
| 53 | GET | `api/client/orders/{id}` | LIVE (O4) | — | — | **LIVE** |
| 54 | POST | `api/client/orders/{id}/is_payment` | LIVE (K8) | — | — | **LIVE** |
| 55 | GET | `api/client/policy` | LIVE (S1) | — | — | **LIVE** |
| 56 | GET | `api/client/products/search` | LIVE (C6) | — | — | **LIVE** |
| 57 | GET | `api/client/products/{id}` | LEGACY BUILDS ONLY: `main` (2025-10-06) calls it; `release` HEAD calls `v2/client/products/{id}` instead (C10) | — | — | **LIVE (legacy app builds)** |
| 58 | POST | `api/client/products/{provider_product_detail_id}/fav` | LIVE (W2) | — | — | **LIVE** |
| 59 | GET | `api/client/profile` | — | — | — | **UNUSED** |
| 60 | POST | `api/client/profile` | LIVE (A14) | — | — | **LIVE** |
| 61 | GET | `api/client/provider/{user}/category/{category}/products` | — | — | — | **UNUSED** |
| 62 | GET | `api/client/provider_categories/{provider_id}` | — | — | — | **UNUSED** |
| 63 | GET | `api/client/providers` | LIVE (C2) | — | — | **LIVE** |
| 64 | GET | `api/client/providers/{user}` | LIVE (C3) | — | — | **LIVE** |
| 65 | GET | `api/client/rate_titles` | LIVE (V3) | — | — | **LIVE** |
| 66 | POST | `api/client/rates` | LIVE (V1) | — | — | **LIVE** |
| 67 | GET | `api/client/rates/show/{rate_id}` | — | — | — | **UNUSED** |
| 68 | GET | `api/client/rates/{provider_product_detail_id}` | LIVE (C11) | — | — | **LIVE** |
| 69 | POST | `api/client/register` | LIVE (A1) | — | — | **LIVE** |
| 70 | GET | `api/client/reject_reasons` | LIVE (O6) | — | — | **LIVE** |
| 71 | POST | `api/client/resend_code` | LIVE (A4) | — | — | **LIVE** |
| 72 | POST | `api/client/reset_password` | LIVE (A7) | — | — | **LIVE** |
| 73 | POST | `api/client/return_orders` | LIVE (O5) | — | — | **LIVE** |
| 74 | GET | `api/client/return_policy` | — | — | — | **UNUSED** |
| 75 | GET | `api/client/terms` | LIVE (S1) | — | — | **LIVE** |
| 76 | POST | `api/client/update_lang` | LIVE (A12) | — | — | **LIVE** |
| 77 | POST | `api/client/verify` | LIVE (A2) | — | — | **LIVE** |
| 78 | POST | `api/client/verify_phone` | LIVE (A16) | — | — | **LIVE** |
| 79 | GET | `api/client/wallet_transations` | LIVE (P1) | — | — | **LIVE** |
| 80 | POST | `api/client/withdrawals` | LIVE (P4) | — | — | **LIVE** |

#### `api/dashboard` (refs: 04 §1/§2, 07 §6)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 81 | GET | `api/dashboard/about` | — | LIVE settings/about list | — | **LIVE** |
| 82 | POST | `api/dashboard/about` | — | LIVE settings/about create | — | **LIVE** |
| 83 | GET | `api/dashboard/about/{about}` | — | LIVE settings/about edit-load | — | **LIVE** |
| 84 | PUT|PATCH | `api/dashboard/about/{about}` | — | LIVE settings/about update (POST+`_method=PUT`) | — | **LIVE** |
| 85 | DELETE | `api/dashboard/about/{about}` | — | LIVE settings/about delete | — | **LIVE** |
| 86 | GET | `api/dashboard/admin_side_bar` | — | — | — | **UNUSED** |
| 87 | GET | `api/dashboard/all_reject_reason` | — | — | — | **UNUSED** |
| 88 | GET | `api/dashboard/category` | — | LIVE categories, sub-categories list | — | **LIVE** |
| 89 | POST | `api/dashboard/category` | — | LIVE categories, sub-categories create | — | **LIVE** |
| 90 | GET | `api/dashboard/category/{category}` | — | LIVE categories, sub-categories edit-load | — | **LIVE** |
| 91 | PUT|PATCH | `api/dashboard/category/{category}` | — | LIVE categories, sub-categories update (POST+`_method=PUT`) | — | **LIVE** |
| 92 | DELETE | `api/dashboard/category/{category}` | — | LIVE categories, sub-categories delete | — | **LIVE** |
| 93 | GET | `api/dashboard/category/{id}/get_root` | — | — | — | **UNUSED** |
| 94 | GET | `api/dashboard/category/{id}/products` | — | LIVE sliders/Form.vue:48 (select) | — | **LIVE** |
| 95 | GET | `api/dashboard/category_tree` | — | LIVE (6 sites) | — | **LIVE** |
| 96 | POST | `api/dashboard/change_password` | — | LIVE profile/Password.vue:61 | — | **LIVE** |
| 97 | POST | `api/dashboard/change_status/{Withdrawal_request_id}` | — | LIVE withdrawals/index.vue:605,630 (orders/returned/rates copies are DEAD-UI) | — | **LIVE** |
| 98 | POST | `api/dashboard/charge/{user_id}` | — | LIVE providers/users show (TransactionsDetails.vue:127, UserDetails.vue:499) | — | **LIVE** |
| 99 | GET | `api/dashboard/cities` | — | LIVE settings/cities list | — | **LIVE** |
| 100 | POST | `api/dashboard/cities` | — | LIVE settings/cities create | — | **LIVE** |
| 101 | GET | `api/dashboard/cities/{city}` | — | LIVE settings/cities edit-load | — | **LIVE** |
| 102 | PUT|PATCH | `api/dashboard/cities/{city}` | — | LIVE settings/cities update (POST+`_method=PUT`) | — | **LIVE** |
| 103 | DELETE | `api/dashboard/cities/{city}` | — | LIVE settings/cities delete | — | **LIVE** |
| 104 | GET | `api/dashboard/cities_without_pagination` | — | LIVE | — | **LIVE** |
| 105 | GET | `api/dashboard/city/{city}/districts` | — | LIVE | — | **LIVE** |
| 106 | GET | `api/dashboard/client` | — | LIVE users list | — | **LIVE** |
| 107 | POST | `api/dashboard/client` | — | LIVE users create | — | **LIVE** |
| 108 | GET | `api/dashboard/client/{client}` | — | LIVE users edit-load | — | **LIVE** |
| 109 | PUT|PATCH | `api/dashboard/client/{client}` | — | LIVE users update (POST+`_method=PUT`) | — | **LIVE** |
| 110 | DELETE | `api/dashboard/client/{client}` | — | LIVE users delete | — | **LIVE** |
| 111 | GET | `api/dashboard/client_orders/{id}` | — | LIVE users/Show.vue:111 | — | **LIVE** |
| 112 | GET | `api/dashboard/clients_without_pagination` | — | LIVE | — | **LIVE** |
| 113 | GET | `api/dashboard/color` | — | LIVE colors list | — | **LIVE** |
| 114 | POST | `api/dashboard/color` | — | LIVE colors create | — | **LIVE** |
| 115 | GET | `api/dashboard/color/{color}` | — | LIVE colors edit-load | — | **LIVE** |
| 116 | PUT|PATCH | `api/dashboard/color/{color}` | — | LIVE colors update (POST+`_method=PUT`) | — | **LIVE** |
| 117 | DELETE | `api/dashboard/color/{color}` | — | LIVE colors delete | — | **LIVE** |
| 118 | GET | `api/dashboard/colors_without_pagination` | — | — | — | **UNUSED** |
| 119 | GET | `api/dashboard/countries` | — | LIVE settings/countries list | — | **LIVE** |
| 120 | POST | `api/dashboard/countries` | — | LIVE settings/countries create | — | **LIVE** |
| 121 | GET | `api/dashboard/countries/{country}` | — | LIVE settings/countries edit-load | — | **LIVE** |
| 122 | PUT|PATCH | `api/dashboard/countries/{country}` | — | LIVE settings/countries update (POST+`_method=PUT`) | — | **LIVE** |
| 123 | DELETE | `api/dashboard/countries/{country}` | — | LIVE settings/countries delete | — | **LIVE** |
| 124 | GET | `api/dashboard/countries_without_pagination` | — | LIVE | — | **LIVE** |
| 125 | GET | `api/dashboard/country/{country}/cities` | — | LIVE | — | **LIVE** |
| 126 | GET | `api/dashboard/coupon` | — | LIVE coupons list | — | **LIVE** |
| 127 | POST | `api/dashboard/coupon` | — | LIVE coupons create | — | **LIVE** |
| 128 | GET | `api/dashboard/coupon/{coupon}` | — | LIVE coupons edit-load | — | **LIVE** |
| 129 | PUT|PATCH | `api/dashboard/coupon/{coupon}` | — | LIVE coupons update (POST+`_method=PUT`) | — | **LIVE** |
| 130 | DELETE | `api/dashboard/coupon/{coupon}` | — | LIVE coupons delete | — | **LIVE** |
| 131 | POST | `api/dashboard/delete_provider_category` | — | — | — | **UNUSED** |
| 132 | GET | `api/dashboard/districts` | — | LIVE settings/districts list | — | **LIVE** |
| 133 | POST | `api/dashboard/districts` | — | LIVE settings/districts create | — | **LIVE** |
| 134 | GET | `api/dashboard/districts/{district}` | — | LIVE settings/districts edit-load | — | **LIVE** |
| 135 | PUT|PATCH | `api/dashboard/districts/{district}` | — | LIVE settings/districts update (POST+`_method=PUT`) | — | **LIVE** |
| 136 | DELETE | `api/dashboard/districts/{district}` | — | LIVE settings/districts delete | — | **LIVE** |
| 137 | GET | `api/dashboard/districts_without_pagination` | — | — | — | **UNUSED** |
| 138 | GET | `api/dashboard/feature` | — | LIVE features list | — | **LIVE** |
| 139 | POST | `api/dashboard/feature` | — | LIVE features create | — | **LIVE** |
| 140 | GET | `api/dashboard/feature/{feature}` | — | LIVE features edit-load | — | **LIVE** |
| 141 | PUT|PATCH | `api/dashboard/feature/{feature}` | — | LIVE features update (POST+`_method=PUT`) | — | **LIVE** |
| 142 | DELETE | `api/dashboard/feature/{feature}` | — | LIVE features delete | — | **LIVE** |
| 143 | POST | `api/dashboard/feature/{feature}/values` | — | — | — | **UNUSED** |
| 144 | DELETE | `api/dashboard/feature/{feature}/values/{value}` | — | LIVE features/Form.vue:291 | — | **LIVE** |
| 145 | GET | `api/dashboard/get_all_category` | — | LIVE | — | **LIVE** |
| 146 | GET | `api/dashboard/get_all_main_category` | — | LIVE sliders/Form.vue:44 | — | **LIVE** |
| 147 | GET | `api/dashboard/get_categories_features` | — | LIVE (apiV1) products/Form.vue:449 | — | **LIVE** |
| 148 | GET | `api/dashboard/get_my_control_permissions` | — | — | — | **UNUSED** |
| 149 | GET | `api/dashboard/get_my_permissions` | — | — | — | **UNUSED** |
| 150 | POST | `api/dashboard/login` | — | LIVE auth/Login.vue:94 (JSON) | — | **LIVE** |
| 151 | POST | `api/dashboard/logout` | — | LIVE ProfileMenu.vue:77 | — | **LIVE** |
| 152 | GET | `api/dashboard/managers` | — | LIVE admins list | — | **LIVE** |
| 153 | POST | `api/dashboard/managers` | — | LIVE admins create | — | **LIVE** |
| 154 | GET | `api/dashboard/managers/{manager}` | — | LIVE admins edit-load | — | **LIVE** |
| 155 | PUT|PATCH | `api/dashboard/managers/{manager}` | — | LIVE admins update (POST+`_method=PUT`) | — | **LIVE** |
| 156 | DELETE | `api/dashboard/managers/{manager}` | — | LIVE admins delete | — | **LIVE** |
| 157 | GET | `api/dashboard/managers/{manager}/active` | — | — | — | **UNUSED** |
| 158 | GET | `api/dashboard/managers_without_pagination` | — | — | — | **UNUSED** |
| 159 | GET | `api/dashboard/notifications` | — | LIVE store/app.ts:36 + notifications page | — | **LIVE** |
| 160 | POST | `api/dashboard/notifications` | — | LIVE notifications/Form.vue:147 | — | **LIVE** |
| 161 | GET | `api/dashboard/notifications/{notification}` | — | LIVE (marks read) | — | **LIVE** |
| 162 | DELETE | `api/dashboard/notifications/{notification}` | — | LIVE | — | **LIVE** |
| 163 | GET | `api/dashboard/orders` | — | LIVE orders/index.vue:682 | — | **LIVE** |
| 164 | GET | `api/dashboard/orders/{order}` | — | LIVE orders/Show.vue:66 | — | **LIVE** |
| 165 | DELETE | `api/dashboard/orders/{order}` | — | LIVE | — | **LIVE** |
| 166 | GET | `api/dashboard/permission` | — | LIVE permissions list | — | **LIVE** |
| 167 | POST | `api/dashboard/permission` | — | LIVE permissions create | — | **LIVE** |
| 168 | GET | `api/dashboard/permission/{permission}` | — | LIVE permissions edit-load | — | **LIVE** |
| 169 | PUT|PATCH | `api/dashboard/permission/{permission}` | — | LIVE permissions update (POST+`_method=PUT`) | — | **LIVE** |
| 170 | DELETE | `api/dashboard/permission/{permission}` | — | LIVE permissions delete | — | **LIVE** |
| 171 | GET | `api/dashboard/permission_category` | — | LIVE permission-categories list | — | **LIVE** |
| 172 | POST | `api/dashboard/permission_category` | — | LIVE permission-categories create | — | **LIVE** |
| 173 | GET | `api/dashboard/permission_category/{permission_category}` | — | LIVE permission-categories edit-load | — | **LIVE** |
| 174 | PUT|PATCH | `api/dashboard/permission_category/{permission_category}` | — | LIVE permission-categories update (POST+`_method=PUT`) | — | **LIVE** |
| 175 | DELETE | `api/dashboard/permission_category/{permission_category}` | — | LIVE permission-categories delete | — | **LIVE** |
| 176 | GET | `api/dashboard/permission_category_not_paginated` | — | LIVE | — | **LIVE** |
| 177 | GET | `api/dashboard/permission_label` | — | LIVE permission-labels list | — | **LIVE** |
| 178 | POST | `api/dashboard/permission_label` | — | LIVE permission-labels create | — | **LIVE** |
| 179 | GET | `api/dashboard/permission_label/{permission_label}` | — | LIVE permission-labels edit-load | — | **LIVE** |
| 180 | PUT|PATCH | `api/dashboard/permission_label/{permission_label}` | — | LIVE permission-labels update (POST+`_method=PUT`) | — | **LIVE** |
| 181 | DELETE | `api/dashboard/permission_label/{permission_label}` | — | LIVE permission-labels delete | — | **LIVE** |
| 182 | GET | `api/dashboard/permission_label_not_paginated` | — | LIVE | — | **LIVE** |
| 183 | GET | `api/dashboard/permission_not_paginated` | — | DEAD (commented store/auth.ts:31) | — | **DEAD-CODE ONLY** |
| 184 | GET | `api/dashboard/privacy` | — | LIVE settings/privacy list | — | **LIVE** |
| 185 | POST | `api/dashboard/privacy` | — | LIVE settings/privacy create | — | **LIVE** |
| 186 | GET | `api/dashboard/privacy/{privacy}` | — | LIVE settings/privacy edit-load | — | **LIVE** |
| 187 | PUT|PATCH | `api/dashboard/privacy/{privacy}` | — | LIVE settings/privacy update (POST+`_method=PUT`) | — | **LIVE** |
| 188 | DELETE | `api/dashboard/privacy/{privacy}` | — | LIVE settings/privacy delete | — | **LIVE** |
| 189 | GET | `api/dashboard/products` | — | LIVE v1 list products/index.vue:567 | — | **LIVE** |
| 190 | POST | `api/dashboard/products` | — | — | — | **UNUSED** |
| 191 | DELETE | `api/dashboard/products/images/{image}` | — | DEAD in practice (BaseFileMulti deleteUrl, previews never carry `id`) | — | **DEAD-CODE ONLY** |
| 192 | GET | `api/dashboard/products/{product}` | — | LIVE products/Show.vue:200 | — | **LIVE** |
| 193 | PUT|PATCH | `api/dashboard/products/{product}` | — | — | — | **UNUSED** |
| 194 | DELETE | `api/dashboard/products/{product}` | — | LIVE Deleter (ProductsList.vue:88, products/index.vue:218) | — | **LIVE** |
| 195 | DELETE | `api/dashboard/products/{product}/details/{detail}` | — | — | — | **UNUSED** |
| 196 | PATCH | `api/dashboard/products/{product}/details/{detail}` | — | — | — | **UNUSED** |
| 197 | GET | `api/dashboard/products_without_paginate` | — | — | — | **UNUSED** |
| 198 | GET | `api/dashboard/profile` | — | LIVE store/auth.ts:24 | — | **LIVE** |
| 199 | GET | `api/dashboard/provider` | — | LIVE providers list | — | **LIVE** |
| 200 | POST | `api/dashboard/provider` | — | LIVE providers create | — | **LIVE** |
| 201 | GET | `api/dashboard/provider/{provider}` | — | LIVE providers edit-load | — | **LIVE** |
| 202 | PUT|PATCH | `api/dashboard/provider/{provider}` | — | LIVE providers update (POST+`_method=PUT`) | — | **LIVE** |
| 203 | DELETE | `api/dashboard/provider/{provider}` | — | LIVE providers delete | — | **LIVE** |
| 204 | GET | `api/dashboard/provider_orders/{id}` | — | LIVE | — | **LIVE** |
| 205 | GET | `api/dashboard/provider_products/{id}` | — | LIVE | — | **LIVE** |
| 206 | GET | `api/dashboard/providers_without_pagination` | — | LIVE | — | **LIVE** |
| 207 | GET | `api/dashboard/rate_titles` | — | — | — | **UNUSED** |
| 208 | POST | `api/dashboard/rate_titles` | — | — | — | **UNUSED** |
| 209 | GET | `api/dashboard/rate_titles/{rate_title}` | — | — | — | **UNUSED** |
| 210 | PUT|PATCH | `api/dashboard/rate_titles/{rate_title}` | — | — | — | **UNUSED** |
| 211 | DELETE | `api/dashboard/rate_titles/{rate_title}` | — | — | — | **UNUSED** |
| 212 | GET | `api/dashboard/rates` | — | LIVE rates/index.vue:486 | — | **LIVE** |
| 213 | GET | `api/dashboard/rates/{rate}` | — | — | — | **UNUSED** |
| 214 | DELETE | `api/dashboard/rates/{rate}` | — | DEAD-UI (actions column commented, rates/index.vue:349) | — | **DEAD-CODE ONLY** |
| 215 | GET | `api/dashboard/reject_reason` | — | LIVE cancel-reasons list | — | **LIVE** |
| 216 | POST | `api/dashboard/reject_reason` | — | LIVE cancel-reasons create | — | **LIVE** |
| 217 | GET | `api/dashboard/reject_reason/{reject_reason}` | — | LIVE cancel-reasons edit-load | — | **LIVE** |
| 218 | PUT|PATCH | `api/dashboard/reject_reason/{reject_reason}` | — | LIVE cancel-reasons update (POST+`_method=PUT`) | — | **LIVE** |
| 219 | DELETE | `api/dashboard/reject_reason/{reject_reason}` | — | LIVE cancel-reasons delete | — | **LIVE** |
| 220 | GET | `api/dashboard/return_orders` | — | LIVE | — | **LIVE** |
| 221 | GET | `api/dashboard/return_orders/{return_order}` | — | LIVE | — | **LIVE** |
| 222 | GET | `api/dashboard/role` | — | LIVE roles list | — | **LIVE** |
| 223 | POST | `api/dashboard/role` | — | LIVE roles create | — | **LIVE** |
| 224 | GET | `api/dashboard/role/{role}` | — | LIVE roles edit-load | — | **LIVE** |
| 225 | PUT|PATCH | `api/dashboard/role/{role}` | — | LIVE roles update (POST+`_method=PUT`) | — | **LIVE** |
| 226 | DELETE | `api/dashboard/role/{role}` | — | LIVE roles delete | — | **LIVE** |
| 227 | GET | `api/dashboard/role_not_paginated` | — | LIVE | — | **LIVE** |
| 228 | GET | `api/dashboard/settings` | — | LIVE | — | **LIVE** |
| 229 | POST | `api/dashboard/settings` | — | LIVE (JSON) | — | **LIVE** |
| 230 | GET | `api/dashboard/size` | — | LIVE sizes list | — | **LIVE** |
| 231 | POST | `api/dashboard/size` | — | LIVE sizes create | — | **LIVE** |
| 232 | GET | `api/dashboard/size/{size}` | — | LIVE sizes edit-load | — | **LIVE** |
| 233 | PUT|PATCH | `api/dashboard/size/{size}` | — | LIVE sizes update (POST+`_method=PUT`) | — | **LIVE** |
| 234 | DELETE | `api/dashboard/size/{size}` | — | LIVE sizes delete | — | **LIVE** |
| 235 | GET | `api/dashboard/sizes_without_pagination` | — | — | — | **UNUSED** |
| 236 | GET | `api/dashboard/slider` | — | LIVE sliders (v1, not v2) list | — | **LIVE** |
| 237 | POST | `api/dashboard/slider` | — | LIVE sliders (v1, not v2) create | — | **LIVE** |
| 238 | GET | `api/dashboard/slider/{slider}` | — | LIVE sliders (v1, not v2) edit-load | — | **LIVE** |
| 239 | PUT|PATCH | `api/dashboard/slider/{slider}` | — | LIVE sliders (v1, not v2) update (POST+`_method=PUT`) | — | **LIVE** |
| 240 | DELETE | `api/dashboard/slider/{slider}` | — | LIVE sliders (v1, not v2) delete | — | **LIVE** |
| 241 | GET | `api/dashboard/statistics` | — | LIVE views/Home.vue:164 | — | **LIVE** |
| 242 | GET | `api/dashboard/terms` | — | LIVE settings/terms list | — | **LIVE** |
| 243 | POST | `api/dashboard/terms` | — | LIVE settings/terms create | — | **LIVE** |
| 244 | GET | `api/dashboard/terms/{term}` | — | LIVE settings/terms edit-load | — | **LIVE** |
| 245 | PUT|PATCH | `api/dashboard/terms/{term}` | — | LIVE settings/terms update (POST+`_method=PUT`) | — | **LIVE** |
| 246 | DELETE | `api/dashboard/terms/{term}` | — | LIVE settings/terms delete | — | **LIVE** |
| 247 | GET | `api/dashboard/transactions/{user_id}` | — | LIVE | — | **LIVE** |
| 248 | GET | `api/dashboard/unread-notification-count` | — | — | — | **UNUSED** |
| 249 | POST | `api/dashboard/update_profile` | — | LIVE profile/Account.vue:110 | — | **LIVE** |
| 250 | GET | `api/dashboard/users` | — | DEAD (orphan joins/Form.vue, transactions/Form.vue) | — | **DEAD-CODE ONLY** |
| 251 | GET | `api/dashboard/withdrawals` | — | LIVE withdrawals/index.vue:560 | — | **LIVE** |
| 252 | POST | `api/dashboard/withdrawals` | — | LIVE transactions/withdrawals/Form.vue:117 -> **500 today** (method missing) | — | **LIVE** |
| 253 | GET | `api/dashboard/withdrawals/{withdrawal}` | — | — | — | **UNUSED** |
| 254 | PUT|PATCH | `api/dashboard/withdrawals/{withdrawal}` | — | — | — | **UNUSED** |
| 255 | DELETE | `api/dashboard/withdrawals/{withdrawal}` | — | DEAD-UI (commented Deleter withdrawals/index.vue:266) | — | **DEAD-CODE ONLY** |
| 256 | POST | `api/dashboard/{notification}/read_notification` | — | — | — | **UNUSED** |

#### `api/provider` (refs: 03 §1/§2, 08 §6)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 257 | GET | `api/provider/about` | — | — | — | **UNUSED** |
| 258 | POST | `api/provider/add_phone` | — | — | — | **UNUSED** |
| 259 | GET | `api/provider/all_transations` | — | — | LIVE transactions/index.vue:324 | **LIVE** |
| 260 | GET | `api/provider/categories/{category_id?}` | — | — | LIVE (no id: categories list/filter tree/selects; with id: DEAD categories1, sub-categories) | **LIVE** |
| 261 | GET | `api/provider/category/{category_id}/filter` | — | — | — | **UNUSED** |
| 262 | GET | `api/provider/category/{category_id}/products` | — | — | — | **UNUSED** |
| 263 | GET | `api/provider/category_tree` | — | — | LIVE auth/Details.vue:191 | **LIVE** |
| 264 | POST | `api/provider/change_return_status/{item_id}` | — | — | — | **UNUSED** |
| 265 | POST | `api/provider/change_status/{order_id}` | — | — | LIVE orders/index.vue:508,530 (JSON) | **LIVE** |
| 266 | POST | `api/provider/charge` | — | — | LIVE transactions/charge/Form.vue:87 | **LIVE** |
| 267 | POST | `api/provider/check_code` | — | — | LIVE | **LIVE** |
| 268 | GET | `api/provider/city/{city_id}/districts` | — | — | LIVE | **LIVE** |
| 269 | GET | `api/provider/clear_search_history` | — | — | — | **UNUSED** |
| 270 | GET | `api/provider/contact` | — | — | — | **UNUSED** |
| 271 | POST | `api/provider/contact` | — | — | — | **UNUSED** |
| 272 | GET | `api/provider/count_of_values` | — | — | — | **UNUSED** |
| 273 | GET | `api/provider/countries` | — | — | LIVE (BasePhone etc.) | **LIVE** |
| 274 | GET | `api/provider/country/{country_id}/cities` | — | — | LIVE | **LIVE** |
| 275 | DELETE | `api/provider/delete_all_notifications` | — | — | — | **UNUSED** |
| 276 | DELETE | `api/provider/delete_my_account` | — | — | — | **UNUSED** |
| 277 | POST | `api/provider/delete_return_order/{id}` | — | — | — | **UNUSED** |
| 278 | POST | `api/provider/edit_number` | — | — | LIVE | **LIVE** |
| 279 | POST | `api/provider/edit_password` | — | — | LIVE profile/Password.vue:60 | **LIVE** |
| 280 | POST | `api/provider/first_step_for_register` | — | — | LIVE | **LIVE** |
| 281 | POST | `api/provider/forgot_password` | — | — | LIVE | **LIVE** |
| 282 | GET | `api/provider/get_search_history` | — | — | — | **UNUSED** |
| 283 | GET | `api/provider/home` | — | — | LIVE views/Home.vue:166 | **LIVE** |
| 284 | POST | `api/provider/is_allow_notification` | — | — | — | **UNUSED** |
| 285 | POST | `api/provider/login` | — | — | LIVE (JSON) auth/Login.vue:84 | **LIVE** |
| 286 | POST | `api/provider/logout` | — | — | LIVE | **LIVE** |
| 287 | GET | `api/provider/my_rates` | — | — | — | **UNUSED** |
| 288 | GET | `api/provider/notifications` | — | — | LIVE store/app.ts:36 (polled on every route change) | **LIVE** |
| 289 | GET | `api/provider/notifications/{notification}` | — | — | LIVE | **LIVE** |
| 290 | DELETE | `api/provider/notifications/{notification}` | — | — | LIVE | **LIVE** |
| 291 | GET | `api/provider/orders` | — | — | LIVE orders/index.vue:469 | **LIVE** |
| 292 | POST | `api/provider/orders` | — | — | — | **UNUSED** |
| 293 | GET | `api/provider/orders/{order}` | — | — | LIVE orders/Show.vue:66 | **LIVE** |
| 294 | PUT|PATCH | `api/provider/orders/{order}` | — | — | — | **UNUSED** |
| 295 | DELETE | `api/provider/orders/{order}` | — | — | — | **UNUSED** |
| 296 | GET | `api/provider/own_products` | — | — | — | **UNUSED** |
| 297 | POST | `api/provider/own_products` | — | — | — | **UNUSED** |
| 298 | GET | `api/provider/own_products/{own_product}` | — | — | — | **UNUSED** |
| 299 | PUT|PATCH | `api/provider/own_products/{own_product}` | — | — | — | **UNUSED** |
| 300 | DELETE | `api/provider/own_products/{own_product}` | — | — | LIVE v1 Deleter (products/index.vue:77, pending:68, rejected:72) | **LIVE** |
| 301 | GET | `api/provider/policy` | — | — | — | **UNUSED** |
| 302 | GET | `api/provider/product_categories` | — | — | — | **UNUSED** |
| 303 | DELETE | `api/provider/product_detail/{id}` | — | — | — | **UNUSED** |
| 304 | GET | `api/provider/products` | — | — | — | **UNUSED** |
| 305 | POST | `api/provider/products` | — | — | — | **UNUSED** |
| 306 | DELETE | `api/provider/products/images/{image}` | — | — | — | **UNUSED** |
| 307 | GET | `api/provider/products/{product}` | — | — | LIVE (URL-only route) products/Show.vue:242 | **LIVE** |
| 308 | PUT|PATCH | `api/provider/products/{product}` | — | — | — | **UNUSED** |
| 309 | DELETE | `api/provider/products/{product}` | — | — | — | **UNUSED** |
| 310 | GET | `api/provider/profile` | — | — | LIVE | **LIVE** |
| 311 | POST | `api/provider/profile` | — | — | LIVE (multipart, `avatar`) | **LIVE** |
| 312 | GET | `api/provider/provider/categories` | — | — | — | **UNUSED** |
| 313 | GET | `api/provider/provider/categories/{category_id}` | — | — | — | **UNUSED** |
| 314 | GET | `api/provider/provider_clients` | — | — | LIVE orders/index.vue:322 | **LIVE** |
| 315 | GET | `api/provider/provider_data` | — | — | LIVE | **LIVE** |
| 316 | POST | `api/provider/provider_data` | — | — | LIVE | **LIVE** |
| 317 | GET | `api/provider/reject_reasons` | — | — | — | **UNUSED** |
| 318 | POST | `api/provider/resend_code` | — | — | LIVE | **LIVE** |
| 319 | POST | `api/provider/reset_password` | — | — | LIVE | **LIVE** |
| 320 | GET | `api/provider/return_orders` | — | — | — | **UNUSED** |
| 321 | GET | `api/provider/return_orders/{id}` | — | — | — | **UNUSED** |
| 322 | GET | `api/provider/search` | — | — | — | **UNUSED** |
| 323 | POST | `api/provider/second_step_for_register` | — | — | LIVE | **LIVE** |
| 324 | GET | `api/provider/terms` | — | — | — | **UNUSED** |
| 325 | POST | `api/provider/update_lang` | — | — | LIVE layouts/default/Navbar.vue:56 (JSON) | **LIVE** |
| 326 | POST | `api/provider/verify` | — | — | LIVE | **LIVE** |
| 327 | POST | `api/provider/verify_phone` | — | — | — | **UNUSED** |
| 328 | GET | `api/provider/wallet_transations` | — | — | — | **UNUSED** |
| 329 | POST | `api/provider/withdrawals` | — | — | LIVE transactions/withdrawals/Form.vue:117 | **LIVE** |

#### `api/v2/client` (refs: 02 §1 (#79-80), 09 §3.5)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 330 | GET | `api/v2/client/favourites` | — | — | — | **UNUSED** |
| 331 | POST | `api/v2/client/products/{provider_product_detail_id}/fav` | — | — | — | **UNUSED** |

#### `api/v2/dashboard` (refs: 04 §2.15-2.16/2.19, 07 §6.6)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 332 | GET | `api/v2/dashboard/category/{id}/products` | — | — | — | **UNUSED** |
| 333 | GET | `api/v2/dashboard/products` | — | LIVE apiV2 ProductsList.vue:297 (accepted/pending/rejected lists) | — | **LIVE** |
| 334 | POST | `api/v2/dashboard/products` | — | LIVE apiV2 products/Form.vue:314 | — | **LIVE** |
| 335 | DELETE | `api/v2/dashboard/products/images/{image}` | — | — | — | **UNUSED** |
| 336 | GET | `api/v2/dashboard/products/{product}` | — | LIVE apiV2 products/Form.vue:335 | — | **LIVE** |
| 337 | PUT|PATCH | `api/v2/dashboard/products/{product}` | — | LIVE apiV2 POST+`_method=PUT` | — | **LIVE** |
| 338 | DELETE | `api/v2/dashboard/products/{product}` | — | — | — | **UNUSED** |
| 339 | DELETE | `api/v2/dashboard/products/{product}/details/{detail}` | — | — | — | **UNUSED** |
| 340 | PATCH | `api/v2/dashboard/products/{product}/details/{detail}` | — | — | — | **UNUSED** |
| 341 | GET | `api/v2/dashboard/products_without_paginate` | — | — | — | **UNUSED** |
| 342 | POST | `api/v2/dashboard/slider` | — | — | — | **UNUSED** |
| 343 | PUT | `api/v2/dashboard/slider/{id}` | — | — | — | **UNUSED** |
| 344 | GET | `api/v2/dashboard/verification/products/{id}` | — | LIVE products/Show.vue:199 | — | **LIVE** |
| 345 | POST | `api/v2/dashboard/verification/products/{id}/reject` | — | LIVE (3 sites, JSON body) | — | **LIVE** |
| 346 | POST | `api/v2/dashboard/verification/products/{id}/verify` | — | LIVE (3 sites) | — | **LIVE** |
| 347 | GET | `api/v2/dashboard/verification/stats` | — | — | — | **UNUSED** |

#### `api/v2/provider` (refs: 03 E74-E78, 08 §6)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 348 | GET | `api/v2/provider/own_products` | — | — | LIVE apiV2 (products index/pending/rejected) | **LIVE** |
| 349 | POST | `api/v2/provider/own_products` | — | — | LIVE apiV2 create (multipart) | **LIVE** |
| 350 | GET | `api/v2/provider/own_products/{own_product}` | — | — | LIVE apiV2 products/Form.vue:366 | **LIVE** |
| 351 | PUT|PATCH | `api/v2/provider/own_products/{own_product}` | — | — | LIVE apiV2: real PATCH (JSON) or POST+`_method=PATCH` (multipart) | **LIVE** |
| 352 | DELETE | `api/v2/provider/own_products/{own_product}` | — | — | — | **UNUSED** |

#### `web (non-API)` (refs: 06 §2.2)

| # | Method | URI | Flutter | Admin | Provider | Status |
|---|---|---|---|---|---|---|
| 353 | GET|POST | `broadcasting/auth` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 354 | GET | `dashboard/login` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 355 | POST | `dashboard/login` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 356 | POST | `logout` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 357 | POST | `password/email` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 358 | GET | `password/reset` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 359 | POST | `password/reset` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 360 | GET | `password/reset/{token}` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 361 | POST | `setPassword` | — | — | — | **WEB (non-API, Blade/legacy)** |
| 362 | GET | `test` | — | — | — | **WEB (non-API, Blade/legacy)** |



---

## 2. Frontend calls with NO backend route

Verdict codes: **BROKEN** = live code, 404 (or crash) against Laravel today · **BROKEN-SILENT** = 404 today but the UI ignores the result · **DEAD** = code exists but cannot fire · **SERVED-ELSEWHERE** = another service answers (none found). Laravel's answer to an unknown JSON path is HTTP **404** `{"status":"fail","message":"الصفحة غير موجودة","data":null}` (02 §2.3, probed). All Vue toasts read `message`, so users see that Arabic string.

### 2.1 Flutter (`release` HEAD `15ae214`)

| # | Call (wire) | file:line | Verdict | .NET action |
|---|---|---|---|---|
| FN-1 | `GET {host}/api/v2/client/products/{id}` (built by `_buildUrl`, `apiVersion: ApiVersion.v2`) | `lib/view/product_details/bloc/bloc.dart:91-100`; rewrite at `lib/config/server_gate.dart:508-520` | **BROKEN** on `release` builds: product details never load (404 → `FaildProductState`, Arabic "page not found"). `main` builds (`216cc74`) still call v1 `client/products/{id}`. No Laravel branch ever had this route. | **Add** `GET api/v2/client/products/{id}` returning exactly the v1 `products/{id}` payload (same `data` Product + ROOT `products`; same `guest_token` query). Purely additive, zero FE change. Keep v1. |
| FN-2 | `POST {host}/api/contributor/fcm_update` (multipart `type`, `device_token`) | `lib/config/firebase_notifications.dart:38-44` (called from `:24`) | **BROKEN-SILENT**: only `statusCode==200` is logged; pref is saved anyway (`:26`). | Either keep the JSON 404, or (recommended, additive) add the route: upsert `devices(user_id, type, device_token)` for the Bearer user and return `{"status":"success","data":null,"message":""}`. |
| FN-3 | `POST client/social-login` | `lib/view/auth/login/bloc/bloc.dart:61` | **DEAD** — `StartSocialLoginEvent` is never dispatched | none |
| FN-4 | `GET client/flash_sale`, `GET client/offer/{id}/products` | `lib/view/products/bloc/bloc.dart:88-89` | **DEAD** — `StartFlashSaleProductsEvent` never dispatched | none |
| FN-5 | `POST client/flash_sale_products/{id}/remind_me` | `lib/view/products/bloc/bloc.dart:198` | **DEAD** — `StartRemindMeEvent` never dispatched | none |
| FN-6 | commented: `client/generate_token/{id}`, `client/cart`, `client/cart/update_count`, `client/delete_item/{id}`, `client/get_category` | `payments/paymob/bloc.dart:32`, `nav_bar/cart/bloc/bloc.dart:174-195`, `nav_bar/categories/bloc/bloc.dart:42` | **DEAD** | none |

Non-backend Flutter calls (served elsewhere, see §6): Firebase RTDB `base_url_client.json` and `payment_mode.json`, Tap goSell SDK, Google Maps, raw image GETs (`server_gate.dart:453`).

### 2.2 Vue Admin (base `{host}/api/dashboard/`, `V2:` = `/api/v2/dashboard/`, `G:` = `/api/general/`)

**2.2.a Missing calls on screens that otherwise work** (the screen loads, one action fails):

| # | Call | file:line | Verdict |
|---|---|---|---|
| AN-1 | `DELETE delete_return_order/{id}` (Deleter, multipart `id`) | `views/company/returned-orders/index.vue:225` | **BROKEN** (only `POST api/provider/delete_return_order/{id}` exists) |
| AN-2 | `GET all_transations?user_type&keyword&page` | `views/company/transactions/index.vue:324` (route `/wallet/transactions`, URL-only: sidebar entry commented `layouts/default/Sidebar.vue:114`) | **BROKEN** (exists only under client/provider) |
| AN-3 | `POST charge` (FD `amount`, `transaction_id`) | `views/company/transactions/charge/Form.vue:87` | **BROKEN** (dashboard has `charge/{user_id}` only) |
| AN-4 | `POST withdrawals` (FD `amount, bank_name, city, branch, account_number, iban`) | `views/company/transactions/withdrawals/Form.vue:117` | Route exists but **500** today (`WithdrawalController@store` missing; 04 §0) |
| AN-5 | `POST providers/{id}/toggle-active-user` (`_method=PATCH`) | `views/company/providers/requests.vue:49` | **BROKEN** (resource is `provider`; no toggle route) |
| AN-6 | `DELETE providers/{id}` (Deleter on the requests list) | `views/company/providers/requests.vue:114` | **BROKEN** (route is `provider/{provider}`) |
| AN-7 | `POST change-provider-status/{id}` (accept JSON / refuse FD) | `views/company/providers/index.vue:330,352`, `requests.vue:294,316`, `Show.vue:164,180` | **BROKEN** |
| AN-8 | `POST change-user-status/{id}` | `views/company/users/index.vue:323,345`, `users/Show.vue:148,164` | **BROKEN** (categories/joins/transactions copies are DEAD-UI) |
| AN-9 | `POST admins/{id}/toggle-active-user` | `views/company/admins/index.vue:64` | **BROKEN** (backend offers `GET managers/{manager}/active` instead) |
| AN-10 | `DELETE feature/{productId}/details/{detailId}` (apiV1) | `views/company/products/Form.vue:395` | **DEAD in practice** (only for saved detail rows, which the v2 form never loads with ids) |
| AN-11 | `POST G:attachments`, `POST G:multi-attachments`, `DELETE D:general/attachments/{id}` | `components/inputs/BaseFile.vue:144,183-187`; `BaseFileMulti.vue:189-195`; `views/company/events/Form.vue:18,24` | **BROKEN**, but every caller is on a screen in 2.2.b (§0.3 lead a) |
| AN-12 | Toggle URLs whose switch is commented out: `slider/{id}/toggle-active-item` (`SliderCard.vue:20-30`), `categories/{id}/toggle-latest-category` (`Categories/Category.vue:91`), `reject_reason/{id}/toggle-active-item` (`CancelDetailsCard.vue:47`), colors, sizes, districts, `products/{id}/toggle-active-product` (`products/index.vue:202`), `providers/{id}/toggle-active-provider\|toggle-ban-provider` (`providers/show/ProviderDetails.vue:109,124`) | — | **DEAD-UI** (07 §6.3 lists the category/slider toggles as live — they are inside `<!-- -->`) |
| AN-13 | `products/{id}/update-status`, `V2:verification/products/{id}/update-status`, `change_status/{id}` from orders/returned-orders/rates, `import_sub_category`, `type-names`, `delete_ids`/`restore_ids` (MultiArchive commented) | `products/index.vue:599,622`; `orders/index.vue:737`; `brands/index.vue:207`; `users/Form.vue:46` (commented); `coupons/index.vue:23` | **DEAD / DEAD-UI**. Note: if the orders/rates copies were ever re-enabled they would hit `change_status/{Withdrawal_request_id}` and change a **withdrawal** with the order's id. |

**2.2.b Routed template modules with no backend at all** (whole screen 404s; reachable only by typing the URL; none in the sidebar). All **BROKEN** today; nothing to port unless the product owner wants the feature.

| Module (route) | Missing path templates (first call site) |
|---|---|
| Provider self-registration & reset on the **admin** prefix (`/auth/*`, links commented) | `first_step_for_register` (`auth/Register.vue:117`), `verify` (`Verify.vue:119`), `resend_code` (`Verify.vue:156`, `CheckCode.vue:149`), `edit_number` (`EditPhone.vue:94`), `second_step_for_register` (`Details.vue:119`), `forgot_password` (`ForgetPassword.vue:80`), `check_code` (`CheckCode.vue:118`), `reset_password` (`ResetPassword.vue:82`), `categories` (`Details.vue:25`) — these exist only under `api/provider` |
| `/profile/provider` | `GET/POST provider_data` (`profile/Provider.vue:152,182`), `categories` (`:31`) |
| Website CMS singletons `/home/*`, `/about/*`, `/governance/*`, hero forms | `home-hero-section` (`home/hero/Form.vue:121`), `home-hero-point` (`home/points/Form.vue:245`), `home-united-nations-goals-content` (`home/un/Form.vue:88`), `about-content` (`about/content/Form.vue:120`), `about-hero-content` (`about/hero/Form.vue:88`), `about-values` (`about/values/Form.vue:247`), `blog-hero-content`, `event-hero-content`, `our-service-hero-content` (`*Page/hero/Form.vue:88`), `governance-disclosure-and-orality` (`governance/disclosure/Form.vue:111`), `governance-policies-and-regulations` (`governance/regulations/Form.vue:129`) |
| Website lists | `blogs[/{id}]` (`blogs/index.vue:73`), `events[/{id}]` (`events/Form.vue:208`), `goals-and-service[/{id}]` (`services/Form.vue:132`), `services/{id}[/toggle-active-item]` (`services/index.vue:20`), `united-nations-goals[/{id}]` (`un-goals/Form.vue:138`), `members[/{id}]` (`members/index.vue:119`), `organizational-structure[/{id}]` (`structure/index.vue:73`), `list/organizational_structure` (`structure/Form.vue:28`) |
| Reference data not in Ewan | `brands[/{id}]` (`brands/index.vue:152`), `categories-without-paginated` (`brands/steps/CategoryDetails.vue:24`), `facility-types[/{id}]` (`facility/index.vue:99`), `banks[/{id}]` (`banks/index.vue:74`), `shipping_companies[/{id}]` (`shipping/index.vue:74`), `story_themes[/{id}]` (`themes/index.vue:83`), `review_questions[/{id}]` (`rating-questions/index.vue:98`), `zones[/{id}]`, `cities-without-paginated`, `districts-without-paginated` (`zones/index.vue:67,76,94`), `features/{id}/toggle-active-item` (`cards/zones/ZonesCard.vue:13`, the "features" typo) |
| Deals / Stories | `deals`, `deals/{id}`, `deals/{id}/update-status` (`deals/index.vue:114`, `deals/Show.vue:192`, `components/deals/DealsCard.vue:145`); `stories`, `stories/{id}`, `stories/{id}/update-status`, `providers-without-paginated` (`stories/index.vue:346,372,308`, `stories/Show.vue:239`) |
| Contacts / Tickets / Joins / Reports | `contacts`, `contacts/{id}`, `contacts/{id}/reply`, `close-contact/{id}` (`contacts/index.vue:183`, `Show.vue:51`, `show/ContactReplies.vue:159`, `show/ContactDetails.vue:117`); `tickets`, `tickets/{id}`, `tickets/{id}/reply`, `close-ticket/{id}` (`tickets/index.vue:173`, `Show.vue:37`, `show/TicketReplies.vue:154`, `show/TicketDetails.vue:120`) + socket.io (§0.3 d); `ticket-types[/{id}]` (`contacts/reasons/index.vue:102`, `tickets/reasons/index.vue:102`); `join-request` (`joins/index.vue:319`); `reports` (`reports/index.vue:122`) |

Note: client-submitted contact messages (`POST api/client/contact`) are stored in `contacts`, but there is **no** dashboard endpoint to read them; the admin contacts screen calls `contacts` → 404.

### 2.3 Vue Provider (base `{host}/api/provider/`)

**2.3.a Missing calls on screens users actually reach** (sidebar: Home, Wallet, Products, Categories, Orders, Notifications; avatar menu: Profile; notification links: Deals):

| # | Call | file:line | Verdict |
|---|---|---|---|
| PN-1 | `GET deals`, `GET deals/{id}`, `POST deals/{id}/update-status`, `GET categories-without-paginated` | `views/company/deals/index.vue:114,49`, `deals/Show.vue:192,150`, `components/deals/DealsCard.vue:145,162` | **BROKEN** — Deals is reachable from notification links; no deals backend exists |
| PN-2 | `GET {host}/api/provider/api.wathq.sa/v1/exp/search/commercialregistrations?crEntityNumber=` (relative URL bug; sends foreign `apiKey`/`Authorization` headers) | `views/company/wholesalers/show/ProviderDetails.vue:118-122` | **BROKEN** (404). .NET **must answer 404, never 401** here, or the interceptor logs the user out |
| PN-3 | `GET {host}/api/general/facility-types?type=provider`, `GET {host}/api/general/facility-type-categories/{id\|null}` | `views/company/wholesalers/Form.vue:30,33` | **BROKEN** (§0.3 a) |
| PN-4 | `POST products/{id}/update-status` (JSON accept / FD refuse) | `views/company/products/Show.vue:300,318` (URL-only route; GET `products/{id}` on the same page works) | **BROKEN** |
| PN-5 | `GET get_categories_features` (apiV1) | `views/company/products/Form.vue:336` | **DEAD** (function never called) |
| PN-6 | `G:attachments`, `G:multi-attachments`, `general/attachments/{id}` | `components/inputs/BaseFile.vue`, `BaseFileMulti.vue:63-66,189-195`; `products/Form.vue:12` | **BROKEN** for non-`returnFile` callers (all in 2.3.b); never fires from the product form (previews have no `id`) |

**2.3.b Routed admin-copy screens with no provider backend** (URL-only; all **BROKEN** today). These are the same template modules as 2.2.b, on the `api/provider` prefix: CMS singletons and lists (same paths and line numbers as admin, files byte-identical per 08 §5), `admins[/{id}]`, `admins/{id}/toggle-active-user`, `role-names` (`admins/Form.vue:32`), `role[/{id}]` (`roles/Form.vue:172`), `permission_not_paginated` (`roles/Form.vue:239`, live here), `users[/{id}]`, `users/{id}/toggle-active-user|toggle-ban-user` (`users/index.vue:58,63`), `categories/Form.vue` (a copied users form posting `users`), `providers[/{id}]`, `providers/{id}/toggle-active-user`, `change-provider-status/{id}`, `change-user-status/{id}` (`wholesalers/*`, `users/*`), `sliders[/{id}]` and `slider` (`sliders/Form.vue:136`, `sliders/index.vue:30` — provider has no slider routes), `banks`, `brands`, `cancel_reasons` (`cancel-reasons/index.vue:102`; note: not `reject_reason`), `facility-types`, `features[/{id}]` (`features/Form.vue:90`), `sizes[/{id}]` (`sizes/Form.vue:114`), `shipping_companies`, `story_themes`, `review_questions`, `zones`, `stories*`, `contacts*`, `tickets*`, `ticket-types*`, `join-request`, `reports`, and settings: `pages[/{id}]` (`settings/about/Form.vue:39`, about/terms/privacy), `settings` (`settings/web-settings/index.vue:357`), `cities[/{id}]` (`settings/cities/index.vue:118`), `districts[/{id}]` (`settings/districts/index.vue:126`), `countries/{id}` (`settings/countries/Form.vue:177`; only `GET countries` exists), `cities-without-paginated` (`settings/districts/Form.vue:39`).

---

## 3. Field-level mismatches on live endpoints

Classification: **BROKEN-KEEP** = the frontend misbehaves today and the .NET side must reproduce the same bytes (fixing would need FE awareness or changes visible UX — product decision) · **BROKEN-SAFE-FIX** = a backend-only fix is invisible to every other consumer and only makes the screen work (still a product decision; default = reproduce) · **FINE** = shapes differ but the consumer tolerates it (the .NET side must stay inside that tolerance).

### 3.1 Flutter

| # | Endpoint | Frontend expects (file) | Backend emits (evidence) | Class |
|---|---|---|---|---|
| F-1 | `GET v2/client/products/{id}` | Product object | 404 (§2.1 FN-1) | BROKEN-SAFE-FIX (add route) |
| F-2 | `GET client/orders`, `GET client/notifications` page 1 | next page from ROOT **`linkss.next`** (typo; 09 §6) | orders: `response()->json(['data'=>Collection(paginator)…])` → **no links/meta at all** (`Client/Order/OrderController.php` index); notifications: standard `links` | BROKEN-KEEP (only page 1 loads; emitting `linkss` would change UX) |
| F-3 | `GET client/rates/{id}` review `images` | `List.from((json['images'] ?? []).map((e)=>…))` — needs a JSON **array** (`models/product_detail_reviews.dart:42-43`) | **object keyed "1","2",…** when non-empty (`app/Models/ProviderProductRate.php:27-39`), `[]` when empty | BROKEN today: one review with images makes the whole reviews response fail ("Something went wrong"). SAFE-FIX candidate: emit a JSON array (no other consumer reads `images` from this resource). Default: reproduce. |
| F-4 | `GET client/providers/{id}` | called with `provider.id` **or** `user_id` (09 C3); reads `store_name`, `user_id` | route binds `{user}`; returns `user_id:0`, `store_name:null`; `categories`/`is_pay_his_arrears` computed from the **viewer** (02 gotcha 30) | BROKEN-KEEP |
| F-5 | Login failure body `is_verify` read as RAW `bool?` | (09 A8) | `'is_verify' => false` (JSON bool), only on the not-activated 403 branch (`Client/Auth/AuthController.php:183`) | FINE — keep a real JSON boolean, never `0` |
| F-6 | `data.is_fav` / `data.is_allow_notification` RAW bool | (09 W2, A11) | PHP `true/false` (`FavouriteController.php:53`, `UserController.php:40`) | FINE — keep JSON booleans |
| F-7 | Cart ROOT `vat_percentage` int~ (`15`, not `15.0`) | `int.tryParse("15.0")` → 0 | `round($price['vat_percentage'], 2)` → PHP float printed as `15` (`CartController.php:70`) | FINE — .NET must print whole floats without `.0` (rule 13) |
| F-8 | Cart `data` obj\|null, never `[]` | `CartModel.fromJson(Map)` | `data:null` when a cart row exists but is empty (the row is then deleted, `CartController.php:26-30`); when **no cart row exists** (first visit, after `DELETE carts`, after removing the last item) `cartResponse()` reads `$cart->id` before the null check (`:22-25`) → **500** (02 gotcha 16) | BROKEN-KEEP (Flutter shows a generic error) — strong SAFE-FIX candidate: return the empty-cart payload of `:28-41` |
| F-9 | `count_of_cart`, other `SUM()`s int~ | tolerant of `"3"` | MySQL `SUM` → string under mysqlnd | FINE (int or numeric string both OK; never `3.0`) |
| F-10 | `GET client/wallet_transations` ROOT `balance` (`double.parse(x.toString())`), ROOT `currency` (RAW `String?`) | (09 P1) | `(float) balance` or `0.0` → `0`; `currency` = `trans('api.messages.EGP')` (string) (`Client/Wallet/WalletController.php:23-24`) | FINE |
| F-11 | `GET client/my_rates` `provider_product.media` must be an **object** | (09 V2) | `new ProductMediaResource(first())` inside a resource array → object or `null` (`MyRateResource.php:30`) | FINE — never emit `[]` |
| F-12 | `GET client/reject_reasons` `{id: RAW int, name: RAW non-null String}` | `RejectReasonModel` raw casts | `(int) id`, translated `name` — `null` if a translation row is missing (`use_fallback=false`) | FINE while translations exist; a missing translation crashes the screen in both stacks |
| F-13 | Product `return_policy` str~ | shows HTML | JSON `false` when the setting row is missing (02 gotcha 10) | BROKEN-KEEP (renders "false") |
| F-14 | Order `is_payment == "not_paid"` (RAW string compare); `pay_type` echo `"card"` | (09 §6) | enum strings from DB | FINE — keep enum spellings |
| F-15 | Booleans elsewhere bool~ (`true`/`1`/`"1"`) | `boolFromJson` | mix of JSON bools and raw tinyint `0/1` (`store.is_open`, `item_returned`, `is_rated`) | FINE |
| F-16 | Notification `id` str (UUID) used in URLs | (09 N3/N4) | Laravel `notifications.id` UUID | FINE — keep UUIDs |
| F-17 | `links.next` must be an **absolute** URL that already carries the filters (C4/C5, C6, S4) | Flutter re-requests `next` adding only `category_id`/`guest_token`/`name`/`type` | Laravel page links carry **only `?page=N`** (no `withQueryString()`) | BROKEN-KEEP: page 2+ of a filtered product list drops colour/size/price/sort filters today |
| F-18 | Home with exactly 2 sliders crashes (UI `itemCount: 3`) | (09 C1) | data-driven | data issue, not shape |

### 3.2 Vue Admin

| # | Endpoint | Frontend expects | Backend emits | Class |
|---|---|---|---|---|
| A-1 | `POST login` success | toast `res.data.message` (`auth/Login.vue:101`) | envelope key **`messages`** (04 §2.1, probed) | BROKEN-KEEP (empty toast) |
| A-2 | `POST login` wrong password | error toast `e.response.data.message` | **403** `{"status":"fail","data":null,"messages":"تأكد من بياناتك "}` → interceptor `router.push("/402")` (Access-denied page) and an empty toast | BROKEN-KEEP |
| A-3 | `POST login` non-admin/unknown email | `message` | 422 Laravel validation envelope | FINE |
| A-4 | Deletes / some writes | `message \|\| messages` (Deleter, ActionMenu, GlobalSwitcher) | `messages` on many hand-built deletes/E-422C (04 §3.2.4) | FINE — keep per-endpoint key |
| A-5 | `DELETE role/{id}` | success toast | always **422** with `"status":"success"` (04 gotcha 10/35) | BROKEN-KEEP |
| A-6 | `GET managers?keyword` (no `page` sent) | reads `meta` for pagination | `paginate(25)` with links/meta | BROKEN-KEEP: pagination UI shows but every page reloads page 1 |
| A-7 | `GET transactions/{user_id}` | `data.balance` (number), `data.transactions[]` | `(float) balance`, embedded collection; pagination meta dropped (04 gotcha 17) | FINE (only first page) |
| A-8 | Order `items[].price/total_price`, `price_details.*`, `total_returned_price` (`.toFixed()`) | JSON numbers | `(float)` casts (`Dashboard/Order/OrderPriceResource.php:19-27`, `OrderItemResource.php:21-26`) | FINE — must stay numbers; `price_details` is `null` if an order has no `order_prices` row → screen crash in both stacks |
| A-9 | `GET notifications` bell `unread_count` (top level) | badge | `additional(['unread_count'=>…])` (`Dashboard/Notification/NotificationController.php:26`) — counts unread **on the current page only** | FINE (keep semantics) |
| A-10 | `GET role/{id}` `permission[]{id}` (singular key) | | `"permission" => PermissionResource::collection` (`Dashboard/Role/RoleResource.php:21`) | FINE |
| A-11 | `GET category/{id}` reads `label`, writes `ar[name]` | | per 04 §2.7 | FINE (keep both) |
| A-12 | `GET cities` `is_shapping` (typo) / writes `is_shipping` | | `is_shapping` (04 gotcha 15) | FINE (keep typo) |
| A-13 | Slider show `category_id` is an **object** (`category_id.id`) | | object (04 gotcha 15) | FINE (keep) |
| A-14 | `GET statistics` `count` number; `title` localized | | ints, or `null` for empty earnings; `id` random | FINE |
| A-15 | Dates parsed with `new Date()` (orders/coupons/withdrawals `created_at`, notification `read_at`) | ISO or `Y-m-d` | resources `Y-m-d`; raw `read_at` ISO-8601 UTC µs | FINE |
| A-16 | v2 `verification/products/{id}/reject` | success toast even on error (ProductsList catch) | — | FE quirk, FINE |
| A-17 | `POST withdrawals` | `message` | 500 (missing method) | BROKEN-KEEP or SAFE-FIX (implement the method) — product decision |

### 3.3 Vue Provider

| # | Endpoint | Frontend expects | Backend emits | Class |
|---|---|---|---|---|
| P-1 | `POST login` wrong credentials | toast `message` | **402** (03 gotcha 8) → interceptor `router.replace("/403")` ("Too many requests" page with 60 s countdown) | BROKEN-KEEP |
| P-2 | `POST login` incomplete registration | top-level `register_complete_step==1`, `token` in the **error** body | 403 with those keys (03 §3.1 item 4) | FINE — keep extra top-level keys on 403 |
| P-3 | `POST update_lang`, `POST edit_password` failure | `message` toast | **401** (03 gotcha 31) → interceptor logs the user out | BROKEN-KEEP |
| P-4 | `GET orders` | `res.data.meta` for pagination (`orders/index.vue:478`) | `paginate()` (15) wrapped in `response()->json(['data'=>Collection…])` → **no `meta`** (`Provider/Order/OrderController.php` index) | BROKEN-KEEP: only the newest 15 orders are visible |
| P-5 | `GET notifications` (polled on every route change) | `unread_count` badge | **no `unread_count`**; and the call **marks all notifications read** (`Provider/Notification/NotificationController.php` index) | BROKEN-KEEP (badge empty; everything read as soon as any page loads) |
| P-6 | `POST/PATCH V2:own_products` failure | `e.response.data.message` | catch blocks return 422 with **`messages`** (`V2/Provider/Product/OwnProductsController.php:116,149`); pending-child returns `"status":"error"` + `message` + `has_pending_update` (`:131-137`) | BROKEN-KEEP for the catch path (empty toast); FINE for pending-child |
| P-7 | `POST/PATCH V2:own_products` success | `data.verification_status === "pending"` → re-verify message | `ProductResource` of product or child | FINE |
| P-8 | `GET V2:own_products?verification_status=` | `verified`, `pending`, `rejected` | maps `accepted→verified`, `refused→rejected` (`:42-46`) | FINE (keep aliases) |
| P-9 | Product image URLs: FE derives the id to delete from the **file name stem** (`products/Form.vue:238-242`) and sends `deleted_image_ids[i]` | | backend ignores `deleted_image_ids` entirely (no reference in `app/`); file names are random `hashName()` | BROKEN-KEEP (image deletion silently does nothing) — see §4 R-9 |
| P-10 | `POST change_status/{order}` `provider_cancel` | toast | always **500** (03 gotcha 19) | BROKEN-KEEP or SAFE-FIX |
| P-11 | Order `.toFixed()` fields | numbers | `(float)` casts (03 §2.A) | FINE |

---

## 4. Request-side mismatches

| # | Consumer | What is sent | What Laravel does | .NET requirement |
|---|---|---|---|---|
| R-1 | Flutter (all POST/DELETE) | `multipart/form-data` even though the code sets `contentType: application/json` (Dio replaces it); all scalars as strings; `null`/`""` keys **removed** | parses multipart into `$request` | multipart form binding for every POST/PUT/PATCH/DELETE; missing key = null |
| R-2 | Flutter cart | **`POST client/carts` + `_method=GET`**, `_method=POST`, `POST carts/update_count` + `_method=PUT`, `POST carts/{id}` + `_method=DELETE`; address edit `_method=put` (lowercase) | Symfony 5.4 `getMethod()` honours `X-HTTP-METHOD-OVERRIDE` header, then `_method` from **body, then query**; upper-cases it; **GET override is allowed** (`vendor/symfony/http-foundation/Request.php:1280-1313`) | method override must run before routing, accept GET/PUT/PATCH/DELETE, case-insensitive, from multipart **and** urlencoded body (and query/header for parity). ASP.NET `UseHttpMethodOverride` needs `FormFieldName="_method"` + upper-casing + routing after it. |
| R-3 | Vue (both) | updates = `POST {res}/{id}` + FD `_method=PUT` (toggles `PATCH`); `permissions/Form` sends `_method` **twice** | PHP keeps the **last** duplicate key | last-wins for duplicate non-bracket keys (also `email`×2 in Register, `country_id`×2 in Details) |
| R-4 | Vue Deleter/ActionMenu | real `DELETE` with multipart body (`id`, `model`) | PHP does **not** parse bodies on real PUT/PATCH/DELETE → fields ignored | accept and ignore the body; never 415/400 on it |
| R-5 | Vue provider V2 product edit | real `PATCH` with **JSON** body (arrays as JSON arrays) **or** `POST` + `_method=PATCH` multipart with `images[i]`, `deleted_image_ids[i]`, `category_ids[i]` | both bind (`OwnProductRequest`) | both encodings on the same action |
| R-6 | Vue accept/refuse pattern (`deals`, `stories`, `change-*-status`, `products/{id}/update-status`) | accept = JSON `{status:"accepted"}`, refuse = FD `status=refused`,`notes` | (no route today) | if ever implemented: bind JSON and multipart on the same action |
| R-7 | All | bracket keys: `ar[name]`, `items[0][id]`, `images[0]`, `color_ids[0]`, `area[0][lat]`, `data[visions][ar][desc]`, `titles[0][ar][title]` | PHP nested-array parsing | a binder that turns bracket keys into nested dictionaries/arrays exactly like PHP (numeric keys → list, sparse allowed) |
| R-8 | Flutter product filters | `color_ids[i]`, `size_ids[i]`, `features[i][feature_id]` (query) | `is_array($x) ? $x : json_decode($x, true)` (`Client/Product/ProductController.php:86-90`, `Provider/Help/ProductController.php:49-53`) | accept **both** bracket arrays and JSON-array strings for `color_ids`, `size_ids`, `features`. Vue keeps JSON arrays (`?categories=[1,2]`) in its **own** route query and re-expands to `category_ids[i]` before calling the API (`provider products/index.vue:187-191`). |
| R-9 | Unknown/extra fields | e.g. Flutter `with_email`, `locale`, `guest_token` on login; admin `verification_status`; provider `deleted_image_ids`, `limit_num`; FD `model`, `id` on deletes | Laravel `$guarded` + column check **silently drops** non-columns; validation only covers declared rules | ignore unknown fields; never 400 |
| R-10 | Empty filters | Vue sends every filter, empty ones as `""` (`orders/index.vue` `pay_type=`, `status=`…) | `ConvertEmptyStringsToNull` + `when($x)` → no filter | treat `""` as absent; `TrimStrings` except passwords |
| R-11 | Literal `"null"` / `"undefined"` strings | `category/null/products` (Flutter C4 when no category), `categories-without-paginated?category_id=null`, features `ordering="null"`, shipping `price="undefined"` | passed through as strings | do not coerce; reproduce the same outcome (usually empty result / validation error) |
| R-12 | Flutter login email mode | sends no `email` field (09 A8) | validation error | keep |
| R-13 | Flutter `account_number` with spaces, `amount` like `"150.0"` | (09 P3/P4) | string/numeric rules | numeric parsing must accept `"150.0"` |
| R-14 | `guest_token` | Flutter: query **and** body on cart/coupon; query on home/products/search/favourites; body on login/register/verify | read from either | read from query or form |
| R-15 | Auth token sources | Bearer header (all clients) | tymon also accepts `?token=`, body `token`, cookie | Bearer mandatory; accepting `?token=` keeps parity |
| R-16 | Images | admin products `products_image[i][image]` (File), provider `images[i]` (File), Flutter `images[i]` (rates, returns), `avatar` | model **observers read `request()->images`/`avatar` directly** (`app/Observers/ProductObserver.php:33-44`, `ProviderProductRateObserver.php:18-19`, `ReturnOrderObserver.php:13-14`) | port observer side effects into the write handlers; same storage paths |

---

## 5. Backend routes no frontend uses

Default recommendation: **port all of them**. They are cheap (most are lookups or CRUD siblings of live routes), they may be used by clients outside this workspace (the provider list below looks like a former provider **mobile** app: `count_of_values`, `is_allow_notification`, `search`, `my_rates`, `delete_my_account`), and keeping them removes any risk from older app builds.

### 5.1 Unused (87) and dead-only (5)

| Prefix | Routes | Recommendation |
|---|---|---|
| `api/client` (9) | `GET addresses/{address}`, `DELETE carts`, `DELETE delete_all_notifications`, `GET notifications/unread_notifications_count`, `GET profile` (mints a new token each call), `GET provider/{user}/category/{category}/products`, `GET provider_categories/{provider_id}`, `GET rates/show/{rate_id}`, `GET return_policy` | Port (older Flutter builds may call any of them) |
| `api/v2/client` (2) | `GET favourites`, `POST products/{id}/fav` | Port (v2 namespace is where future app builds point) |
| `api/dashboard` (27 unused + 5 dead-only) | `admin_side_bar`, `all_reject_reason`, `category/{id}/get_root`, `colors_without_pagination`, `delete_provider_category`, `districts_without_pagination`, `POST feature/{feature}/values`, `get_my_control_permissions`, `get_my_permissions`, `managers/{manager}/active` (GET that mutates), `managers_without_pagination`, `POST products` + `PUT products/{product}` (v1 create/update; v2 is used), `DELETE` + `PATCH products/{product}/details/{detail}`, `products_without_paginate`, `rate_titles` ×5, `GET rates/{rate}`, `sizes_without_pagination`, `unread-notification-count`, `GET/PUT withdrawals/{withdrawal}`, `POST {notification}/read_notification`; dead-only: `permission_not_paginated`, `DELETE products/images/{image}`, `DELETE rates/{rate}`, `users`, `DELETE withdrawals/{withdrawal}` | Port all. `withdrawals` store/update/destroy are **500 today** (no controller method) — port as-is or implement; `managers/{id}/active` and the permission/side-bar endpoints matter if role loading is re-enabled in the SPA (07 §0.4) |
| `api/v2/dashboard` (9) | `category/{id}/products`, `DELETE products/images/{image}`, `DELETE products/{product}`, `DELETE`/`PATCH products/{product}/details/{detail}`, `products_without_paginate`, `POST slider`, `PUT slider/{id}`, `verification/stats` | Port |
| `api/provider` (39) | `about`, `add_phone`, `category/{category_id}/filter`, `category/{category_id}/products`, `change_return_status/{item_id}`, `clear_search_history`, `GET/POST contact`, `count_of_values`, `delete_all_notifications`, `delete_my_account`, `delete_return_order/{id}`, `get_search_history`, `is_allow_notification`, `my_rates`, `POST orders`, `PUT/PATCH orders/{order}`, `DELETE orders/{order}` (methods missing → 500, 03 gotcha 22), v1 `own_products` GET/POST/show/PUT, `policy`, `product_categories`, `product_detail/{id}`, `GET/POST products`, `products/images/{image}`, `PUT`/`DELETE products/{product}`, `provider/categories[/{id}]`, `reject_reasons`, `return_orders[/{id}]`, `search`, `terms`, `verify_phone`, `wallet_transations` | Port (likely provider-app surface; return-order handling has no other UI) |
| `api/v2/provider` (1) | `DELETE own_products/{own_product}` (portal deletes through v1) | Port |

### 5.2 Live-but-crashing routes to decide on
`POST api/dashboard/withdrawals` (admin wallet form, 500), `POST api/provider/change_status/{id}` with `provider_cancel` (500), cart deletes leaving an empty cart (500), `POST client/return_orders` without items (500). Default: reproduce the 500 JSON (`{"message":"Server Error"}` with `APP_DEBUG=false`); fixing changes no request shape but does change behaviour — get product sign-off.

### 5.3 Web routes (not API)
`GET /`, `activate/{confirmationCode}`, `GET|POST broadcasting/auth`, `GET|POST dashboard/login`, `POST logout`, `password/email`, `password/reset` (GET/POST), `password/reset/{token}`, `setPassword`, `GET test`. No frontend in scope calls them. `activate/{code}` and `password/*` may be linked from e-mails; check production mail templates before dropping. `broadcasting/auth` serves only the dead `ma7ta_*` channels → drop.

---

## 6. Hosts and services outside Laravel

### 6.1 API hosts each frontend talks to

| Frontend | Host / value | Where | Status |
|---|---|---|---|
| Flutter `release` | `http://10.0.2.2:8000/api` | `lib/config/server_gate.dart:470` (uncommitted local edit) | dev only |
| Flutter `release` (committed) | `https://ewan-stg-0fe5245bfb95.herokuapp.com/api` | same line in git HEAD | hard-coded; staging |
| Flutter `main` (2025-10 production line) | value of Firebase RTDB `https://aywan-alqasim-default-rtdb.firebaseio.com/base_url_client.json` | `main:lib/config/server_gate.dart` `_getBeaseUrl` (`BASE_URL = result.data`) | **runtime-switchable** — the cleanest cut-over lever for installed `main` builds |
| Flutter (dead path on `release`) | `https://ewan-backend-3zlrn.ondigitalocean.app/api` | `server_gate.dart:483` | used only if line 470 is removed |
| Flutter (commented) | `https://phpv8.aait-d.com/gomla/public/api` | `server_gate.dart:472` | legacy |
| Vue Admin | `VITE_BASE_URL={host}/api/dashboard`, `VITE_BASE_URL_V2={host}/api/v2/dashboard`, `VITE_GENERAL_URL={host}/api` | `.env` (working copy `http://127.0.0.1:8000`; committed `release`: `https://ewan-stg-0fe5245bfb95.herokuapp.com`; history: `https://aywan.alqasim.phpv8.aait-d.com/public`) | build-time; Vercel deploys `release` |
| Vue Provider | same keys with `/api/provider`, `/api/v2/provider`, `/api` | `.env` (same hosts as admin) | build-time; Vercel deploys `release` |
| Vue Admin/Provider | `VITE_BASE_SOCKET_URL` | referenced in `tickets/index.vue:106`, `tickets/Show.vue:22` | **undefined** → socket.io connects to the SPA origin |
| Both Vue dev servers | `http://localhost:3032` (admin), `:3030` (provider) | `vite.config.ts` | CORS origins in dev |

**Consequence:** every frontend must keep reaching the .NET API **under the same host names with the `/api` prefix** (or via reverse proxy / DNS cut-over). Vue builds are re-deployable without code change only by changing `.env` on `release` — that is a config change, not a code change, but confirm it is acceptable under the zero-change rule; otherwise cut over by DNS.

### 6.2 External services

| Service | Used by | Details | Contract impact on .NET |
|---|---|---|---|
| Firebase Cloud Messaging (HTTP v1, project `ewanapp-119ff`) | Laravel → devices | `app/Http/helpers.php:210-260` (OAuth via `oauth2.googleapis.com/token`, scope `firebase.messaging`); payload `notification{title,body}` only | Port sender; Flutter needs the `notification` block (09 §4.1) and `data.notify_type=="provider"` for live refresh |
| Firebase RTDB `aywan-alqasim-default-rtdb` | Flutter `main` | `base_url_client.json` = API base URL | cut-over lever (§6.1) |
| Firebase RTDB `ewanapp-119ff-default-rtdb` | Flutter | `payment_mode.json` (`sandbox` / `none` / production) at `go_sell_service.dart:167` | must stay reachable; acts as a payment kill-switch |
| Tap Payments (goSell SDK, merchant `52149141`, SAR) | Flutter | card capture on device; `source_id` posted as `transactionId` (`client/orders/{id}/is_payment`) or `transaction_id` (`client/charge`) | **Laravel never verifies the charge with Tap** (`Client/Order/OrderController@isPayment` just marks `paid`). Parity = same trust; flag as security debt |
| OurSMS (`https://api.oursms.com/api-a/msgs`) | Laravel | `send_sms()` in `helpers.php:300`, sender `Ewan-Q`, prefix `966` | port; only when `setting('use_sms_service')=='enable'`, else OTP `1111` |
| hisms.ws, apps.gateway.sa | Laravel `app/Services/SMSService.php:31,40` | alternative SMS gateways (template) | check whether referenced; probably unused |
| Google Maps (JS SDK, Places; geocode REST `maps.googleapis.com/maps/api/geocode/json`) | Vue (both: `main.ts:28`, `Map1.vue:69`), Flutter (native SDK, on-device geocoding) | keys hard-coded in clients | none server-side |
| Google Maps search links | Flutter `common/map_utils.dart:8` | `https://www.google.com/maps/search/?api=1&query=lat,lng` | none |
| Wathq (`api.wathq.sa`) | Vue Provider `wholesalers/show/ProviderDetails.vue:118-122` | **called as a relative URL** → lands on `{host}/api/provider/api.wathq.sa/…` with foreign `apiKey`/`Authorization` headers | .NET must return **404** for that path (not 401) and CORS must allow the `apiKey` header (or the preflight fails → network error → interceptor TypeError) |
| socket.io | Vue tickets | no server exists | none |
| `/api/general/*` upload service | Vue | does not exist anywhere | none (§0.3 a) |
| Google Fonts (webfontloader), Vercel | Vue | static | none |
| App stores, zapsplat sound URL, `tap.company` postURL placeholder | Flutter | static links | none |
| Image hosting | all | uploaded files `{APP_URL}/storage/images/...`; placeholders `{request host}/dashboardAssets/...` | .NET must serve or proxy `/storage/*` and `/dashboardAssets/*` on the **same hosts** and keep paths/filenames |

---

## 7. Contract rules for the .NET backend (consolidated)

Each rule lists the consumers that depend on it (F = Flutter, A = Vue Admin, P = Vue Provider) and the evidence.

**Transport, routing, hosts**
1. **Same hosts, same `/api` prefixes, same paths and verbs** for all 258 live routes (§1), including typos (`all_transations`, `wallet_transations`, `change_status/{Withdrawal_request_id}`, `{notification}/read_notification`). Path parameters are positional; keep optional `categories/{category_id?}`. — F A P
2. **Add, never rename**: new aliases are allowed where they only turn today's 404 into success with an existing shape (`GET api/v2/client/products/{id}`, optionally `POST api/contributor/fcm_update`). — F
3. **Unknown routes → 404 JSON** `{"status":"fail","message":"الصفحة غير موجودة","data":null}` (Arabic, regardless of locale); **wrong verb (405) and throttle (429) → HTTP 403** with the same body. Never 401 on unknown paths (the provider Wathq bug path must stay 404). — A P (interceptors), F
4. **CORS**: allow any origin, any method, any header (Laravel `cors.php`: `*`), including `Authorization`, `Accept-language`, `Content-Type`, `apiKey`; `supports_credentials=false`. — A P
5. **Throttle 60 req/min per user id or IP**; success responses carry `X-RateLimit-Limit`/`X-RateLimit-Remaining`. Exceeding it yields rule 3's 403. — F A P

**Request binding**
6. **`_method` override** before routing: POST only; from `X-HTTP-METHOD-OVERRIDE` header, then body field, then query; upper-case; **GET/PUT/PATCH/DELETE all allowed** (Flutter cart uses `_method=GET`; address edit uses lowercase `put`). — F A P (§4 R-2/R-3)
7. **Multipart everywhere**: bind `multipart/form-data` and `application/x-www-form-urlencoded` and JSON on the same actions; Flutter never sends JSON; Vue sends JSON for `login`, `settings`, `update_lang`, provider `change_status`, accept actions, v2 reject, provider v2 PATCH. — F A P
8. **PHP bracket-key binding** (`a[b][0][c]` → nested dict/list), **last-wins for duplicate keys**, sparse numeric indexes tolerated. — F A P
9. **Ignore unknown fields** (no 400, no write), mirroring `$guarded` + column check. — F A P
10. **`TrimStrings` (except password fields) + `ConvertEmptyStringsToNull`** on every request; `""` filters mean "no filter". — A P
11. `color_ids`, `size_ids`, `features` accept bracket arrays **or** JSON-array strings. — F
12. Accept and ignore bodies on real `DELETE`/`PATCH`/`PUT` multipart requests (PHP ignores them). — A P

**Response envelopes and errors**
13. **Numbers**: whole-valued floats print **without `.0`** (`15`, `0`), otherwise shortest round-trip; ids are integers (or numeric strings where Laravel emits strings, e.g. `SUM()`); never `5.0`. — F (`int.tryParse`), A P (`.toFixed()` needs numbers)
14. **Booleans**: emit exactly what Laravel emits per field — JSON `true/false` where resources cast `(bool)`, raw `0/1` where tinyint passes through (`store.is_open`, `item_returned`, `is_rated`, `is_control_permission`, `show_in_side_bar`, statistics `is_active`). Flutter raw-bool fields (`is_verify`, `is_fav`, `is_allow_notification`, `is_reminder`) must be JSON booleans. — F A P
15. **Objects vs arrays**: nested single objects are a JSON object or `null`, **never `[]`** (Flutter casts to `Map`); lists are arrays. Reproduce the known exceptions exactly: `R.Rate.images` / `R-ReturnOrder.images` = object keyed `"1","2",…` (or `[]` when empty) unless product approves the array fix (§3.1 F-3). — F
16. **Success means 2xx**; no client reads `status`. Keep `status` anyway (`success`/`fail`/`error`) for parity. Every body is a **JSON object** (no 204; DELETE returns `{"message":…}`). — F (non-object body = crash), A P
17. **Message key per endpoint**: `message` vs **`messages`** exactly as Laravel (admin login/logout and many dashboard deletes use `messages`; provider own-products failures use `messages`). `message` must be a string or null, never an object. — A P F
18. **Validation 422**: `{"message":"The given data was invalid.","errors":{"field.dotted":["…"]}}` (English literal `message`, translated messages with Laravel's Arabic attribute names); business-rule 422s `{"status":"fail","data":null,"message":"…"}`; Flutter shows `errors.values.first.first` else `message`; Vue shows only `message`. — F A P
19. **Per-endpoint status codes are contract**, including odd ones: client/provider bad credentials **402**; admin bad password **403**; inactive/banned **403** with extra top-level keys (`is_active`, `is_ban`, `is_verify`, `token`, `register_complete_step`, `dev_message`); provider `update_lang`/`edit_password` failures **401**; role delete **422 with `status:"success"`**; `ModelNotFound` **404** `"لم يتم العثور علي بيانات"`; unauthenticated **401** `"قم بتسجيل الدخول أولا"`. Changing any of these changes Vue navigation (401 → logout, 403 → `/402`, 402/429 → `/403`). — A P F
20. **Never emit a top-level `exception` key or HTML** on 4xx (Flutter treats both as a generic server error). 500 body: `{"message":"Server Error"}`. — F
21. **Pagination shapes per endpoint**: Laravel `{data, links{first,last,prev,next}, meta{current_page,from,last_page,links[],path,per_page,to,total}, …additional}`; page links are **absolute** and carry **only `?page=N`**; `meta.links` labels are the localized HTML-entity strings; page sizes per endpoint (6 coupons, 15 default, 16 products, 20 notifications, 25 managers/roles/…). Endpoints that paginate but emit **no** links/meta (client & provider `orders`, admin `transactions/{user}`) must stay that way; nobody emits `linkss`. — F (`links.next`, `linkss.next`), A P (`meta.last_page/current_page/total`)
22. **Extra top-level siblings of `data`** are contract: `available_status` (orders), `balance`/`currency` (wallet), `popular` (search history), `unread_count` (dashboard notifications only), `accepted_products`/`pending_products`/… (admin products), `verification_required`/`changed_fields`/`has_pending_update` (v2 own_products), cart/coupon ROOT invoice keys, reviews ROOT counters. — F A P

**Auth and identity**
23. **JWT compatibility**: accept existing Laravel tokens (HS256, shared `JWT_SECRET`, claims `iss, iat, nbf, sub` (string user id), `jti`, `prv = sha1("App\Models\User")`), **no `exp`**, honour the logout blacklist by `jti`; issue tokens the same way (new token on login/verify/second step and on every client `GET/POST profile`, provider `GET/POST profile`). Bearer header; `?token=` for parity. — F A P
24. Every user-returning Flutter endpoint (`verify`, `login`, `social-login`, `profile` POST) must include `data.token`, or the app silently logs out. Admin/provider login must return `data.token`; incomplete provider registration returns the token in the **error** body. — F A P
25. **Authorization parity**: dashboard routes accept any valid JWT (no role check today); tightening is a product decision. Public "optional auth" routes treat an invalid token as guest (no 401). — A F

**Localization and text**
26. **Language** = raw `Accept-Language` header (Vue sends `Accept-language`; header names are case-insensitive): `ar`/`en` exactly; missing → `ar`; unknown simple tag → English messages and empty translated model fields; complex values must not 500 in .NET (safe improvement). Fixed Arabic strings for handler errors regardless of locale; English literal validation `message`; missing translation keys returned as the key text (e.g. `dashboard.messages.send_successfully` in `en`). — F A P
27. Bilingual payloads: show/edit endpoints return per-locale objects `ar{…}`, `en{…}` (`urd` accepted on input, Urdu key is `urd`); lists return flattened current-locale `name`/`title`/`label`. — A P
28. Enum strings are i18n keys and comparisons: order `status` values, `pay_type` (`cash|card|wallet`), `is_payment` (`not_paid|paid`), `verification_status` (`pending|verified|rejected`), notification `key`/`notify_type`, wallet `type` (`charge|…`). Keep spellings. — F A P
29. Typo'd keys are contract: `is_readed`, `create_at`, `create_time` (`H:i a`), `is_shapping`, `applly_coupon_on`, `linkss` (consumer side only), currency label `api.messages.EGP` → `ر.س`/`SAR`. — F A P
30. Dates: resources format in **Asia/Riyadh** (`Y-m-d`, `d/m/Y`, `H:i`, `H:i a`); raw model fields (`read_at`, v2 verification show) are ISO-8601 **UTC with 6-digit microseconds and `Z`**; `created_time` is Carbon `diffForHumans` in ar/en. — F A P

**Files and media**
31. **Image URLs are absolute** and publicly readable: uploaded files `{APP_URL}/storage/images/{folder}/{hashName}` (product media `images/products/{productId}/[{detailId}/]{file}`, with the existing `//` quirk when `detailId` is null), placeholders `{request scheme+host}/dashboardAssets/...`. Preserve folder layout and stored filenames (provider portal parses the file name). Shapes per entity stay as they are (flat `image`, `media[].image`, `image.media`, `images.{ar,en}`). — F (raw GET of image bytes), A P (`<img src>`)
32. **Upload handling** lives in write handlers (ported observers): `avatar`, `image`, `images[i]`, per-locale `ar[image]`/`en[image]`, `products_image[i][image]`; same validation (`image|mimes:jpg,jpeg,png`), same re-encoding/storage rules, GIFs as `{uuid}___{original}`. — F A P

**Behaviour that consumers observe**
33. **GETs that mutate stay GETs**: `client/notifications/{id}` (marks read), provider `notifications` (marks **all** read), `clear_search_history` (deletes), search (inserts history), `managers/{id}/active`, `client/profile` (mints token). — F P A
34. **Notifications storage**: Laravel `notifications` table rows (UUID id, PHP class `type` strings, `data` JSON layouts) and FCM payloads must keep their shapes; Flutter routes taps by `key` (route name), `key_id`, `order_id`. — F A P
35. **Guest identity** via `guest_token` (device id) in query or body; carts/favourites merge on login/register/verify. — F
36. **Known 500s and 200-with-fail bodies** are reproduced unless signed off (§5.2; 02 gotchas 4/16-19, 03 gotchas 19/22, 04 gotcha 44). — F A P
37. **Payment trust model**: `is_payment`/`charge` accept the client-supplied Tap `source_id` without server verification today; parity keeps that, security review should not change the request/response shape. — F
