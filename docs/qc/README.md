# Ewan — manual QC test suite (master index)

A manual, UI-driven test suite for the whole Ewan marketplace running on the **.NET 10 backend** (`D:\Ewan-DotNet\Ewan-DotNet-p39`). It covers the three front-ends that testers click:

- **Flutter client app** (`D:\Ewan-Flutter\Ewan-Flutter`, branch `release`)
- **Vue Provider portal** (`D:\Ewan-Vue-Provider\Ewan-Vue-Provider`, branch `feature/ui-unified-shell`)
- **Vue Admin portal** (`D:\Ewan-Vue-Admin\Ewan-Vue-Admin`, branch `feature/ui-unified-shell`)

The .NET backend keeps Laravel's URLs and response shapes. The only intended visible differences are the deltas in [`frontend-handoff/FE-*.md`](../../frontend-handoff/): permission refusals per role, refused in-use deletes, bug fixes and retired routes. Every one of them has cases ([coverage matrix §B](coverage-matrix.md#b-front-end-handoff-deltas-fe-1--fe-30)).

Only **live** screens are tested: screens that are routed and reachable on the branches above. Dead screens and screens that never existed are listed as gaps ([coverage matrix §E–F](coverage-matrix.md#e-live-front-end-calls-with-no-net-route-the-screen-or-action-fails)).

---

## Sign-off

| Build / commit under test | Tester | Date | Smoke | Functional | Verdict |
|---|---|---|---|---|---|
| API `p39-full-qc` @ `______` · Admin `feature/ui-unified-shell` @ `______` · Provider @ `______` · Flutter `release` @ `______` | | | ☐ pass ☐ fail | __ / 1452 run | ☐ accept ☐ reject |
| **Refresh 2026-12-10:** API `main` @ `22de37b` (all stories merged, Z-01) · Admin @ `55cb22a` · Provider @ `cb2093a` · Flutter @ `15ae214` | | | ☐ pass ☐ fail | __ / 1543 run | ☐ accept ☐ reject |

---

## Files

| File | What | Cases |
|---|---|---|
| [smoke.md](smoke.md) | Global smoke suite: environment, sign-in per role, and one critical path per module (Screen · Flow · Expected) | 45 |
| [functional/client-app-account.md](functional/client-app-account.md) | **CA1** Client app: launch, guest, register/OTP, login, forgot password, logout, deleted account, profile, phone change, password, settings, addresses, about/terms/policy, contact us | 124 |
| [functional/client-app-shopping.md](functional/client-app-shopping.md) | **CA2** Client app: home, providers, store page, categories, product list and filters, search, product details, reviews, favourites, cart, coupons, checkout | 118 |
| [functional/client-app-orders-wallet.md](functional/client-app-orders-wallet.md) | **CA3** Client app: my orders, order details, cancel, pay unpaid card order, repeat order, returns, ratings, my reviews, notifications, wallet, top-up, withdrawal | 104 |
| [functional/provider-portal-account.md](functional/provider-portal-account.md) | **PP1** Provider portal: sign in, registration and OTP, reset, logout and expiry, shell, home dashboard, profile and store data, notifications, wallet and withdrawal, language | 168 |
| [functional/provider-portal-catalogue-orders.md](functional/provider-portal-catalogue-orders.md) | **PP2** Provider portal: categories, product lists, product details, add/edit product (revisions), orders list, order details and status actions, returns and ratings | 129 |
| [functional/admin-shell-dashboard.md](functional/admin-shell-dashboard.md) | **AD1** Admin: sign in/out, session expiry, home dashboard, global search, quick dock, saved views, bell, notifications inbox and broadcast, profile, language, error pages, retired web routes | 155 |
| [functional/admin-access-control.md](functional/admin-access-control.md) | **AD2** Admin: roles, permissions catalogue, permission labels and categories, admins (managers), superadmin-only refusals | 110 |
| [functional/admin-reference-data.md](functional/admin-reference-data.md) | **AD3** Admin: countries, cities, districts, categories and sub-categories, colours, sizes, features, cancel (reject) reasons, sliders | 148 |
| [functional/admin-settings-content.md](functional/admin-settings-content.md) | **AD4** Admin: settings hub, terms / about / privacy pages, general (web) settings | 68 |
| [functional/admin-products.md](functional/admin-products.md) | **AD5** Admin: product lists (accepted/pending/rejected, legacy list), product details, verification and review queue, create/edit, deletes | 83 |
| [functional/admin-people.md](functional/admin-people.md) | **AD6** Admin: clients, client wallet transfer, providers, provider page tabs, join requests | 72 |
| [functional/admin-orders-finance.md](functional/admin-orders-finance.md) | **AD7** Admin: orders (filters, details, print, delete), returned orders, ratings, withdrawals, coupons, ops alerts | 81 |
| [functional/admin-delivery-finance.md](functional/admin-delivery-finance.md) | **AD8** Admin (F-01…F-05, F-08, Z-01): delivery men, assign and delivery sheet, mark delivered, vendor statements and payouts, cash collections, withdrawal notices, coupon audience, cities country filter — mostly `[gap]` until FE-39…43/46 ship | 57 |
| [functional/client-app-payments-delivery.md](functional/client-app-payments-delivery.md) | **CA4** Client app (F-03, F-05…F-08): confirm receipt, Tabby, Tamara, my withdrawals, targeted coupons | 27 |
| [functional/provider-portal-finance-delivery.md](functional/provider-portal-finance-delivery.md) | **PP3** Provider portal (F-03, F-05): courier orders, own withdrawals, decision notices | 7 |
| [functional/admin-role-matrix.md](functional/admin-role-matrix.md) | **RB** Admin: cross-screen role matrix (superadmin / admin / accountant / custom role) for every sidebar entry and primary action | 92 |
| [coverage-matrix.md](coverage-matrix.md) | Story → cases, FE handoff → cases, endpoint → cases, endpoints with no case, live calls to missing routes, excluded screens | — |

**Total: 1452 functional cases** (1218 `[built]` · 142 `[partial]` · 92 `[gap]`) **+ 45 smoke cases.**

### Conventions

- **Case IDs:** `<prefix>-NNN` (e.g. `AD3-031`, `PP1-I04` for integration rows; `SMK-<AREA>-NNN` in smoke). IDs are stable: on a re-run, append new IDs and never renumber.
- **Tags:** `[built]` = run it now · `[partial]` = works but not as intended; the row says how it really behaves and links a finding · `[gap]` = the screen/control isn't built or its backend route is missing; the intended case is written so it's ready when built, and is **expected to fail today**.
- **Result column:** tick ✅ / ❌ per row (☐ = not run). A failing `[gap]` row is recorded, not raised as a new defect, unless it fails differently from what the row says.
- **Atomic rows:** each row states its own account, data and preconditions in the Steps cell, so rows can run in any order. Rows that depend on another app (integration rows) say which.
- **Findings:** `F1xx` client app · `F2xx` provider portal · `F3xx` admin shell/access · `F4xx` admin reference data/settings · `F5xx` admin commerce. The full list is [below](#qc-findings).

---

## Setup

### 1. Run the API (.NET)

Prerequisites: .NET SDK 10.0.4xx (`global.json`), Docker Desktop.

- **Docker (API + MySQL 8.0 + Redis 7):**
  1. Copy `.env.example` to `.env` and fill in local values (`API_PORT`, `MYSQL_*`, `REDIS_HOST_PORT`). Never commit `.env`.
  2. Run `docker compose up -d --build`.
  3. The API listens on `http://localhost:${API_PORT:-8080}`.
- **Or `dotnet run --project src/Ewan.API/Ewan.API.csproj --urls http://0.0.0.0:8000`** with these environment variables:
  - `ConnectionStrings__Ewan` (MySQL)
  - `ConnectionStrings__Redis`
  - the `Laravel__*` settings used locally: `Laravel__JwtSecret`, `Laravel__StorageRoot`, `Laravel__AppUrl` and optionally `Laravel__AssetUrl`, `Laravel__FirebaseCredentials` (push), `Laravel__SmsToken`.

  Ask the dev team for local values. None belong in this repo.
- **Tip:** all three front-ends default to `http://127.0.0.1:8000`. Running the API on port **8000** (`--urls`, or `API_PORT=8000` for compose) means no front-end setting has to change.
- **Check:** open `<api-host>/health`, which must answer `ok` (smoke SMK-ENV-001).

### 2. Seed the database (simulation seeder)

`ConnectionStrings__Ewan=<local connection> dotnet run --project tools/Ewan.Seeder -- reset --yes --scale small --seed 42`

- `reset --yes` drops and recreates the database. `seed` fills an empty one, and refuses one that already has users.
- The seeder refuses to run in Production.
- It prints the row counts and the demo logins. The suite assumes **scale small, seed 42**: 6 providers, 30 clients, about 90 checkouts with orders in every status, wallets, ratings, coupons (including a welcome coupon) and accounting history.
- **Re-runs:** the suite does not reset data between runs. Use fresh names, codes and hex values on each run (unique constraints). Reseed with `reset --yes` when you need a clean baseline.

### 3. Credentials

All seeded accounts share one test-only demo password: the constant `SimulationSeeder.DemoPassword` in `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs`, which the seeder also prints. The suite never writes the value.

| Role | Sign-in | Where |
|---|---|---|
| superadmin | `superadmin@ewan.test` | Admin portal (email + password) |
| admin | `admin@ewan.test` | Admin portal |
| accountant | `accountant@ewan.test` | Admin portal |
| provider (store) | +966 `510001000` (`provider1@ewan.test`) … `510001005` (provider6) | Provider portal (phone + password; phone only) |
| client | +966 `510100000` (`client1@ewan.test`) … `510100029` (client30) | Flutter app (phone + password; email login is broken, F101) |
| banned client | +966 `510100029` (client30) | Negative login cases |

- **OTP codes:** with SMS off (the default; setting `use_sms_service` is not `enable`), every OTP (register, resend, reset, phone change) is **`1111`**.
- **Never change a seeded account's password** in the reset-password cases. Register a fresh account instead.

### 4. Roles — what each may do (FE-1, R-03)

| Role | Allowed | Refused (HTTP 403 → the admin's access-denied page) |
|---|---|---|
| superadmin | everything | — |
| admin | everything except access management | Roles, Permissions, Permission labels, Permission categories, Admins (managers) |
| accountant | Orders (list/open), Returned orders (list/open), Ratings (list), Clients and Providers (list/open), wallet transactions, Withdrawals (list/open/**accept/reject**) | everything else: deleting orders or ratings, charging wallets, editing clients/providers, products, coupons, settings, reference data, sending notifications, access |
| any staff | sign in/out, profile, password, own notifications, home statistics | — |
| client / provider token | — | the whole admin API (403) |

**Known on this build:** the admin portal does not hide menu items or buttons by role (F300). Every role sees everything, and the refusal appears only after the click. The accountant is also bounced from Home (F301), and from the Clients/Providers lists by their country/city filters (F303). Type an allowed URL such as `/withdrawals` to continue.

### 5. Front-ends

| Front-end | Point it at the API | Run | Notes |
|---|---|---|---|
| **Vue Admin** | `.env`: `VITE_BASE_URL=<api>/api/dashboard`, `VITE_BASE_URL_V2=<api>/api/v2/dashboard`, `VITE_GENERAL_URL=<api>/api` | `npm run dev` → `http://localhost:3032` | Opens in Arabic (RTL). The top-bar button toggles the language (cookie `SAAS_DASHBOARD_LANG`). `/402` shows the access-denied (403) page and `/403` shows the too-many-requests page (F313). Over 60 requests per minute looks like access denied (F312) |
| **Vue Provider** | `.env`: `VITE_BASE_URL=<api>/api/provider`, `VITE_BASE_URL_V2=<api>/api/v2/provider`, `VITE_GENERAL_URL=<api>/api` | `npm run dev` → `http://localhost:3030` | Login is phone-only. provider1 has balance 300 and no pending withdrawal; provider2 has a pending one |
| **Flutter client** | `lib/config/server_gate.dart`, `_getBeaseUrl()`: its first line sets `BASE_URL` unconditionally. It must be `http://<host>:<port>/api`: `10.0.2.2` on the Android emulator, the PC's LAN IP on a phone. A developer sets this; testers don't edit code | `flutter run` (debug build; it allows plain HTTP) | Use an emulator **with Google Play**, or a real phone: login and OTP need a push token (F123). Allow location, camera and gallery |

**Card payments (Tap sandbox):** before any card or top-up case, open `https://ewanapp-119ff-default-rtdb.firebaseio.com/payment_mode.json`.
- It must answer `"sandbox"`; then use Tap's sandbox test cards.
- `"none"` disables payments.
- Anything else means **production**: skip all card cases.

**Push notifications** need the API's Firebase credentials for project `ewanapp-119ff`. Without them, skip the push rows; in-app notification lists still work.

**Staff notifications** are not seeded. Have client1 place an order and request a wallet withdrawal in the app; every staff member is then notified.

### 6. Test data to create before the functional run

- A **pending new product**: add one as provider1 in the provider portal. The seed has only pending revisions.
- A **fresh pending withdrawal**: request one in the provider portal or the client app.
- An **unpaid cash order**: place one in the client app. It is needed for the stock-return delete case.
- A **cart**: product details does not open on this build (F100), so fill the cart with **Repeat Order** from My Orders.
- **Note the General settings values** before AD4 and restore them afterwards.

---

## How to run the suite

1. Set up (above), reseed, and create the test data (§6).
2. Run [smoke.md](smoke.md). If anything in sections 0–1 fails (other than the rows tagged `[gap]`), **stop and reject the build**.
3. Run the functional files in this order (later files reuse data from earlier ones):
   1. AD3 / AD4: reference data and settings
   2. AD2 / RB: access and roles
   3. PP1 → PP2
   4. CA1 → CA2 → CA3
   5. AD5 → AD6 → AD7
   6. AD1

   Within a file, sections and rows can run in any order.
4. Mark each row ✅/❌ and file a defect for every ❌ on a `[built]` row, quoting the case ID. For a `[partial]` or `[gap]` row, only check that the behaviour matches what the row records; if it does, link the existing finding.
5. Run each portal in **both languages** at least once (the language/RTL section of each file).
6. Fill in the sign-off table at the top.

---

## Coverage summary

> **Refresh 2026-12-10 (after Z-01).** Three files were added for F-01 … F-08 and Z-01 (91 cases; see the coverage
> matrix §G). Most findings below are now **closed** (fixed in the backend by Q-01 … Q-06, F- and Z-stories — retest,
> the case should pass) or **wont-fix** (front-end work listed in `frontend-handoff/FE-47-consolidated.md`, or a
> recorded Laravel-parity decision — the failure is expected). The status of every finding is in the coverage matrix
> §H; the "gaps at a glance" list below is the first run's picture (e.g. product details and sliders are now ported).


The details are in [coverage-matrix.md](coverage-matrix.md).

- **Features and endpoints traced:** 431 rows. COVERED 260 · PARTIAL 82 · GAP 87 · N/A 2.
- **.NET routes cross-checked:** 385, counting each verb and each client/provider side, plus the retired web routes. Only **5** have no row in any file: 4 unused V1/V2 own-product variants and `/health`.
- **Stories:** S-016…S-054 except S-021, plus R-03/R-04, all have cases. **S-021 (sliders) is not ported**: the admin Sliders screen is a gap. S-043 (checkout) and R-04 are fully covered. Every other story is PARTIAL because at least one of its endpoints has no live UI or a defective screen.
- **FE handoffs:** FE-1…FE-30 each have at least one case. FE-10 (provider store-listing routes) has no live UI in the provider portal, so it is a GAP.

### Gaps at a glance

**Live screens calling routes the .NET API lacks (they fail today):**
- Client app **product details**: `GET /api/v2/client/products/{id}`, FN-1 / F100. This also blocks add-to-cart, variants and the reviews screen.
- Admin **Sliders**: S-021, F410 / F315.
- Admin `/providers/requests`, URL-only: `change-provider-status`, `providers/{id}/toggle-active-user`, `DELETE providers/{id}`; F511.
- Admin `/profile/provider`, URL-only: F314.
- Client push-token sync: `contributor/fcm_update`, F122. It fails silently.

**Backend features with no live screen:**
- Rate titles CRUD (F411).
- Provider returns decision, list and accept/refund (F223 / F130); provider ratings (F224); the provider's own withdrawal history (F206).
- Provider store-listing routes (FE-10).
- Account features the provider portal doesn't offer: delete account, notification toggle, extra phone.
- Admin: variant delete and add-stock, single image delete, verification stats, `products_without_paginate` (F510 / F515); `delete_provider_category`; `withdrawals/{id}`; `rates/{id}`; `managers/{id}/active`.
- Side-bar and permission APIs (`admin_side_bar`, `get_my_permissions`, `get_my_control_permissions`): never called, which is the root cause of F300.
- Contact-us inbox: client messages are stored but have no admin screen.
- Client: delete-all and unread-count notifications; v2 favourites; return policy (`client/return_policy`).
- VAT, shipping mode/price, contact e-mail and app-store links: not editable in General settings (F407).

---

## QC findings

**Type:** Bug = built but wrong · Gap = missing feature (must be built) · Design = works as the project intends but confusing or inconsistent; flag it as a decision. **Side:** FE / BE / both. The case IDs are in each functional file's *Known limitations* section.

Several findings are the same issue seen from different areas:
- **F300** = F400 = F501: no role-aware UI.
- **F410** = F315: sliders.
- **F402** = F502: empty delete pop-up.
- **F403** = F503 ≈ F308: untranslated or raw messages.
- **F223** = F130: no returns screen.

### High

| ID | Type | Side | Finding |
|---|---|---|---|
| F100 | Gap | BE | `GET /api/v2/client/products/{id}` is not implemented. Product details never opens in the `release` app, which also blocks add-to-cart, variants and the reviews screen |
| F114 | Design (security, E1) | BE | Card payments and wallet top-ups are not verified with Tap; they are only flagged for the accountant |
| F200 | Bug | BE | Provider password reset can't finish for Saudi numbers: check-code requires 10–23 digits, but 966 phones are 9 digits |
| F201 | Bug | both | A client account signing in to the provider portal gets "complete your registration" with a working token, and finishing the form turns the client into a provider |
| F214 | Bug | both | Provider product details looks up the id as a store-listing id, unscoped, so it shows the wrong product, another store's listing or an error |
| F300 | Gap | FE | The admin portal has no role-aware UI: menu and buttons show for every role, and the FE permission keys don't match the API keys (= F400, F501) |
| F301 | Bug | FE | Home calls products/orders/withdrawals for every role, so the accountant and custom roles bounce to access denied after sign-in ("Back to home" loops) |
| F303 | Bug | FE | The accountant can't open the Clients/Providers lists it is entitled to: their country/city filters need `countries.index` / `cities.index` |
| F410 | Gap | BE | The Sliders screen is in the menu but S-021 is not ported to .NET, so it fails for every role (= F315) |
| F500 | Bug | both | Background calls without permission (filters, Home alerts, global search) push the accountant to access denied |

### Medium

| ID | Type | Side | Finding |
|---|---|---|---|
| F101 | Bug | FE | Client email login sends neither the email nor the phone, so it always fails with "phone is required" |
| F104 | Bug | BE | Client phone change and the contact form require 10–23 digits, so 9-digit Saudi numbers are refused |
| F106 | Gap | FE | Client product list: the colour/size/feature filters are commented out; only price works |
| F107 | Bug | BE | Page 2+ of a filtered product list drops the filters |
| F108 | Bug | both | My Orders (15 per page) and Notifications (20 per page) never load page 2 (`linkss` typo) |
| F109 | Bug | FE | Return and Rate show only for finished orders; FE-23 allows returns once delivered |
| F111 | Gap | FE | No way to re-rate an item; half stars are disabled (FE-24) |
| F113 | Bug | FE | The withdrawal account number is sent with display spaces, so 16 digits become 19 characters and exceed the server's 18 |
| F120 | Design | BE | The cart's coupon preview accepts inactive or expired codes; they are refused only at checkout |
| F129 | Bug | both | Top-up limits are checked only after Tap has charged the card, so money can be taken but not credited |
| F130 | Gap | FE | The provider portal has no screen to accept or reject returns (= F223) |
| F203 | Design | BE | A provider banned or deactivated while signed in keeps working until logout |
| F205 | Bug | FE | Provider notifications for new orders, cancellations and returns aren't recognised: they show as "Management" with no link |
| F206 | Gap | both | The provider can't see their withdrawal requests, statuses or reject reasons |
| F212 | Bug | BE | Provider sign-up wants a 9-digit store phone, but Profile › Store wants 10–23 digits |
| F215 | Bug | both | Removing a saved image on Edit product isn't saved, so the image returns |
| F216 | Gap | FE | The provider product form has no colour/size/feature variants (section commented out) |
| F218 | Design | BE | The provider edit-form URL loads another store's product; saving is refused (Laravel parity) |
| F219 | Bug | FE | Orders in "exit from the store" show no action buttons, although the API allows the next steps |
| F223 | Gap | FE | The provider portal has no returns list or return decision |
| F302 | Bug | FE | Admin global search queries every group, so a 403 on one group navigates to access denied while typing |
| F304 | Bug | FE | The accountant can't open their own Profile: the phone-code picker needs `countries.index` |
| F305 | Bug | both | A deactivated staff member or an app token gets 403 everywhere, logout included, and is stuck (the FE signs out only on 401) |
| F307 | Bug | both | The Permissions form offers Laravel-era route names, so UI-created permissions grant nothing, and editing a seeded one breaks that right for every role |
| F310 | Design | BE | Admin profile save requires an e-mail ending in `@letters.com`, so seeded `@ewan.test` staff can't save their profile unchanged |
| F312 | Design | both | The 60-requests-per-minute rate limit answers 403, which looks like access denied |
| F402 | Bug | FE | A refused in-use delete shows an empty "Sorry!" pop-up: the API sends `messages` and the dialog reads `message` (= F502) |
| F406 | Bug | BE | The `min_provider_wallet` rule is `max:0`, so any positive minimum is refused |
| F407 | Gap | both | VAT, shipping mode/price, contact e-mail and app-store links can't be edited from the dashboard |
| F411 | Gap | FE | Rate titles have a backend but no admin screen |
| F412 | Bug | BE | Deleting a main category has no in-use guard: its sub-categories become main and its products keep the link |
| F415 | Gap | BE | The category flag `provider_add_product` is stored but never read |
| F416 | Bug | FE | The client cancel dialog loads reasons without a type, so provider reasons show too |
| F417 | Gap | FE | The provider reject dialog is free text and never offers the dashboard's provider reasons |
| F504 | Bug | FE | When two staff accept the same withdrawal, the second gets a toast but the list doesn't reload (FE-26) |
| F505 | Bug | FE | The legacy `/products` list sends `status=`, which the API ignores, so its status filter does nothing |
| F507 | Gap | FE | The admin product form has no price, offer, stock, limit, features or size-guide fields |
| F508 | Bug | FE | Removing an existing image in the admin edit form only hides it; the image stays after Save |
| F511 | Bug | FE | `/providers/requests` calls routes .NET lacks (accept/reject, toggle, delete) and lists every provider |

### Low

| ID | Type | Side | Finding |
|---|---|---|---|
| F102 | Gap | FE | The main-category stepper is never opened |
| F103 | Design | both | The app and server password rules use different special characters |
| F105 | Design | FE | On a 401 the app shows Login but keeps the stored user |
| F110 | Bug | FE | The app checks the misspelt status `provider_rejected`, so Repeat Order is missing on store-rejected orders |
| F112 | Gap | FE | No unread badge and no "delete all" for notifications |
| F115 | Bug | FE | A failed or cancelled Tap payment still shows the Confirmation screen |
| F116 | Design | FE | "Cancel the order" on the Bill screen only navigates back |
| F117 | Bug | FE | Some app toasts are hard-coded in English |
| F118 | Bug (verify after F100) | BE | Review `images` came back as an object in Laravel, which broke the reviews screen |
| F119 | Design | both | Tapping a push always opens the Notifications tab; an open order screen isn't refreshed |
| F121 | Gap | both | Social login: the UI is commented out and the route is not in .NET |
| F122 | Gap | BE | `contributor/fcm_update` is not in .NET (fails silently) |
| F123 | Design | both | Login and OTP need a push token, so the emulator must have Google Play |
| F124 | Bug | FE | The guest cart badge is always 0 (inverted guest-token condition) |
| F125 | Bug | BE | The free-shipping threshold shown in the cart is not applied at checkout (E-43a) |
| F126 | Bug | FE | A 0-star review gets a late server error |
| F127 | Bug | FE | A 1-character checkout note gets a late server error |
| F128 | Bug | both | The store page gets an empty store name and crashes if a store category has no sub-category |
| F202 | Bug | FE | A staff sign-in on the provider portal shows a generic "Sign-in failed" |
| F204 | Design | FE | Provider sign-in errors (402/403) flash the error pages |
| F207 | Gap | BE | No provider notification on withdrawal accept/reject |
| F208 | Bug | FE | The provider language switch saves the language being left |
| F209 | Design | FE | Provider login takes a phone only, though the API accepts e-mail |
| F210 | Gap | FE | No provider screens for delete account, notification toggle, extra phone, counters or help pages |
| F211 | Design | both | Provider "unread" notifications are tracked per browser |
| F213 | Design | BE | The "pending changes" refusal on product edit is English-only |
| F217 | Gap | FE | Provider product lists have no "view details" action and no export |
| F220 | Bug | FE | A stale second Accept says "saved, but the server reported an error" instead of not found |
| F221 | Bug | FE | The provider orders Payment filter has no Wallet option |
| F222 | Design | BE | The order timeline marks only "pending" as done (E-45a, owner decision) |
| F224 | Gap | FE | No provider ratings screen |
| F225 | Gap | FE | Provider reject/cancel dialogs are free text only |
| F226 | Design | FE | Dead accept/reject buttons on the provider product page call a missing route (never shown) |
| F227 | Design | BE | The provider orders list has no total, so tabs show "15+" and the pager is previous/next only |
| F228 | Design | BE | A provider withdrawal request notifies no staff |
| F229 | Design | FE | Every provider product save lands on "Pending review" |
| F306 | Design | FE | Stale help texts on the Roles page and the category delete confirmation |
| F308 | Design | BE | Raw translation keys or Arabic text in the English UI (Laravel parity) |
| F309 | Design | BE | A role can never be deleted, even an unused one (Laravel parity) |
| F311 | Bug | BE | Notification show/read/delete accept any staff member's notification (FE-28 says own only) |
| F313 | Design | FE | Error-page URLs are swapped (`/402` ↔ `/403`) |
| F314 | Gap | FE | `/profile/provider` is a dead URL-only page; its endpoints don't exist |
| F315 | Gap | BE | = F410 (seen in the role matrix) |
| F316 | Design | FE | "Selected users" in Send notification lists clients only |
| F317 | Design | BE | For superadmin, `get_my_permissions` answers 422 and `admin_side_bar` answers `[]` |
| F318 | Design | both | Orders in "exit from the store" are counted nowhere on Home |
| F401 | Design | FE | Route permission keys don't match the API keys; cancel-reason add/edit keys are swapped |
| F403 | Bug | BE | The English "something went wrong" text is Arabic (= F503) |
| F404 | Bug | BE | Raw translation keys as toasts (`dashboard/api.update.fail`, settings save) |
| F405 | Bug | FE | The country delete confirmation still says cities stay linked, though in-use deletes are refused |
| F408 | Gap | FE | The district form has no map/polygon area |
| F409 | Design | both | The form allows only whole digit counts, so FE-3's 9.5 rounding can't be reached from the UI |
| F413 | Bug | BE | Category search is `(level AND name) OR description`, so the sub-category list can show unrelated rows |
| F414 | Bug | BE | Feature search matches the whole name only |
| F418 | Design | FE | Content lists sort by ordering only within the page |
| F419 | Bug | FE | The app shows Privacy under a menu item labelled "Return policy" |
| F420 | Gap | FE | The app's Contact Us ignores phone, WhatsApp, address and Snapchat/TikTok |
| F421 | Bug | FE | Switching a sub-category to main fails with the colour/size error |
| F422 | Design | FE | The cities list has no country column or filter |
| F503 | Bug | BE | = F403 (orders/finance messages) |
| F506 | Bug | FE | Legacy list: a failed Verify shows a success toast, and Reject has no required reason |
| F509 | Bug | FE | Edit product: colour/size options are empty until a category is re-ticked |
| F510 | Gap | FE | No UI to delete a variant or add stock; the dead call targets `feature/{id}/details/{id}` (AN-10) |
| F512 | Gap | FE | The provider page's Products tab has no search (FE-12 fix unused) |
| F513 | Design | BE | Verify/reject success messages are English-only |
| F514 | Design | FE | Image and size-guide changes show as URL text, not thumbnails |
| F515 | Gap | FE | Products-area backend features have no UI (stats, `products_without_paginate`, …) |
| F516 | Gap | FE | Banned clients aren't marked; no ban/unban action |
| F517 | Design | FE | Forms require fields the API treats as optional (avatars, store image, coupon image/limits) |
| F518 | Design | FE | A single date shows as an active filter on Orders, though dates filter only in pairs |
| F519 | Design | FE | The wallet transfer accepts 0 < amount < 1; the API requires at least 1 |
