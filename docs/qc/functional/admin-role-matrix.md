# Functional Tests — Admin Dashboard: Role Matrix (who can do what, and what the tester sees)

## Story objective (what we're verifying)

Since the .NET rewrite every dashboard API call is checked against the signed-in staff member's role (R-03, FE-1).
This file is the **one consolidated matrix** for the whole Vue admin: for every live side-bar entry / screen and every
primary action it lists, per seeded role (**superadmin**, **admin**, **accountant**), what the tester must see —
*works*, *Access-denied page*, *error toast/dialog*, or *hidden button*. It also covers app (client/provider) tokens and
a **custom role** created in the Roles screen. Functional depth of each screen lives in the screen's own file; here
only access is tested.

**Rules applied** (from `dashboard-permissions.json` + the seeded roles):
- Every staff member may: sign in/out, profile, change password, own notifications (list, view, mark read, delete),
  Home statistics, side bar, my-permissions. Everything else needs a key `{resource}.{action}`.
- A role with `{res}.update` or `{res}.destroy` may also list `{res}`; `{res}.index` may also open one item.
- **superadmin** = everything. **admin** = everything except `role.*`, `permission.*`, `permission_category.*`,
  `permission_label.*`, `managers.*`. **accountant** = only `orders.index/show`, `return_orders.index/show`,
  `rates.index`, `client.index/show`, `provider.index/show`, `wallet.index`, `withdrawals.index/show/update`.
- What the FE does with a refusal (HTTP 403): its axios interceptor navigates to `/402`, which renders the
  **Access-denied page** (large "403", lock icon, *You don't have access to this page*, **Back to home**, **Go back**).
  A refused delete first flashes the delete-failure dialog; a refused save on a form with unsaved edits first shows
  the browser's "unsaved changes" confirm (accept it to see the page).
- **The FE hides nothing by role** (F300): the role store is never filled, so every menu item, "+" link, quick-dock
  action and add/edit/delete button is visible to every role. Every row below where a role is refused is therefore
  also a mismatch "button shown but unusable" (F300) unless stated otherwise.

**Screens:** every route reachable from `src/router/index.ts` + `layouts/default/Sidebar.vue` (+ quick dock, global
search, top bar). **Stories:** R-03 (enforcement) plus each screen's story (S-016…S-054). **Handoffs:** FE-1, FE-2,
FE-9, FE-29.

**Tester notes**
- Use three browser profiles (or one normal + two private windows) signed in as `superadmin@ewan.test`,
  `admin@ewan.test`, `accountant@ewan.test` (demo password, see README).
- **Accountant:** do not start from Home (it bounces to Access denied, F301). After sign-in, type the target URL
  directly (e.g. `/withdrawals`) or use the side bar from an allowed page.
- "Works" = the list loads real seed data, and the action completes with its success toast; destructive "works" rows
  use throw-away data you create first (named `QA …`).

> Run every row **through the UI**. Tags: `[built]` testable now · `[partial]` works but not as intended (note actual
> behaviour + finding) · `[gap]` not built / no backend (case written for when it is, or API fallback).
> Mark each row ✅/❌ in Result.

## Matrix at a glance (reference — the test rows follow)

✔ = works · ✖ = refused → Access-denied page · ✖* = permitted by the role but the screen still ends on Access denied (FE bug) · — = no backend

| Screen (route) | Action | API key | superadmin | admin | accountant | Control shown to all? |
|---|---|---|---|---|---|---|
| Home `/` | view | staff (+ orders/products/withdrawals lists) | ✔ | ✔ | ✖* F301 | yes |
| Global search (top bar) | search | orders/products/category/client/provider `.index` | ✔ | ✔ | ✖* F302 | yes |
| Bell / Notifications `/notifications` | list, view, mark read, delete own | staff | ✔ | ✔ | ✔ | yes |
| Send notification `/notifications/form` | send | `notifications.store` | ✔ | ✔ | ✖ | yes (F300) |
| Profile `/profile` | view / save | staff (+ `countries.index` for the phone picker) | ✔ | ✔ | ✖* F304 | yes |
| Change password `/profile/reset-password` | save | staff | ✔ | ✔ | ✔ | yes |
| Products (Verified / Pending / Rejected) | list, open | `products.index/show` | ✔ | ✔ | ✖ | yes |
| Products | add / edit / delete | `products.store/update/destroy` | ✔ | ✔ | ✖ | yes |
| Products | verify / reject | `products.update` | ✔ | ✔ | ✖ | yes |
| Categories `/categories` (+ sub-categories) | list / add / edit / delete | `category.*` | ✔ | ✔ | ✖ | yes |
| Sizes `/sizes` | list / add / edit / delete | `size.*` | ✔ | ✔ | ✖ | yes |
| Product Features `/features` | list / add / edit / delete | `feature.*` | ✔ | ✔ | ✖ | yes |
| Colors `/colors` | list / add / edit / delete | `color.*` | ✔ | ✔ | ✖ | yes |
| Orders `/orders` | list, open | `orders.index/show` | ✔ | ✔ | ✔ | yes |
| Orders | delete | `orders.destroy` | ✔ | ✔ | ✖ | yes (F300) |
| Returned orders `/returned-orders` | list, open | `return_orders.index/show` | ✔ | ✔ | ✔ | yes |
| Rates `/rates` | list | `rates.index` | ✔ | ✔ | ✔ | yes |
| Rates | delete | `rates.destroy` | ✔ | ✔ | ✖ | yes (F300) |
| Providers `/providers` | list | `provider.index` (+ `countries.index`, `cities.index` filters) | ✔ | ✔ | ✖* F303 | yes |
| Provider details `/providers/show/:id` | open (orders, products, wallet) | `provider.show/index`, `wallet.index` | ✔ | ✔ | ✔ | yes |
| Providers | add / edit / delete | `provider.store/update/destroy` | ✔ | ✔ | ✖ | yes |
| Clients `/users` | list | `client.index` (+ `countries.index` filter) | ✔ | ✔ | ✖* F303 | yes |
| Client details `/users/show/:id` | open (orders, wallet) | `client.show/index`, `wallet.index` | ✔ | ✔ | ✔ | yes |
| Clients | add / edit / delete | `client.store/update/destroy` | ✔ | ✔ | ✖ | yes |
| Client / provider wallet | transfer balance (charge) | `wallet.update` | ✔ | ✔ | ✖ | yes (F300) |
| Withdrawals `/withdrawals` | list, accept, reject | `withdrawals.index/update` | ✔ | ✔ | ✔ | yes |
| Sliders `/sliders` | list / add / edit / delete | `slider.*` | — F315 | — F315 | — / ✖ | yes |
| Coupons `/coupons` | list / add / edit / delete | `coupon.*` | ✔ | ✔ | ✖ | yes |
| Settings hub `/scope-settings` | open | none (no API) | ✔ | ✔ | ✔ (cards only) | yes |
| General settings `/scope-settings/settings` | view / save | `settings.index/store` | ✔ | ✔ | ✖ | yes |
| About / Terms / Privacy | list / add / edit / delete | `about.*`, `terms.*`, `privacy.*` | ✔ | ✔ | ✖ | yes |
| Countries / Cities / Districts | list / add / edit / delete | `countries.*`, `cities.*`, `districts.*` | ✔ | ✔ | ✖ | yes |
| Cancellation reasons `/cancel-reasons` | list / add / edit / delete | `reject_reason.*` | ✔ | ✔ | ✖ | yes |
| Admins `/admins` | list / add / edit / delete | `managers.*` | ✔ | ✖ | ✖ | yes (F300) |
| Roles `/roles` | list / add / edit / delete | `role.*` | ✔ | ✖ | ✖ | yes (F300) |
| Permissions `/permissions` | list / add / edit / delete | `permission.*` | ✔ | ✖ | ✖ | yes (F300) |
| Permission categories `/permission-categories` | list / add / edit / delete | `permission_category.*` | ✔ | ✖ | ✖ | yes (F300) |
| Permission labels `/permission-labels` | list / add / edit / delete | `permission_label.*` | ✔ | ✖ | ✖ | yes (F300) |

## A. Who may enter the admin portal (FE-1)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-001 | `[built]` Client and provider credentials refused at sign-in | `/auth/login` with `client1@ewan.test` + demo password; then `provider1@ewan.test` | Both: validation toast "The selected email is invalid."; not signed in (AD1-008/009) | ☐ |
| RB-002 | `[built]` Client token cannot use the portal | Get client1's app token (API tool: client login, or ask a developer) → in the admin tab DevTools > Local Storage set `token_ewan` to it → reload `/` | Access-denied page; the top bar shows no profile name (profile refused); opening Orders, Notifications or Profile also gives Access denied; nothing from the dashboard is shown | ☐ |
| RB-003 | `[built]` Provider token cannot use the portal | Same as RB-002 with provider1's token | Same as RB-002 | ☐ |
| RB-004 | `[partial]` App token cannot sign out of the portal | In RB-002's state click profile > Logout (if visible) or open `/profile` > Logout | **Actual (F305):** nothing happens (403 is not treated as signed-out); clear site data to recover | ☐ |
| RB-005 | `[gap]` API fallback: app token on dashboard endpoints | API tool with client1's token: GET `/api/dashboard/statistics`, GET `/api/dashboard/notifications`, POST `/api/dashboard/logout` | Each 403 `{"status":"fail","message":"ليس لديك صلاحيات الدخول","data":null}` | ☐ |
| RB-006 | `[built]` No token | Signed out, open `/orders` | Sign-in page (not the Access-denied page) | ☐ |
| RB-007 | `[built]` Inactive staff refused everywhere | See AD1-025 (deactivated manager with open session) | Access-denied page on every screen; sign-in refused afterwards | ☐ |

## B. Shell: Home, search, notifications, profile, quick dock

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-010 | `[built]` Home — superadmin | Sign in as superadmin | Full Home (alerts, KPIs, charts, status, commission, partners) | ☐ |
| RB-011 | `[built]` Home — admin | Sign in as admin | Full Home, same sections | ☐ |
| RB-012 | `[partial]` Home — accountant | Sign in as accountant | **Actual (F301):** Access-denied page shortly after Home starts; "Back to home" loops. **Intended:** Home with orders KPIs, withdrawals alert and partners only | ☐ |
| RB-013 | `[built]` Global search — superadmin / admin | Type `Classic`, then `51010000` | Groups orders, products, categories, clients, providers as applicable; no Access-denied page | ☐ |
| RB-014 | `[partial]` Global search — accountant | From `/withdrawals` type `Classic` | **Actual (F302):** Access-denied page while typing (products/categories refused). **Intended:** only Orders/Clients/Providers groups | ☐ |
| RB-015 | `[built]` Own notifications — all roles | As each role open the bell and `/notifications`: Unread tab, mark one read, open one, delete one | Works for all three roles | ☐ |
| RB-016 | `[built]` Send notification — superadmin / admin | As each: Send notification → Clients → title `QA RB send`, body `Role check` → Send | Success toast; client1 receives it | ☐ |
| RB-017 | `[partial]` Send notification — accountant | As accountant: inbox shows **Send notification** (F300) → Clients → valid text → Send | Access-denied page; client1 receives nothing. **Intended:** button hidden | ☐ |
| RB-018 | `[built]` Profile — superadmin / admin | As each open `/profile` | Account form loads (saving rules: AD1-131..137) | ☐ |
| RB-019 | `[partial]` Profile — accountant | As accountant open `/profile` | **Actual (F304):** Access-denied page (phone-code picker needs `countries.index`). **Intended:** own profile opens | ☐ |
| RB-020 | `[built]` Change password — all roles | As each role `/profile/reset-password` → change and restore | Works for all three | ☐ |
| RB-021 | `[partial]` Quick dock — accountant | As accountant (from `/withdrawals`) click each dock action | **Actual (F300):** all 6 actions shown; each ends on Access denied (on load or on save). **Intended:** dock hidden or empty for this role | ☐ |
| RB-022 | `[partial]` Side bar — admin and accountant | Compare the side bar of the three roles | **Actual (F300):** identical for all roles (all 8 groups, every "+" add link). **Intended:** admin without Access group; accountant only Orders, Returned orders, Rates, Providers, Users, Withdrawals (+ Home, Notifications) | ☐ |

## C. Catalog screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-030 | `[built]` Products — superadmin | Catalog > Products > Verified / Pending / Rejected; open a product; add `QA RB product` (+ side-bar "+"); edit it; delete it | Lists load; detail opens; add/edit/delete succeed with toasts | ☐ |
| RB-031 | `[built]` Products — admin | Repeat RB-030 as admin | Same as superadmin | ☐ |
| RB-032 | `[built]` Verify / reject — superadmin and admin | As each, Products > Pending → Verify one product; Reject another with reason `Blurry photos` | Success toasts; products move to Verified / Rejected | ☐ |
| RB-033 | `[built]` Products lists — accountant refused | As accountant click Products > Verified, Pending, Rejected | Access-denied page each time | ☐ |
| RB-034 | `[built]` Product detail / verify — accountant refused | As accountant open `/products/show/<id of a pending product>` | Access-denied page; no Verify/Reject possible; product still Pending (check as superadmin) | ☐ |
| RB-035 | `[built]` Add product — accountant refused | As accountant side bar "+" next to Products (`/products/form`) | Access-denied page (form lists refused) | ☐ |
| RB-036 | `[built]` Categories — superadmin / admin | As each: Categories list, open a main category's sub-categories, add `QA RB cat`, edit, delete it | All work | ☐ |
| RB-037 | `[built]` Categories — accountant refused | As accountant: Categories; `/categories/form`; `/categories/<Women id>/sub-categories` | Access-denied page each time | ☐ |
| RB-038 | `[built]` Sizes — superadmin / admin | As each: list, add `QA-RB`, edit, delete | All work | ☐ |
| RB-039 | `[built]` Sizes — accountant refused | As accountant: Sizes; `/sizes/form` | Access-denied page | ☐ |
| RB-040 | `[built]` Product Features — superadmin / admin | As each: list, add `QA RB feature` with one value, edit, delete | All work | ☐ |
| RB-041 | `[built]` Product Features — accountant refused | As accountant: Product Features; `/features/form` | Access-denied page | ☐ |
| RB-042 | `[built]` Colors — superadmin / admin | As each: list, add `QA RB color` #123456, edit, delete | All work | ☐ |
| RB-043 | `[built]` Colors — accountant refused | As accountant: Colors; `/colors/form` → fill → Save | Access-denied page (list); on the form, Save → Access-denied page and no color created | ☐ |

## D. Orders, returns, ratings

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-050 | `[built]` Orders list & detail — all roles | As each role: Orders → tabs, Client/Provider filters, open an order | Works for all three (accountant included) | ☐ |
| RB-051 | `[built]` Delete order — superadmin / admin | As each delete a `client_cancel` order (note its code) → confirm | Success toast; order gone from the list | ☐ |
| RB-052 | `[partial]` Delete order — accountant | As accountant: the row trash icon is visible (F300) → click → confirm | Failure dialog flashes, then Access-denied page; as superadmin the order still exists. **Intended:** trash hidden | ☐ |
| RB-053 | `[built]` Saved views — all roles | As each role save a view on Orders (AD1-080) | Works (browser-only feature) | ☐ |
| RB-054 | `[built]` Returned orders — all roles | As each role: Returned orders list → open one | Works for all three | ☐ |
| RB-055 | `[built]` Rates list — all roles | As each role: Rates (date filter from/to) | Works for all three | ☐ |
| RB-056 | `[built]` Delete rating — superadmin / admin | As each delete one rating → confirm | Success toast; row removed | ☐ |
| RB-057 | `[partial]` Delete rating — accountant | As accountant: trash visible (F300) → delete → confirm | Access-denied page; rating still listed for superadmin. **Intended:** trash hidden | ☐ |

## E. Providers and clients (incl. wallet)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-060 | `[built]` Providers — superadmin / admin | As each: Providers list (country/city filters), open provider1 (orders, products, wallet tabs), add `QA RB store`, edit, delete it | All work | ☐ |
| RB-061 | `[partial]` Providers list — accountant | As accountant click Partners > Providers | **Actual (F303):** Access-denied page — the list's Country/City filters load countries/cities, which accountant may not read. **Intended:** list opens (role has `provider.index`) | ☐ |
| RB-062 | `[built]` Provider details — accountant | As accountant open `/providers/show/<provider1 id>` | Details, orders, products and wallet history load (allowed) | ☐ |
| RB-063 | `[built]` Provider add / edit / delete — accountant refused | As accountant: `/providers/form`; Edit button on provider1's details; (delete only reachable from the refused list) | Access-denied page; provider1 unchanged | ☐ |
| RB-064 | `[built]` Clients — superadmin / admin | As each: Users (clients) list (country filter, search), open client1 (orders, wallet), add `QA RB client`, edit, delete it | All work | ☐ |
| RB-065 | `[partial]` Clients list — accountant | As accountant click Partners > Users | **Actual (F303):** Access-denied page (country filter needs `countries.index`). **Intended:** list opens | ☐ |
| RB-066 | `[built]` Client details — accountant | As accountant open `/users/show/<client1 id>` | Details, orders and wallet history load | ☐ |
| RB-067 | `[built]` Client add / edit — accountant refused | As accountant: `/users/form`; Edit on client1's details | Access-denied page; client1 unchanged | ☐ |
| RB-068 | `[built]` Charge wallet — superadmin / admin | As each: client1 details > wallet > Transfer balance → Deposit `10` → Save | Success toast; balance +10 and a new "charge" movement | ☐ |
| RB-069 | `[partial]` Charge wallet — accountant | As accountant on client1 details: **Transfer balance** is offered (F300) → Deposit `10` → Save | Access-denied page; balance unchanged (check as superadmin). **Intended:** button hidden | ☐ |
| RB-070 | `[gap]` Provider requests (URL-only) | As superadmin open `/providers/requests` → accept / refuse a request | Screen is not in the menu and its accept/refuse call does not exist in .NET (AN-7) — record; covered by the providers file | ☐ |

## F. Finance

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-075 | `[built]` Withdrawals list — all roles | As each role: Withdrawals, tabs All / Pending / Accepted / Rejected | Works for all three | ☐ |
| RB-076 | `[built]` Accept withdrawal — all roles | Precondition: three pending client withdrawals (client1 app). As superadmin, admin and accountant each accept one | Success toast each time; row moves to Accepted; the client's wallet is debited | ☐ |
| RB-077 | `[built]` Reject withdrawal — all roles | As each role reject one pending request with reason `QA reject` | Success toast; row moves to Rejected | ☐ |

## G. Marketing

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-080 | `[gap]` Sliders — every role | As superadmin, admin and accountant open Marketing > Sliders; try `/sliders/form` → Save | **Actual (F315):** the list shows its load-error state (the dashboard slider endpoints are not implemented in .NET, S-021), for every role; save fails. **Intended:** superadmin/admin manage sliders; accountant refused | ☐ |
| RB-081 | `[built]` Coupons — superadmin / admin | As each: Coupons list, add `QARB10` (10 %), edit, delete | All work | ☐ |
| RB-082 | `[built]` Coupons — accountant refused | As accountant: Coupons; quick-dock "Add coupon" → fill → Save | Access-denied page; no coupon created | ☐ |
| RB-083 | `[built]` Notifications — see RB-015..017 | — | — | ☐ |

## H. Settings

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-085 | `[built]` Settings hub — all roles | As each role open Settings (`/scope-settings`) | The hub with cards General, About, Terms, Privacy, Countries, Cities, Districts opens for everybody (no data loaded) | ☐ |
| RB-086 | `[built]` General settings — superadmin / admin | As each: open General → change WhatsApp number → Save → restore | Loads; save success toast | ☐ |
| RB-087 | `[built]` General settings — accountant refused | As accountant click the General card | Access-denied page | ☐ |
| RB-088 | `[built]` About / Terms / Privacy — superadmin / admin | As each: open About, add a section `QA RB`, edit, delete; open Terms and Privacy | All work | ☐ |
| RB-089 | `[built]` About / Terms / Privacy — accountant refused | As accountant click About, Terms, Privacy | Access-denied page each | ☐ |
| RB-090 | `[built]` Countries / Cities / Districts — superadmin / admin | As each: open each list; add `QA RB` record, edit, delete (unused record) | All work | ☐ |
| RB-091 | `[built]` Countries / Cities / Districts — accountant refused | As accountant click Countries, Cities, Districts | Access-denied page each | ☐ |
| RB-092 | `[built]` Cancellation reasons — superadmin / admin | As each: list, add `QA RB reason` (client), edit, delete | All work | ☐ |
| RB-093 | `[built]` Cancellation reasons — accountant refused | As accountant click Cancellation reasons; `/cancel-reasons/form` → Save | Access-denied page; nothing created | ☐ |

## I. Access screens (detail in admin-access-control.md)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-095 | `[built]` Access group — superadmin | As superadmin open Admins, Roles, Permissions, Permission Categories, Permission Labels | All lists load; add/edit work (AD2 A–E) | ☐ |
| RB-096 | `[built]` Access group — admin refused | As admin open each of the five | Access-denied page each (AD2-091..098) | ☐ |
| RB-097 | `[built]` Access group — accountant refused | As accountant open each of the five | Access-denied page each (AD2-100..104) | ☐ |

## J. Custom role with only "View Countries"

Precondition: role **QA Countries viewer** with only **View Countries** (`countries.index`) (AD2-004) and manager
`qa.viewer@ewan.com` (+966 510009004, Active) with that role (AD2-120). Sign in as qa.viewer.

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-100 | `[partial]` Landing page | Sign in as qa.viewer | **Actual (F301):** Home bounces to the Access-denied page (no orders/products/withdrawals rights). **Intended:** Home without sections ("no access" empty state) | ☐ |
| RB-101 | `[partial]` Menu | Look at the side bar and quick dock | **Actual (F300):** the full menu and all dock actions. **Intended:** only Home, Notifications and Settings > Countries | ☐ |
| RB-102 | `[built]` Countries list works | Open `/scope-settings/countries/all` (Settings hub > Countries) | Saudi Arabia and Egypt listed; search works | ☐ |
| RB-103 | `[built]` Add country refused | Countries > Add → name `QA Land`, code 999, digits 9 → Save | Access-denied page (after the unsaved-changes confirm); no `QA Land` in the list (check as superadmin) | ☐ |
| RB-104 | `[built]` Edit country refused | Edit Egypt → change English name → Save | Access-denied page; Egypt unchanged | ☐ |
| RB-105 | `[built]` Delete country refused | Delete icon on a country → confirm | Failure dialog flashes, then Access-denied page; country still there | ☐ |
| RB-106 | `[built]` Other lists refused | Open Cities, Orders, Withdrawals, Clients | Access-denied page each | ☐ |
| RB-107 | `[built]` Always-allowed staff features | Bell, Notifications inbox, `/profile` (works: this role may read countries), Change password | All work | ☐ |
| RB-108 | `[built]` Granting more takes effect at once | Keep qa.viewer signed in; as superadmin add **View Withdrawals** to the role → qa.viewer opens Withdrawals | Withdrawals list loads; Accept/Reject still refused (needs `withdrawals.update`) → Access-denied page on Accept | ☐ |
| RB-109 | `[built]` Revoking takes effect at once | As superadmin remove **View Countries** from the role (keep View Withdrawals) → qa.viewer reloads Countries | Access-denied page | ☐ |

## K. Cross-cutting refusal behaviour

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-115 | `[built]` Refused page keeps the shell | Any refused case above | Side bar and top bar stay; only the content area shows the Access-denied page; Go back returns to the previous page | ☐ |
| RB-116 | `[built]` Refused save on a dirty form | As accountant open `/colors/form`, type a name → Save | Browser "unsaved changes" confirm; **OK** → Access-denied page; **Cancel** → stay on the form (record the error toast, if any) | ☐ |
| RB-117 | `[built]` Refused delete | As accountant delete an order (RB-052) | Delete-failure dialog with the server text "ليس لديك صلاحيات الدخول" for ~2 s plus the Access-denied page | ☐ |
| RB-118 | `[built]` Language of the refusal | Repeat RB-033 in Arabic and in English | Access-denied page fully translated in both | ☐ |
| RB-119 | `[partial]` Too many requests looks like "no access" | Any role: trigger more than 60 requests in a minute (AD1-053) | **Actual (F312):** Access-denied page, not "Too many requests" — testers must not log it as a permission bug | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| RB-120 | `[built]` Role change of a seeded manager | As superadmin change `accountant@ewan.test`'s role to **Admin** (Admins > edit) → accountant (signed in) opens Coupons → change the role back to **Accountant** → reload Coupons | First Coupons loads; after the revert Access-denied page | ☐ |
| RB-121 | `[built]` Deactivation beats any role | Deactivate `qa.viewer@ewan.com` → it opens Countries | Access-denied page (AD1-025) | ☐ |
| RB-122 | `[built]` Deleted label/category cannot strip rights by accident (FE-9) | As superadmin try to delete main section **Finance** → as accountant open Withdrawals | Delete refused; accountant still uses Withdrawals | ☐ |

## Gaps / partials

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| RB-125 | `[gap]` Role-aware UI | Compare the FE with FE-1's recommendation | **Intended:** after sign-in load `admin_side_bar` + `get_my_permissions` / `get_my_control_permissions` and hide items/buttons. **Actual (F300):** not done; nothing hidden | ☐ |
| RB-126 | `[gap]` Dashboard users endpoint | No screen | `GET /api/dashboard/users` (`users.index`) has no screen (AD2-135) | ☐ |

## Known limitations found while testing (report, don't pass)

- **F300** — (Missing feature, FE, High) No role-aware UI: menus, "+" links, quick dock, search groups and every add/edit/delete/verify/charge/send button are shown to every role; refusals only appear as the Access-denied page. RB-017, RB-021, RB-022, RB-052, RB-057, RB-069, RB-101, RB-125.
- **F301** — (Bug, FE, High) Home bounces roles without products/orders/withdrawals rights (accountant, custom roles) to Access denied. RB-012, RB-100.
- **F302** — (Bug, FE, Medium) Global search triggers Access denied for limited roles. RB-014.
- **F303** — (Bug, FE, High) Accountant cannot open the Clients and Providers lists it is entitled to: their filters load countries/cities (refused), and the 403 navigates away. RB-061, RB-065.
- **F304** — (Bug, FE, Medium) Accountant cannot open its own profile. RB-019.
- **F305** — (Bug, both, Medium) App tokens / deactivated staff cannot sign out (403 not treated as signed-out). RB-004, RB-121.
- **F312** — (Design-convention, both, Medium) Rate-limit refusals look like permission refusals. RB-119.
- **F315** — (Missing feature, BE, Medium) Sliders screen is live in the menu but the dashboard slider endpoints are not implemented in .NET (S-021): load error for every role. RB-080.

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| Dashboard gate: staff-only, active, not banned (client/provider token → 403) | R-03 / FE-1 | RB-001..007 | PARTIAL (F305) |
| Gate: staff routes (statistics, profile, change_password, notifications list/show/read/delete, unread count, side bar, my permissions, logout) | R-03 | RB-010..020 | PARTIAL (F301, F304) |
| POST /api/dashboard/notifications (`notifications.store`) | S-052 / R-03 | RB-016, RB-017 | PARTIAL (F300) |
| /api/dashboard/products*, /api/v2/dashboard/products*, /api/v2/dashboard/verification/* (`products.*`) | S-036 / S-037 / S-038 | RB-030..035 | COVERED |
| /api/dashboard/category*, category_tree, get_all_category, get_all_main_category, get_categories_features (`category.*`) | S-022 | RB-036, RB-037 | COVERED |
| /api/dashboard/size*, sizes_without_pagination (`size.*`) | S-023 | RB-038, RB-039 | COVERED |
| /api/dashboard/feature*, feature/{id}/values* (`feature.*`) | S-024 | RB-040, RB-041 | COVERED |
| /api/dashboard/color*, colors_without_pagination (`color.*`) | S-023 | RB-042, RB-043 | COVERED |
| GET /api/dashboard/orders, GET /orders/{id} (`orders.index/show`) | S-046 | RB-050, RB-053 | COVERED |
| DELETE /api/dashboard/orders/{id} (`orders.destroy`) | S-046 | RB-051, RB-052 | PARTIAL (F300) |
| GET /api/dashboard/return_orders, /return_orders/{id} (`return_orders.*`) | S-047 | RB-054 | COVERED |
| GET /api/dashboard/rates (`rates.index`); GET /rates/{id} | S-048 | RB-055 | COVERED (show: no live UI) |
| DELETE /api/dashboard/rates/{id} (`rates.destroy`) | S-048 | RB-056, RB-057 | PARTIAL (F300) |
| /api/dashboard/provider*, provider_orders/{id}, provider_products/{id}, providers_without_pagination, delete_provider_category (`provider.*`) | S-033 / S-034 | RB-060..063, RB-070 | PARTIAL (F303) |
| /api/dashboard/client*, client_orders/{id}, clients_without_pagination (`client.*`) | S-033 | RB-064..067 | PARTIAL (F303) |
| GET /api/dashboard/transactions/{user_id} (`wallet.index`) | S-049 | RB-062, RB-066 | COVERED |
| POST /api/dashboard/charge/{user_id} (`wallet.update`) | S-049 | RB-068, RB-069 | PARTIAL (F300) |
| GET /api/dashboard/withdrawals, POST /change_status/{id} (`withdrawals.index/update`) | S-050 | RB-075..077, RB-108 | COVERED |
| GET/POST/PUT/DELETE /api/dashboard/withdrawals/{id} (`withdrawals.store/show/update/destroy`) | S-050 | — | GAP (no live UI) |
| /api/dashboard/slider*, /api/v2/dashboard/slider* (`slider.*`) | S-021 | RB-080 | GAP (not implemented in .NET) |
| /api/dashboard/coupon* (`coupon.*`) | S-042 | RB-081, RB-082 | COVERED |
| GET/POST /api/dashboard/settings (`settings.index/store`) | S-020 | RB-086, RB-087 | COVERED |
| /api/dashboard/about*, terms*, privacy* (`about.*`, `terms.*`, `privacy.*`) | S-019 | RB-088, RB-089 | COVERED |
| /api/dashboard/countries*, countries_without_pagination, country/{id}/cities (`countries.*`) | S-016 | RB-090, RB-091, RB-102..105 | COVERED |
| /api/dashboard/cities*, cities_without_pagination, city/{id}/districts (`cities.*`) | S-017 | RB-090, RB-091, RB-106 | COVERED |
| /api/dashboard/districts*, districts_without_pagination (`districts.*`) | S-018 | RB-090, RB-091 | COVERED |
| /api/dashboard/reject_reason*, all_reject_reason (`reject_reason.*`) | S-025 | RB-092, RB-093 | COVERED |
| /api/dashboard/rate_titles* (`rate_titles.*`) | S-025 | — | GAP (no live UI) |
| /api/dashboard/managers* (`managers.*`) | S-030 | RB-095..097, RB-120 | PARTIAL (F300) |
| /api/dashboard/role*, permission*, permission_category*, permission_label* | S-031 / S-032 | RB-095..097, RB-100..109, RB-122 | PARTIAL (F300) |
| GET /api/dashboard/users (`users.index`) | S-030 | RB-126 | GAP (no live UI) |
| GET /api/dashboard/admin_side_bar, get_my_permissions, get_my_control_permissions | S-030 / R-03 | RB-125 | GAP (no live UI) |
| Rate limiter (refusal rendered as 403) | S-010 | RB-119 | PARTIAL (F312) |
