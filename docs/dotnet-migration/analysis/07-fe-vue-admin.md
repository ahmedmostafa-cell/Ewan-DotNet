# 07 — Front-end consumer contract: Ewan Vue Admin portal

> **Source analysed:** `D:\Ewan-Vue-Admin\Ewan-Vue-Admin`, a git checkout at `73c8eca` (merge of PR #32, `phase2-sprint1-feature`). It was read-only; no file was modified.
> **Purpose:** the Laravel 8 backend is being rewritten in .NET, and the Vue Admin portal has to keep working with **zero code change**. This document is the exact contract the portal relies on, seen from the consumer side.
> **Method:** every source file was read in full, all 541 code files (85,269 lines) under `src/` plus the root config files. Six parallel extractors each covered one folder partition, plus one for locales and styles. Core infra (plugins, stores, utils, router, configs) was read directly. Byte-identical duplicates were checked with md5 or diff and read once. A static import-reachability analysis starting at `src/main.ts` separates **live** code from **dead** code (§1.5).
> **Exceptions to the full read:** the three dead locale files `ar1.json`, `en1.json` and `urd.json` were covered at key level only, because nothing imports them. The vendor FontAwesome `all.min.css` was sampled.
> **Layout:** §1–§2 cover the platform. §3 is the call inventory: a summary here, with full `file:line` detail per area in Appendix A–H. §4 lists screens, §5 covers realtime and i18n, §6 is the consolidated contract sorted by endpoint (the cross-check list), §7 is the files-read appendix.

Notation used throughout:
- `D:` = `{host}/api/dashboard/` (global axios, `VITE_BASE_URL`).
- `V2:` = `{host}/api/v2/dashboard/` (`apiV2`, `VITE_BASE_URL_V2`).
- `G:` = `{host}/api/general/` (`VITE_GENERAL_URL + "/general"`).
- **FD** = multipart `FormData`; **JSON** = `application/json`.
- **PUT-spoof** = POST with FD field `_method=PUT`.
- **LIVE** = reachable from a routed screen and rendered.
- **DEAD-UI** = the code is in a routed file, but the trigger never renders (its column header is commented out, or the function is never called).
- **ORPHAN** = the file is never imported or routed.

---

## 0. Executive summary (what .NET must preserve)

1. **Envelope.**
   - Success: `{ message, data, meta? }`. Lists read `res.data.data[]` plus a Laravel-resource paginator in `res.data.meta`; the UI uses `meta.last_page`, and also `meta.total` (decremented locally after a delete).
   - A few screens read extra top-level siblings of `data`, e.g. `pending_stories`, `accepted_products`, `report_schedule`, and `unread_count` for the notifications bell.
   - Errors: **only `err.response.data.message` is ever read**. No screen reads `errors[field]`.
   - Some success paths read `res.data.messages` (plural) as a fallback, and `NormalDelete`/holidays read it as the only source.
2. **Laravel conventions the portal depends on:**
   - Updates are a **POST with FD `_method=PUT`**, and the generic switcher uses `_method=PATCH`.
   - Locale fields are nested FD keys `ar[name]`, `en[name]`, `urd[name]`.
   - Arrays are FD-encoded with indexed brackets: `ids[0]`, `category_ids[0]`, `area[0][lat]`, `data[0][ar][title]`.
   - Booleans are sent as `"1"`/`"0"`.
   - DELETE requests carry an FD body (`id`, `model`).
   - Duplicate FD keys must resolve **last-wins**.
3. **Auth.**
   - Header `Authorization: Bearer <localStorage.token_ewan>` is set once on the global axios at startup and after login. There is no refresh token.
   - `401` logs the user out (and stores `lastPage`), `403` routes to `/402` ("Access denied"), `402`/`429` route to `/403` ("Too many requests").
   - The login response must provide `data.token` plus the user object.
4. **Permissions are inert today.**
   - The roles map (`ewan_user_roles`) is only ever written by `setRolesSettings`, and its only caller, `GET permission_not_paginated`, is commented out.
   - So `getRoles` is always `null`, and every route-meta and template permission check returns `true`.
   - The backend does not need to return permissions at login for the portal to work. If that call is ever re-enabled, the shape is `{ "<control>": ["index","store","update","destroy","show"...] }`.
5. **Language.**
   - Header `Accept-language: en|ar`, taken from cookie `SAAS_DASHBOARD_LANG` at boot. Switching language sets the cookie and reloads the page.
   - Many responses must carry **both** a flattened current-locale field (`name`, `title`, `label`) **and** per-locale sub-objects (`ar`, `en`, sometimes `urd`).
6. **Mixed API versions.**
   - Product create/update/edit-load, the verification-filtered product lists, and verify/reject go to **`/api/v2/dashboard`**.
   - Everything else goes to `/api/dashboard`.
   - Uploads go to **`/api/general/attachments`** and **`/api/general/multi-attachments`**.
7. **Realtime.**
   - Only the tickets screens use **socket.io** (`VITE_BASE_SOCKET_URL`, which is not set in `.env`). They listen for `ticket-list:{adminId}` and `ticket-details:{ticketId}`, the latter carrying `{replies, status}`.
   - There is no Pusher, Echo or Firebase.
8. **Distinct endpoints.**
   - **LIVE: 174 distinct path templates, or ≈285 distinct method+path combinations** (POST-create and POST-update counted separately). Of these, 7 are on `/api/v2/dashboard` and 2 on `/api/general`; the rest are on `/api/dashboard`.
   - **Unreachable/dead: ≈140 more**, mostly from the unrouted legacy POS folders `menu-setup/**` and `store-setup/**`.
   - See §6.

---

## 1. Tech stack, build, env, routing

### 1.1 Stack

| Concern | Choice (from `package.json`, `vite.config.ts`, `src/main.ts`) |
|---|---|
| Framework | Vue `^3.5.13` (Composition API, `<script setup>`), TypeScript `^5.6`, Vite `^4.5` (`@vitejs/plugin-vue` with `reactivityTransform`) |
| UI kits | **Vuetify 3.7.5** (theme primary `#335099`), **PrimeVue 3** (tailwind-light theme; Dropdown/MultiSelect/TreeSelect/Tooltip), **Element Plus** (`ElTreeV2` in the side filter), TailwindCSS 3, `@headlessui/vue` |
| State | Pinia (`app`, `authStore`, `pos` stores) |
| HTTP | **axios `^1.2.3` (installed 1.9.0)** via `vue-axios`, global defaults. Also two instances, `apiV1`/`apiV2` (`src/plugins/api.ts`) |
| Forms | vee-validate 4 + yup |
| i18n | vue-i18n 9 (`legacy:false`), locales `en`, `ar` |
| Misc | `@fawmi/vue-google-maps` (key hard-coded in `main.ts`), chart.js, jspdf + html2canvas (invoice print), moment (present), `socket.io-client ^4.7.5` (tickets only), vue3-toastify, mitt event bus, `js-cookie` |
| Dev server | port **3032**, host `0.0.0.0` (vite.config). The `.vscode/launch.json` debug profile assumes port 5173 |
| Deploy | `vercel.json`: SPA rewrite `/(.*) → /`; deploys only from the `release` branch |

`index.html` sets the title "Ewan | Admin" and loads `/src/main.ts`. The browserslist is `> 1%, last 2 versions, not dead, not ie 11`.

### 1.2 Environment (`.env`)

The full file, with no secrets in it:
```
VITE_BASE_URL="http://127.0.0.1:8000/api/dashboard"
VITE_BASE_URL_V2="http://127.0.0.1:8000/api/v2/dashboard"
VITE_GENERAL_URL="http://127.0.0.1:8000/api"
# staging (commented): https://ewan-stg-0fe5245bfb95.herokuapp.com/api/dashboard | /api/v2/dashboard | /api
```
- `VITE_BASE_SOCKET_URL` is **referenced** (in `tickets/index.vue`, `tickets/Show.vue`, and commented code in `layouts/default/Default.vue`) but **not defined**. socket.io therefore connects to the page origin.
- Two secrets are committed:
  - A Google Maps API key, hard-coded in `src/main.ts:28` and `src/components/Map1.vue:69`. It is redacted here.
  - A fake payment `transaction_id` literal, in the dead store-setup code.

**How the URL is composed:**
- axios `baseURL` + relative path. A leading `/` is stripped by axios `combineURLs`, so `"/notifications/5"` resolves to `D:notifications/5`.
- `BaseFile`/`BaseFileMulti` override `baseURL` to `VITE_GENERAL_URL + "/general"`.
- `ProfileMenu`/`profile/index` set `baseURL: VITE_BASE_URL` explicitly for logout.
- `BaseSelect` and `BaseTreeSelect` accept a `baseUrl` prop, but no caller passes it.

### 1.3 Bootstrapping (`src/main.ts`, `src/plugins/index.ts`)

The boot sequence is:
1. Pinia.
2. webfontloader (Roboto).
3. `registerAxios`.
4. Global components (about 45 base components; see `plugins/components.ts`).
5. vee-validate components.
6. i18n, Vuetify and the router.
7. PrimeVue, the global mixin `imgError(e, src)` (which falls back to `/logo.png` on a broken image), and the Google Maps plugin.

`App.vue` sets `document.body.dir="rtl"` when the locale is `ar`.

### 1.4 Routing map (`src/router/index.ts`, `createWebHistory`)

Guard (`beforeEach`):
- **If** `appAuth.getRoles` is set: a route with `meta.permissions` (an array of groups) requires `includesSome(groups)`, else redirects to `/402`. A route with `meta.permission = [control, action]` requires `checkPermission(control, action)`, else redirects to `/402`.
  - **Because roles are never loaded (§2.5), this branch never runs.**
- Then: `meta.auth` without `localStorage.token_ewan` redirects to `/auth/login`. `meta.guest` with a token redirects to `/`.

All routes below except `/auth/*` are children of `/` (layout `layouts/default/Default.vue`, `meta.auth`). "perm" is the route's `meta.permission`; "—" means none, or commented out.

| Path | Name | Component | perm `[control, action]` |
|---|---|---|---|
| `/` | dashboard | views/Home.vue | — |
| `/facility` · `/facility/form` · `/facility/form/:id` | facility · add-facility · edit-facility | company/facility/{index,Form} | facility-types: index/store/update |
| `/cancel-reasons` · `form` · `form/:id` | cancel-reasons · add-cancel-reason · edit-cancel-reason | company/cancel-reasons/{index,Form} | cancel_reasons: index; **add=update, edit=store (swapped)** |
| `/rating-questions` · `form` · `form/:id` | rating-questions · add-rating-question · update-rating-question | company/rating-questions/{index,Form} | review_questions: index/store/update |
| `/features` · `form` · `form/:id` | features · add-features · edit-features | company/features/{index,Form} | features: index/store/update |
| `/joins` | joins | company/joins/index | — |
| `/wallet/transactions` · `/wallet/charge-form` · `/wallet/withdrawals-form` | transactions · charge-form · withdrawals-form | company/transactions/{index, charge/Form, withdrawals/Form} | — |
| `/sizes` · `form` · `form/:id` | sizes · add-size · edit-size | company/sizes/{index,Form} | sizes: index/store/update |
| `/colors` · `form` · `form/:id` | colors · add-color · edit-color | company/colors/{index,Form} | colors: index/store/update |
| `/banks` · `form` · `form/:id` | banks · add-bank · edit-bank | company/banks/{index,Form} | banks: index/store/update |
| `/roles` · `form` · `form/:id` | roles · add-role · edit-role | company/roles/{index,Form} | — |
| `/permission-labels` · `form` · `form/:id` | permission-labels · add-/edit-permission-labels | company/permission-labels/{index,Form} | — |
| `/permissions` · `form` · `form/:id` | permissions · add-/edit-permissions | company/permissions/{index,Form} | — |
| `/permission-categories` · `form` · `form/:id` | permission-categories · add-/edit-… | company/permission-categories/{index,Form} | — |
| `/home/hero-form` · `/home/points-form` · `/home/un-form` | hero-form · points-form · un-form | company/home/{hero,points,un}/Form | — |
| `/about/hero-form` · `/about/values-form` · `/about/content-form` | about-hero-form · values-form · content-form | company/about/{hero,values,content}/Form | — |
| `/events` · `/events/hero-form` · `form` · `form/:id` | events · events-hero-form · events-form · events-edit | company/events/{index,Form}, eventsPage/hero/Form | — |
| `/blogs` · `/blogs/hero-form` · `form` · `form/:id` | blogs · blogs-hero-form · blogs-form · blogs-edit | company/blogs/{index,Form}, blogsPage/hero/Form | — |
| `/members` · `form` · `form/:id` | members · members-form · members-edit | company/members/{index,Form} | — |
| `/governance/disclosure` · `/governance/regulations` | governance-disclosure · governance-regulations | company/governance/{disclosure,regulations}/Form | — |
| `/services` · `/services/hero-form` · `form` · `form/:id` | services · services-hero-form · services-form · services-edit | company/services/{index,Form}, servicesPage/hero/Form | — |
| `/un-goals` · `form` · `form/:id` | un-goals · un-goals-form · un-goals-edit | company/un-goals/{index,Form} | — |
| `/admins` · `form` · `form/:id` | admins · add-admin · edit-admin | company/admins/{index,Form} | — |
| `/themes` · `form` · `form/:id` | themes · add-themes · edit-themes | company/themes/{index,Form} | story_themes: index/store/update |
| `/shipping-companies` · `form` · `form/:id` | shipping-companies · add-/edit-shipping-company | company/shipping/{index,Form} | shipping_companies: index/store/update |
| `/sliders` · `form` · `form/:id` | sliders · add-sliders · edit-sliders | company/sliders/{index,Form} | sliders: index/store/update |
| `/coupons` · `form` · `form/:id` | coupons · add-coupons · edit-coupons | company/coupons/{index,Form} | coupons: index/store/update |
| `/categories` · `form` · `form/:id` | categories · add-categories · edit-categories | company/categories/{index,Form} | categories: index/store/update |
| `/categories/:id/sub-categories` · `…/form` · `…/form/:sub_id` | sub-categories · add-sub-category · edit-sub-category | company/sub-categories/{index,Form} | categories: index/store/update |
| `/brands` · `form` · `form/:id` | brands · add-brand · edit-brand | company/brands/{index,Form} | brands: index/store/update |
| `/structure` · `form` · `form/:id` | structure · add-/edit-structure | company/structure/{index,Form} | — |
| `/zones` · `form` · `form/:id` | zones-page · zones-form · zones-edit | company/zones/{index,Form} | zones: index/store/update |
| `/products` | products | company/products/index | products: index |
| `/products/accepted` · `/pending` · `/rejected` | accepted-/pending-/rejected-products | products/{accepted,pending,rejected}.vue, which wrap `components/products/ProductsList.vue`. The route `props: {statusFilter: 'verified'\|'pending'\|'rejected'}` falls through to ProductsList's `statusFilter` prop (Vue attribute inheritance on a single-root component) | products: index |
| `/products/show/:id` · `form` · `form/:id` | show-product · add-products · edit-products | company/products/{Show,Form} | products: show/store/update |
| `/stories` · `/stories/show/:id` | stories · show-story | company/stories/{index,Show} | stories: index/show |
| `/notifications` · `show/:id` · `form` · `form/:id` | notifications · show-/add-/edit-notification | company/notifications/{index,Show,Form} | notifications: index/show/store/update |
| `/providers` · `/providers/requests` · `show/:id` · `form` · `form/:id` | providers · providers-requests · show-/add-/edit-wholesaler | company/providers/{index,requests,Show,Form} | providers: index/index/show/store/update |
| `/users` · `show/:id` · `form` · `form/:id` | users · show-user · add-/edit-user | company/users/{index,Show,Form} | — (commented) |
| `/orders` · `/orders/show/:id` | orders · show-order | company/orders/{index,Show} | order: index/show |
| `/returned-orders` · `show/:id` | returned-orders · show-returned-order | company/returned-orders/{index,Show} | order: index/show |
| `/withdrawals` | withdrawals | company/withdrawals/index | withdrawals: index |
| `/rates` | rates | company/rates/index | order: index |
| `/reports` | reports | company/reports/index | — |
| `/deals` · `/deals/:id` (+ `''`, `products`, `offers`) | deals · show-deal · show-deal-products · show-deal-offers | company/deals/{index,Show,show/index,show/Products,show/offers/index} | deals: index/show |
| `/support-tickets` · `show/:id` | tickets · show-ticket | company/tickets/{index,Show} | tickets: index/show |
| `/contacts` · `show/:id` | contacts · show-contact | company/contacts/{index,Show} | — |
| `/scope-settings` (meta `permissions: ["countries","cities","settings","pages","blogs","districts"]`) | — | settings/index.vue (hub) | group check |
| `/scope-settings/countries` (redirects to `/all`) · `all` · `form` · `form/:id` | countries · countries-form · countries-edit | settings/countries/* | countries: index/store/update |
| `/scope-settings/cities/{all,form,form/:id}` | cities · cities-form · cities-edit | settings/cities/* | cities: … |
| `/scope-settings/districts/{all,form,form/:id}` | districts · … | settings/districts/* | districts: … |
| `/scope-settings/terms` · `form` · `form/:id` | terms · terms-form · terms-edit | settings/terms/* | pages: … |
| `/scope-settings/about` · … | about · about-form · about-edit | settings/about/* | pages: … |
| `/scope-settings/privacy` · … | privacy · … | settings/privacy/* | pages: … |
| `/scope-settings/settings` | web-settings | settings/web-settings/index | settings: index |
| `/profile` · `/profile/provider` · `/profile/reset-password` | profile · provider · resetProfilePassword | profile/{Account,Provider,Password} under profile/index | — |
| `/403` | not-authorized | views/403.vue (**content: "Too many requests"**, 60 s countdown, then back) | — |
| `/402` | too-many-requests | views/402.vue (**content: "Access denied"**) | — |
| `/:pathMatch(.*)*` | not-found | views/NotFound.vue | — |
| `/auth/login` · `register` · `forget-password` · `reset-password` · `verify` · `edit-phone` · `check-code` · `details` | login · register · forget-password · changePassword · verify · edit-phone · check-code · details | layouts/auth/Auth.vue + views/auth/* | `meta.guest` |

**Sidebar** (`layouts/default/Sidebar.vue`):
- Only top-level items are gated, each via `checkRootPermission([group])`. The groups are: `sliders`, `categories`, `clients`, `providers`, `products` (dropdown: accepted / pending / rejected), `orders`, `returned-orders`, `sizes`, `colors`, `rates`, `withdrawals`, `coupons`, `notifications`, `cancel-reasons`, `settings`, `permission-labels`, `permission-categories`, `permissions`, `admins`, `roles`.
- All of these are inert while roles are null.
- Screens reachable only by URL (not in the sidebar): reports, deals, stories, brands, features, zones, facility, banks, themes, shipping, structure, members, services, un-goals, events, blogs, home/about/governance CMS, wallet, joins, contacts, support-tickets, rating-questions.

### 1.5 Live vs dead code (static reachability from `src/main.ts`)

**202 of 526 `.vue/.ts/.js` files are unreachable.** The scratch analysis list was produced with a Node import-graph walk; the main groups are:
- `views/company/menu-setup/**` (62 files) and `views/company/store-setup/**` (37 files): a legacy restaurant/POS product. They have **no routes and no imports**; their ~130 endpoints (Appendix B, C) are not needed by the live UI.
- `store/pos.ts`, `utils/createCart.ts`, `createBills.ts`, `getMainTable.ts`: the POS store. Its `pos/*` endpoints are never called.
- `categories1/**`, `products/show/**` and `products/show1/**` (except `products/Show.vue`), `stories/show/**` (POS receipt widgets), all `*/Show.vue` stubs that import missing `./show/*` files, `*/Trashes.vue` copies, `coupons/steps/**`, `events/sections/**`, `transactions/Form.vue`, `joins/Form.vue`, `orders|returned-orders|rates/show/{ChangeStatus,Items}.vue`, `rates/Show.vue`, `withdrawals/Show.vue`, and `zones/Trashes.vue`.
- Components: `order/OrderTable.vue` (the `order/{id}/change_status` calls), `global/NormalDelete.vue`, `cards/Faq.vue`, `packages/PackageCard.vue`, `deals/DealsProductCard.vue` (Nuxt leftover), `email/*`, `reports/*`, `home/MostProducts.vue`, `home/Orders.vue`, `menus/Menu.vue`, `menus/SideMenu.vue`, `inputs/SelectItems.vue`, `inputs/BaseSelect copy.vue`, and others.
- Dead locale files: `ar1.json`, `en1.json`, `urd.json`. Generated, stale `components.d.ts` entries point at missing files (e.g. `components/pos/...`). `public/static/sidebar.json` and `public/static/routers/hr-dash.json` are unused template leftovers.

---

## 2. HTTP client setup

### 2.1 Clients

| Client | Defined | baseURL | Auth header | Used by |
|---|---|---|---|---|
| **global axios** (`import axios from "axios"`) | `plugins/axios.ts` `registerAxios` | `VITE_BASE_URL` (`/api/dashboard`) | `axios.defaults.headers.common.Authorization = "Bearer " + localStorage.token_ewan`. Set at boot if the token exists, and again by `Login.vue`, `Verify.vue`, and the register-step error path | ≈95% of calls |
| `apiV1` | `plugins/api.ts` | `VITE_BASE_URL` | Own header only if `localStorage.token_ewan_admin` exists (**never written anywhere**). It still works because `axios.create()` deep-merges the current `axios.defaults` (axios 1.9 `mergeConfig(defaults, cfg)`) when `api.ts` is first evaluated, which happens lazily when a products chunk loads. So it **inherits `Bearer token_ewan` as a snapshot**. Edge case: a logout and re-login without a page reload leaves the stale token in apiV1/apiV2 | products/Form (`get_categories_features`, `feature/{id}/details/{id}`) |
| `apiV2` | `plugins/api.ts` | `VITE_BASE_URL_V2` (`/api/v2/dashboard`) | same as apiV1 | products/{index,Form,Show}, components/products/ProductsList |
| global axios with a `baseURL` override | BaseFile, BaseFileMulti | `VITE_GENERAL_URL + "/general"` | inherits common header | uploads |
| `fetch` | Map1.vue | `https://maps.googleapis.com/maps/api/geocode/json?...&key=<redacted>` | — | reverse geocoding (external) |

`utils/fetchData.ts` is a thin `axios.get(url, params)` wrapper, used only by `settings/countries/Form.vue`.

### 2.2 Headers sent

- `Authorization: Bearer <token>` (Laravel Passport `auth:api`).
- `Accept-language: <en|ar>` (lowercase `l`, as written). The value is the vue-i18n locale at boot, from cookie `SAAS_DASHBOARD_LANG`, default `en`. A language switch sets the cookie and does a full `window.location.reload()`. A commented `POST update_lang {locale}` exists.
- `Content-Type`: axios's default (JSON for objects, multipart with boundary for `FormData`).
- Exceptions:
  - `auth/Details.vue` sends an explicit `Authorization: Bearer <localStorage.token_ewan_register>` on `second_step_for_register`.
  - `BaseFile`, `BaseFileMulti` and `BaseSelect` override only `baseURL`.
  - No custom `X-*` headers.

### 2.3 Token storage and lifecycle

| Key | Store | Written by | Read by |
|---|---|---|---|
| `token_ewan` | localStorage | Login success | axios boot, router guard, auth store, `app.is_auth` |
| `ewan_user_data` | localStorage | Login (`res.data.data`), `profile/Account` GET | (write-mostly) |
| `ewan_user_roles` | localStorage | `setRolesSettings` (**no live caller**) | auth store `roles`, which drives all permission helpers |
| `token_ewan_register` | localStorage | Login error with `register_complete_step==1` (from `e.response.data.token`); Verify success (`res.data.data.token`) | Details step 2 header |
| `token_ewan_admin` | localStorage | **nobody** | `api.ts` (falls back to the inherited global header) |
| `lastPage` | localStorage | 401 interceptor | Login, which does `location.href = lastPage` |
| `ewan_data` | localStorage | `profile/Provider` GET | nobody |
| `phone`, `country_id`, `verifyCode` | sessionStorage | register and forgot-password OTP flow | Verify, CheckCode, ResetPassword |
| `SAAS_DASHBOARD_LANG` | cookie | language toggle (`layouts/*/Navbar.vue`) | i18n boot |

**There is no refresh-token flow.**
- Logout:
  1. `POST D:logout` (explicit baseURL).
  2. `appAuth.logout()`: clears `token_ewan`, `ewan_user_data` and `ewan_user_roles`, sets `Authorization = null`, and pushes `/auth/login`.
- If the logout API fails with a status other than 401, the user stays logged in.

### 2.4 Error handling

**Interceptors**, both identical: `plugins/axios.ts` on the global instance, and `plugins/api.ts` on apiV1/apiV2.
- **401**: `localStorage.lastPage = currentRoute.path`, then `appAuth.logout()`.
- **403**: `router.push("/402")` (the Access Denied page).
- **402 / 429**: `router.replace("/403")` (the "Too many requests" page, with a 60 s countdown then `router.back()`).
- The promise is rejected in all cases. `error.response.status` is read without `?.`, so a network error with no response throws a `TypeError` inside the interceptor.
- **422 has no special handling.**
- **500**: pages that keep `errResponse = err.response` render `<BackError>` (Error.vue) or GlobalError when `status == 500`, and NotFound when `status == 404`. This applies to deals, products/Show, stories/Show, providers/Show, users/Show, and most index grids (banks, blogs, brands, colors, events, features, sizes, sliders, structure, themes, shipping, sub-categories, rating-questions).

**Response fields read, everywhere:**
- Success toast: `res.data.message`. Fallbacks: `res.data.message || res.data.messages` (ActionMenu, Deleter, GlobalSwitcher, stories, products, withdrawals); `res.data.messages` only (`global/NormalDelete` [dead], holidays [dead]).
- Error toast or modal: `err.response.data.message`. Sometimes it is passed through `t()` (MultiArchive, NormalDelete), and tickets/contacts use the axios `e.message`.
- No `errors` bag is read anywhere. A 422 is useful to the UI only if `message` is human-readable and localized.
- Special case (Login): the error body can carry `register_complete_step` and `token` at the top level.

**Swallowed errors that show success:**
- `products/index.vue` verify catch shows **a success toast**.
- `ProductsList.vue` verify and reject catches both show success toasts.

### 2.5 Permissions model (consumer side)

`utils/permissions.ts`:

| Helper | Returns |
|---|---|
| `checkPermission(control, action)` | `roles.group_permissions[control].includes(action)` |
| `checkRootPermission([groups])` | true if any group matches |
| `checkGroup(name)` | group membership |
| `checkSinglePermission(name)` | group membership |

**All of them return `true` when `getRoles` is null, which is always today** (§0.4).

Calls in live code:

| Where | Exact calls |
|---|---|
| Sidebar | `checkRootPermission` (20 groups, §1.4) |
| banks | `checkPermission('banks','store'\|'update'\|'destroy')` |
| categories | `checkPermission('categories','store')` |
| Categories/Category, FeaturesCard | `checkPermission('categories','update'\|'destroy')` |
| ColorsCard | `checkPermission('colors',…)` |
| DetailsCard | `checkPermission(permissionKey,…)` with `permissionKey` = `sizes` / `facility-types` / `banks` / undefined |
| facility | `checkPermission('facility-types','store')` |
| sliders, SliderCard | `checkPermission('sliders','store'\|'update'\|'destroy')` |
| CancelDetailsCard | `checkPermission(undefined, …)` |
| settings hub | `checkRootPermission(settings)` |

Action vocabulary: `index`, `show`, `store`, `update`, `destroy`.

---

## 3. API call inventory

The full per-call inventory, giving for every call site its `file:line`, method, URL template, query params, body fields and encoding, every response property path read, error fields, and indirect calls via shared components with their exact props, is in **Appendices A–H**. Those are the extractor notes, reproduced verbatim:

| Appendix | Scope | Files | Lines | Direct call sites |
|---|---|---|---|---|
| A | `src/components/**`, `src/layouts/**` (shared HTTP components: ActionMenu, Deleter, Restore, MultiArchive, GlobalSwitcher, Switcher, BaseSelect, BaseTreeSelect, BaseCheckbox, BasePhone, BaseFile, BaseFileMulti, filters, pagination; sidebar, navbar, notifications menu) | 121 | 12,342 | 26 (+17 indirect) |
| B | `views/company/menu-setup/**` (**unrouted, dead**) | 62 | 12,277 | 81 |
| C | `views/company/store-setup/**` (**unrouted, dead**), `views/settings/**`, `views/auth/**`, `views/profile/**`, root views | 78 | 11,813 | 86 (49 dead) |
| D | products, providers, stories, users | 47 | 9,125 | 46 |
| E | orders, returned-orders, rates, coupons, transactions, withdrawals | 44 | 8,153 | 47 |
| F | contacts, tickets, about, admins, banks, blogs, blogsPage, brands, cancel-reasons, categories, categories1, colors, deals, events, eventsPage, facility, features | 78 | 9,043 | 66 (+2 socket subscriptions) |
| G | governance, home, joins, members, notifications, permission-*, rating-questions, reports, roles, services, servicesPage, shipping, sizes, sliders, structure, sub-categories, themes, un-goals, zones | 72 | 9,661 | 70 |
| H | locales and styles | 15 | 8,897 | — |

The core infra calls were read directly and are not in any appendix:

| Call | Defined in | Triggered by | Request | Response read | Notes |
|---|---|---|---|---|---|
| `GET D:profile` | `store/auth.ts:24` `getProfile` | Default layout mount | — | `data` (→ `userData`), `data.user_type` | Header shows `image ?? avatar`, `full_name`, `email` |
| `GET D:notifications?page=N` | `store/app.ts:35` `getNotifications` | layout watch on `userData.id`, bell click, infinite scroll | — | `data[]`, **`unread_count`** (top level), `meta.last_page`, `meta.current_page` | Per item, from NotificationsCard: `id`, `is_readed`, `title`, `body`, `created_time`, `key`, `key_id`, `notify_type`, `notify_id` |
| COMMENTED `GET D:permission_not_paginated` | `store/auth.ts` | — | — | `data` (an object map `{control: [actions]}`) | Would feed `setRolesSettings` |
| `pos.ts` (dead) | `store/pos.ts` | — | `pos/store/{id}/drivers`, `pos/customer?page&keyword`, `pos/all_customer`, `pos/all-data?store_id`, `pos/store/{id}/pos_settings`, `pos/store/{id}/surchare`, `pos/store/{id}/tax_rate`, `pos/store/{id}/delivery_area?lat&lng&sub_total`, `pos/{id}/tables` | — | Never instantiated |

### 3.1 Cross-cutting request encodings (verified across all areas)

| Pattern | Detail |
|---|---|
| Create | `POST <resource>`, FD |
| Update | `POST <resource>/{id}`, FD with `_method=PUT`. Exceptions: Restore (`_method=PUT`), GlobalSwitcher url-mode (`_method=PATCH`), permissions edit (sends `_method` twice) |
| Real PUT / JSON | `PUT order/{id}/change_status` (dead); JSON bodies for `login`, `settings`, `deals/{id}/update-status` (accept), `stories/{id}/update-status` (accept), `change-provider-status/{id}` (accept), `change-user-status/{id}` (accept), `verification/products/{id}/reject`, `BaseSelect` deleteUrl |
| Same endpoint, two encodings | **Reject sends FD `status=refused`, `notes=…`; accept sends JSON `{status:"accepted"}`.** Applies to deals, stories, providers and users |
| Locale objects | FD `ar[name]`, `en[name]`, `urd[name]`; also `[title]`, `[desc]`, `[slug]`, `[sub_title]`, `[job_title]`, `[tag]`, `[nationality]`, `[currency]`, `[image]` (sliders, settings/about). Read back as `data.ar.name`, etc. |
| Arrays | `category_ids[i]`, `permission_ids[i]`, `product_ids[i]`, `user_ids[i]`, `ids[i]`, `images[i]`, `videos[i]`, `area[i][lat]`/`[lng]`, `product_details[i][value_id\|color_id\|size_id]`, `products_image[i][image]`, `values[i][value_id]`/`[ar][value]`, `categories[i][category_id]`, `data[i][image]`/`[ar][title]`, `data[visions][ar][desc]`, `titles[i][ar][title]`, `back_route_names[i]`, `integration_setting[i][key]` (dead) |
| Booleans | `+bool`, giving `"1"`/`"0"`, for `is_active`, `is_open`, `have_color`, `have_size`, `provider_add_product`, `is_shipping`, `show_in_side_bar`, `is_control_permission(s)` |
| Empty values | `parent_id=''` (main category); `ordering` omitted when 0; features `ordering="null"`; `data[i][image]=""` means keep the existing image (about-values, home-hero-point); `price="undefined"` (shipping, when empty) |
| Files | Either the raw `File` inside the entity multipart (`returnFile=true`: `image`, `avatar`, `logo`, `ar[image]`, `en[image]`, `products_image[i][image]`, `subCategory_file`), or **pre-uploaded** to `G:attachments` / `G:multi-attachments` with the returned `data` value posted in the entity form (`image`, `main_image`, `images[i]`, `videos[i]`, `data[i][image]`, `image[media]` (shipping)) |
| Query strings | `page` (BaseFilter also writes `page_num`; ticket-types uses `page_num`), `keyword`, date range `from_date`/`to_date` as `yyyy-MM-dd` (coupons rename them to `start_at`/`end_at`), multi-select filters JSON-stringified (`category=[1,2]`), and the URL pattern `?category_id=`/`?city_id=` embedded directly in a select's `url` prop |
| Duplicate FD keys | `email` x2 (Register), `country_id` x2 (Details: the phone country wins), `back_route_names[i]`/`front_route_names[i]` x2 for catalog ids 12/34/53/55, `_method` x2. **Last-wins semantics are required** |

### 3.2 Cross-cutting response expectations

| Expectation | Detail |
|---|---|
| Pagination | `meta.last_page` (BasePagination renders only if `> 1`), `meta.total` (mutated locally), `meta.current_page` (bell). The page param read is `+route.query.page` |
| Numbers that must be JSON numbers | `.toFixed()` is called with no guard, so a numeric string crashes the screen. Fields: `items[].price`, `items[].total_price`, `price_details.{app_price,total_item_price_before_discount,total_item_price_after_discount,shipping_price,discount_value,total_price}`, `total_returned_price`, wallet `balance`, `price`/`price_after` (product list), `total` (OrderTable, dead) |
| Dates parsed with `new Date()` | Must be ISO-8601 or `Y-m-d`: orders/returned/coupons `created_at`/`start_at`/`end_at`, withdrawals `created_at`, contacts `created_at`/`read_at`, tickets `created_at`, products/Show `created_at`, notification `read_at`, wallet `create_at` (sic) |
| Dates shown raw | Must stay pre-formatted strings: card `created_at`s, notification `created_time`/`created_at`, reply `created_at`, transactions `create_at`/`create_time`, admins `created_at` |
| Images | Always full absolute URLs, used directly as `<img src>`. Three shapes coexist and must be kept per entity: flat `image` string; `image.media` / `main_image.media` / `media[].image` / `images[].media` objects; `images.ar`/`images.en` (slider, about page). Also `avatar` vs `image` per entity |
| Enums used as i18n keys | `STATUS.<status>`, `LABELS.<pay_type>`, `LABELS.<is_payment>`, `order_type.<order_type>`, `rate.<type>`, `$t(item.name)`. **Status strings must not change** (§5.3) |
| Strict-equality traps | `message.sender.id !== ticket.user.id`; role and permission ids compared with `Set.has` (both must be numbers); `ticket.status === 'opened'`; `verification_status === 'pending'\|'verified'\|'rejected'`; `is_payment === 'not_paid'`; `AvailabilitySelect` matches `id`+`name`+`type` strictly |

---

## 4. Per-screen catalogue (live screens)

Calls are listed as `METHOD path`, all on `D:` unless marked. Details are in the referenced appendix.

| Screen (route) | Business function | Calls | Permission (route / template) |
|---|---|---|---|
| Layout (all) | Shell: profile load, notifications bell (infinite scroll, mark-read on click, delete), language toggle, logout | GET profile; GET notifications?page; GET notifications/{id} (marks read, returns updated item); DELETE notifications/{id}; POST logout | — / sidebar `checkRootPermission` |
| Login `/auth/login` | Email + password sign-in | POST login (JSON) | guest |
| Register/Verify/EditPhone/Details, Forgot/CheckCode/Reset (`/auth/*`) | Provider self-registration (OTP) and password reset. The routes are live but the links to them are commented out | POST first_step_for_register, verify, resend_code, edit_number, second_step_for_register, forgot_password, check_code, reset_password; selects: GET countries, categories, country/{id}/cities, city/{id}/districts | guest (App. C) |
| Dashboard `/` | KPI tiles `{title,count}` | GET statistics | — |
| Reports `/reports` | Weekly KPIs (always show 0, a bug), bar charts | GET reports | — |
| Profile `/profile`, `/profile/reset-password`, `/profile/provider` | Own profile, change password, provider store data | GET profile, POST update_profile, POST change_password, GET/POST provider_data | — |
| Settings hub and geography `/scope-settings/...` | Countries, cities (shipping price, postal code), districts (polygon) | GET/POST countries[/{id}], DELETE countries/{id}; cities…; districts…; selects countries, cities_without_pagination | countries/cities/districts.* |
| CMS pages `/scope-settings/{about,terms,privacy}` | Static pages (ar/en title, slug, desc, ordering; About has per-locale images) | GET about\|terms\|privacy[?page&keyword], GET …/{id}, POST …[/{id}], DELETE …/{id} (TermsCard) | pages.* |
| Web settings `/scope-settings/settings` | Platform settings key/value (app %, VAT, wallet limits, socials, map) | GET settings (array of `{key,value}`), POST settings (JSON flat object echoing all keys) | settings.index |
| Site CMS `/home/*`, `/about/*`, `/blogs/hero-form`, `/events/hero-form`, `/services/hero-form`, `/governance/*` | Public website singleton sections | GET/POST home-hero-section, home-hero-point, home-united-nations-goals-content, about-content, about-hero-content, about-values, blog-hero-content, event-hero-content, our-service-hero-content, governance-disclosure-and-orality, governance-policies-and-regulations (GET returns an **array**; the UI reads `[0]` or `[0..n]`) | — |
| Blogs, Events, Services, UN goals, Members, Structure | Website content lists and forms | blogs, events, goals-and-service (+ DELETE/toggle on `services/{id}`), united-nations-goals, members, organizational-structure (+ GET list/organizational_structure); uploads G:attachments, G:multi-attachments; DELETE D:general/attachments/{id} | — |
| Categories `/categories`, sub-categories `/categories/:id/sub-categories` | Category tree management (labels, slug, desc, image, flags have_color/have_size/provider_add_product) | GET category?user_type&keyword&page; GET category?category_id&keyword&page; GET/POST category[/{id}]; DELETE category/{id}; POST categories/{id}/toggle-active-item, categories/{id}/toggle-latest-category; GET category_tree | categories.* |
| Brands, Features, Sizes, Colors, Facility types, Banks, Shipping companies, Story themes, Sliders, Cancel reasons, Rating questions, Zones | Reference-data CRUD | see §6.3 | per route meta |
| Products `/products` (all, v1 list) and `/products/{accepted,pending,rejected}` (v2 list) | Moderate provider products: filter, verify/reject (v2), delete (v1), view, create/edit (v2) | v1: GET products, GET products/{id}, DELETE products/{id}; V2: GET products, GET/POST products[/{id}], GET verification/products/{id}, POST verification/products/{id}/verify\|reject; apiV1: GET get_categories_features, DELETE feature/{id}/details/{detailId}; selects get_all_category, providers_without_pagination, category_tree | products.* |
| Stories `/stories` | Moderate provider stories (discount promos): accept/reject | GET stories?keyword&provider_id&status&page; GET stories/{id}; POST stories/{id}/update-status; select providers-without-paginated | stories.* |
| Deals `/deals` | Group-buy deals: list, detail tabs (details, products, offers), accept/refuse | GET deals?keyword&status&category_id&page; GET deals/{id}; POST deals/{id}/update-status | deals.* |
| Providers `/providers`, `/providers/requests` | Wholesaler accounts: list, join requests (accept/reject, activate), create/edit with warehouse, profile with wallet (charge/withdraw), orders, products | GET provider?…; GET provider/{id}[?provider_id]; POST provider[/{id}]; DELETE provider/{id}, providers/{id}; POST providers/{id}/toggle-active-user; POST change-provider-status/{id}; GET transactions/{id}, provider_orders/{id}, provider_products/{id}; POST charge/{id}; selects | providers.* |
| Users (clients) `/users` | Client accounts: list, create/edit, profile with wallet, orders, accept/reject | GET client?keyword&page; GET/POST client[/{id}]; DELETE client/{id}; GET transactions/{id}, client_orders/{id}; POST change-user-status/{id}, charge/{id} | — |
| Admins `/admins` | Dashboard managers CRUD with role | GET managers?keyword (no page); GET/POST managers[/{id}]; DELETE managers/{id}; GET role_not_paginated, countries | — |
| Roles and permissions `/roles`, `/permissions`, `/permission-categories`, `/permission-labels` | RBAC admin: role → permission matrix; permission catalog (labels → categories → permissions with route names) | role, permission, permission_category, permission_label (+ `_not_paginated` variants); see App. G §B3 | — |
| Orders `/orders`, `/orders/show/:id` | Read-only order monitoring, invoice print, delete | GET orders?from_date&pay_type&user_id&provider_id&to_date&status&match_order_code&page; GET orders/{id}; DELETE orders/{id}; selects clients_without_pagination, providers_without_pagination | order.* |
| Returned orders | Return requests: list and order-shaped detail | GET return_orders?page&from_date&user_id&provider_id&to_date; GET return_orders/{id}; DELETE delete_return_order/{id} | order.* |
| Rates `/rates` | Product reviews list | GET rates?from_date&to_date&page | order.index |
| Coupons | Coupon CRUD | GET coupon?page&code&start_at&end_at; GET/POST coupon[/{id}]; DELETE coupon/{id} | coupons.* |
| Withdrawals `/withdrawals` | Approve or reject wallet withdrawal requests | GET withdrawals?page; POST change_status/{id} (FD `status=accepted\|rejected`, `rejected_reason`) | withdrawals.index |
| Wallet `/wallet/*` | Admin ledger, charge, withdrawal request | GET all_transations?user_type&keyword&page; POST charge; POST withdrawals | — |
| Notifications `/notifications` | Admin-sent push notifications: list, show, send | GET notifications?page; GET notifications/{id}; POST notifications (FD `title`, `body`, `type`, `user_ids[i]`); DELETE notifications/{id}; select clients_without_pagination | notifications.* |
| Contacts `/contacts` | Contact-us inbox with reply thread | GET contacts?page&keyword; GET contacts/{id}; POST contacts/{id}/reply; ticket-types CRUD (modal) | — |
| Support tickets `/support-tickets` | Ticket inbox with reply, close, realtime | GET tickets?page&keyword; GET tickets/{id}; POST tickets/{id}/reply; **GET close-ticket/{id}**; ticket-types CRUD; socket.io | tickets.* |
| Joins `/joins` | Membership join requests (read-only table) | GET join-request?user_type&keyword&page | — |

---

## 5. Realtime, push, i18n

### 5.1 Realtime

- **socket.io-client** is the only realtime mechanism. There is **no** Pusher, Laravel Echo, Firebase or Web Push.
- The URL is `import.meta.env.VITE_BASE_SOCKET_URL`, which is **undefined**, so it falls back to the page origin, path `/socket.io/`.
- Options: `{transports:["websocket"], reconnection:true, reconnectionAttempts:Infinity, reconnectionDelay:1000, reconnectionDelayMax:5000, timeout:1000}`.
- There is no auth on the handshake and no client `emit`.

| Event name | File | Payload fields read | Effect |
|---|---|---|---|
| `ticket-list:{appAuth.userData.id}` | `views/company/tickets/index.vue:186-199` | none (`console.log`) | no contract |
| `ticket-details:{ticketId}` | `views/company/tickets/Show.vue:50-66` | `value.replies` (array of `{id, sender{id,image,full_name}, content, created_at}`), `value.status` (`opened`/`closed`) | overwrites the ticket thread and status |
| COMMENTED: `sybolaays-notification:{userId}` (`title[locale]`, `body[locale]`), `un-read-messages:{userId}` (`un_read_replies`) | `layouts/default/Default.vue` | — | not live |

- Sockets are never `disconnect()`ed.
- **The .NET side** needs a socket.io-compatible emitter (or a bridge) only if live ticket updates must keep working. Otherwise the UI still functions through REST.
- No `setInterval` polling exists. The only timers are countdowns in OTP screens and 403.vue, and toast delays.

### 5.2 i18n setup

- `plugins/i18n.ts`: `createI18n({legacy:false, locale: cookie||'en', fallbackLocale: cookie||'en', messages:{ar,en}})`.
- Vuetify uses the vue-i18n adapter, and RTL is applied via `body.dir`.
- Loaded files are `en.json` (1,368 lines, 1,291 leaf keys) and `ar.json` (1,316 lines, 1,245 keys). Namespaces are `sidebar`, `TITLES`, `LABELS`, `BUTTONS`, `ERRORS` (client-side validation with `{name}`/`{value}`), `STATUS`, `ORDER`, `order_type`, `rate`, `TEXT`, `locale`, and about 100 loose keys.
- en has 53 keys missing from ar; ar has 7 keys missing from en.
- Backend text displayed verbatim, so it must be localized via `Accept-language`: dashboard stat `title`, `status_trans`, `desc_status_trans`, notification `title`/`body`, `res.data.message`, and the flat `name`/`title`/`label` fields.
- Backend messages are sometimes fed into `t()`, which passes the string through when there is no matching key.
- Content language keys in payloads are **`ar`, `en`, `urd`** (Urdu is `urd`, not `ur`).

### 5.3 Backend enum strings the UI depends on

These are used as i18n keys, as CSS mapping in `utils/getStatusColor.ts`, or in comparisons. **Keep them verbatim.**

| Domain | Values |
|---|---|
| Order `status` | `pending`, `preparing`, `in_the_way`, `delivered`, `finished`, `provider_reject`, `provider_cancel`, `client_cancel` (the filter options), plus `admin_accept`, `admin_rejected`, `admin_cancel`, `admin_in_progress`, `admin_processing`, `admin_shipping`, `admin_delivered`, `accepted`, `refused`, `rejected`, `cancelled`/`canceled`, `returned`, `completed`, `ready_to_finish` (getStatusColor/STATUS keys) |
| Order timeline `order_status[].status` | `done` \| `waiting` \| other |
| `is_payment` | `not_paid` vs other |
| `pay_type` | `cash` \| `wallet` \| `card` |
| `order_type` | `order` \| `deal` \| `story` |
| Product `verification_status` | `pending` \| `verified` \| `rejected` |
| Deal / story / provider / user `status` | `pending` \| `accepted` \| `refused` (stories filter also uses `active`) |
| Withdrawal `status` | `pending` \| `accepted` \| `rejected` |
| Ticket `status` | `opened` \| `closed` |
| Wallet transaction `type` | `charge` \| (anything else = withdrawal). The charge form sends `type` = `charge` \| `withdrawal` |
| Coupon `discount_type` | `value` \| `percentage` |
| Facility `type` | `provider` \| `wholesale` |
| Review-question `type` | `provider` \| `website` |
| Reject-reason `type` | `provider` \| `client` |
| Slider `type` | `provider` \| `category` |
| Notification send `type` | `all` \| `client` \| `provider` \| `user` |
| Notification `notify_type` / `key` | `order`, `withdrawal`, `deal`, `user`, `product`, `provider` (routing) |
| Permission category `key` | `general` \| `with_category` |
| `gender` | `male` \| `female` |
| Countries `continent` | `africa` \| `asia` \| `europe` \| `south_america` \| `north_america` \| `australia` |

---

## 6. Consolidated contract expectations, sorted by endpoint

**Scope:** LIVE endpoints only, i.e. reachable from a routed and rendered UI. Unreachable endpoints are listed in §6.9.
**Base:** `D:` unless prefixed. **Columns:** request (Q = query, FD/JSON = body) → response paths the UI reads.
**Universal rule:** every write reads `message`, and every failure reads `message`. These are not repeated per row.

### 6.1 Auth, session, profile

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| POST | `login` | JSON `{email, password}` | `data.token`, `data` (whole user, stored), `message`. Error: `message`; `register_complete_step == 1` and top-level `token` mean "continue registration" |
| POST | `logout` | — | `message`. 401 is also treated as success |
| GET | `profile` | — | `data.{id, full_name, email, gender, phone, country{phone_code,…}, image ?? avatar, user_type}` |
| POST | `update_profile` | FD `avatar?`, `full_name`, `phone`, `phone_code` (numeric code), `email`, `gender` | `data.{full_name,email,gender,phone,phone_code,avatar}` |
| POST | `change_password` | FD `password` (old), `new_password`, `new_password_confirmation` | — |
| GET | `provider_data` | — | `data.{store_name,email,location_description,city.id,district.id,categories[].id,phone,country{id,phone_code},is_open,image ?? avatar}` |
| POST | `provider_data` | FD `image?`, `store_name`, `location_description`, `email`, `city_id`, `district_id`, `category_ids[i]`, `phone`, `phone_code`, `country_id`, `is_open` | `data.{…, category.id (singular), avatar}` |
| POST | `first_step_for_register` | FD `email` (x2), `password`, `full_name`, `phone`, `country_id` | — |
| POST | `verify` | FD `code`, `phone`, `country_id` | `data.token` |
| POST | `resend_code` | FD `phone`, `country_id` | `data.token` (read by Verify) |
| POST | `edit_number` | FD `phone`, `country_id`, `old_phone`, `old_country_id` | — |
| POST | `second_step_for_register` | Header `Bearer token_ewan_register`; FD `store_name`, `location_description`, `email`, `country_id` (x2, last = phone country), `city_id`, `district_id`, `phone`, `category_id[i]` | — |
| POST | `forgot_password` | FD `phone`, `country_id` | — |
| POST | `check_code` | FD `code`, `phone`, `country_id` | — |
| POST | `reset_password` | FD `phone`, `password`, `country_id`, `code` | — |

### 6.2 Dashboard, notifications, reports

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET | `statistics` | — | `data[]` of `{title (localized, unique), count (number)}` |
| GET | `reports` | — | `data.{revenues,orders,wholesale_users,providers,stories,deals,joining_requests,contacts}.{past_week,this_week}`, `data.total_sales_count[]`, `data.total_sales_values[]` (items `title\|name\|time`, `avg\|rate_avg\|values`) |
| GET | `notifications` | Q `page` | **Two consumers.** Bell: `data[]`, `unread_count`, `meta.{last_page,current_page}`; item `{id,is_readed,title,body,created_time,key,key_id,notify_type,notify_id}`. List page: `data[]` `{id, sender_data{avatar,full_name}, title, body, is_readed, created_at}`, `meta` |
| GET | `notifications/{id}` | — | Marks read. Returns `data` = the notification: `id, sender_data{avatar,full_name,phone_code,phone}, created_time, created_at, title, body, notify_type, notify_id, is_readed, read_at (Date-parseable)` |
| POST | `notifications` | FD `title`, `body`, `type` (all\|client\|provider\|user), `user_ids[i]` | — |
| DELETE | `notifications/{id}` | FD `id` | `message\|messages` |

### 6.3 Reference data and catalog

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET | `category` | Q `user_type`, `keyword`, `page` (main grid) **or** Q `category_id`, `keyword`, `page` (sub-category grid) | `data[]{id,label,desc,tag,image (URL),parent.label,ordering,count_of_products,count_of_children,is_active,is_latest,facility_type.name,created_at}`, `meta.total` |
| GET | `category/{id}` | — | `data.{ar,en}.{label,desc,slug}`, `image`, `ordering`, `is_active`, `have_color`, `have_size`, `provider_add_product`, `parent` (object/null, `.id`). **Reads `label`, writes `name`** |
| POST | `category`, `category/{id}` (PUT-spoof) | FD `is_active`, `ar/en[name]`, `ar/en[slug]`, `ar/en[desc]`, `ordering?`, then either `parent_id=''`, `have_color`, `have_size`, `provider_add_product` **or** `parent_id` (stringified id); `image?` (File) | — |
| DELETE | `category/{id}` | FD `id` (via action-menu: no body) | `messages ?? message` |
| POST | `categories/{id}/toggle-active-item`, `categories/{id}/toggle-latest-category` | FD `_method=PATCH` only (pure toggle) | response ignored |
| GET | `category_tree` | — | `data[]{id, label\|name, children[] (recursive)}`; ids must be the same type as the selected keys |
| GET | `get_all_category`, `get_all_main_category`, `categories-without-paginated[?category_id=]` | — | `data[]{id, name\|label\|full_name}` (select sources) |
| GET | `get_categories_features` (**apiV1**) | Q `category_ids[i]` | `data.sizes[]{id,name,tag}`, `data.colors[]{id,name,image,hex}` |
| GET / POST / DELETE | `feature`, `feature/{id}` | GET Q `page`, `country_id=""`. FD `ar/en[name]`, `ordering` (may be the literal `"null"`), `is_active`, `category_ids[i]`, `values[i][value_id]`, `values[i][ar][value]`, `values[i][en][value]` | list `data[]{name,image,label,desc,facility_type.name,categories[]{id,label},ordering,count_of_products,is_active,created_at}`; show `data.{ar,en}.name, ordering, is_active, categories[].id, values[]{id,ar.value,en.value}` |
| DELETE | `feature/{id}/values/{valueId}` | — | ignored |
| GET / POST / DELETE | `size`, `size/{id}` | Q `page`, `keyword`. FD `ar/en[name\|tag\|desc]`, `ordering?`, `category_ids[i]` | show `data.{ar,en}.{name,tag,desc}, categories[].id, ordering`; card `name, image, desc\|tag, ordering, categories[]{id,label}, created_at` |
| GET / POST / DELETE | `color`, `color/{id}` | Q `page`, `keyword`. FD `ar/en[name]`, `hex`, `ordering?` | `name, ordering, hex (CSS color), is_active, created_at`; show `ar.name, en.name, ordering, hex` |
| GET / POST / DELETE | `brands`, `brands/{id}` | Q `category_id?`, `keyword`, `page`. FD `is_active`, `ar/en/urd[name]`, `categories[i][category_id]`, `image?` (attachment value) | card `image (URL), name, is_active, created_at, categories[] (must be an array){id,name}`; show `ar/en/urd.name, image, is_active, categories[]{id, parent{id}}` (non-empty) |
| POST | `brands/{id}/toggle-active-item` | FD `_method=PATCH` | — |
| GET / POST / DELETE | `facility-types`, `facility-types/{id}` | Q `keyword`, `type`, `page`. FD `is_active`, `ar/en/urd[name]`, `type`, `image?` (attachment) | card `image, name, desc, ordering, categories[], is_active, created_at, type`; show `ar/en/urd.name, type, image, is_active` |
| POST | `facility-types/{id}/toggle-active-item` | FD `_method=PATCH` | — |
| GET / POST / DELETE | `banks`, `banks/{id}` | Q `page`. FD `ar/en/urd[name]` | card fields per DetailsCard; show `ar/en/urd.name` |
| GET / POST / DELETE | `shipping_companies`, `shipping_companies/{id}` | Q `page`. FD `ar/en/urd[name]`, `price`, **`image[media]`** (attachment) | card `name, image (URL), is_active`; show `ar/en/urd.name, price, image` |
| POST | `shipping_companies/{id}/toggle-active-item` | FD `_method=PATCH` | — |
| GET / POST / DELETE | `story_themes`, `story_themes/{id}` | Q `page`. FD `ar/en/urd[name]`, `image?` | `name, image, is_active, created_at`; show `ar/en/urd.name, image` |
| POST | `story_themes/{id}/toggle-active-item` | FD `_method=PATCH` | — |
| GET / POST / DELETE | `slider`, `slider/{id}` | Q `page`. FD `ar/en[name\|desc]`, `type`, `ordering`, `category_id?`, `provider_id?`, `product_ids[i]`, `en[image]?`, `ar[image]?` (Files) | card `name, image, type, ordering, is_active, created_at`; show `ar/en.{name,desc}, type, ordering, products[].id, category_id.id (object!), provider.id, images.{ar,en}` |
| POST | `slider/{id}/toggle-active-item` | FD `_method=PATCH` | — |
| GET | `category/{id}/products` (v1, select source) | — | `data[]{id,name}` |
| GET / POST / DELETE | `reject_reason`, `reject_reason/{id}` | Q `keyword`, `type`, `page`. FD `ar/en[name\|desc]`, `type` (provider\|client), `category_id` | card `name, type, category.label, created_at`; show `ar/en.{name,desc}, type, caegory.id` (sic, the frontend typo) |
| GET / POST / DELETE | `review_questions`, `review_questions/{id}` | Q `keyword`, `type`, `page`. FD `is_active`, `ar/en/urd[title]`, `type` | list `title` (flat), `type`, `is_active`; show **`ar/en/urd.name`**, `type`, `is_active` |
| POST | `review_questions/{id}/toggle-active-item` | FD `_method=PATCH` | — |
| GET / POST / DELETE | `zones`, `zones/{id}` | Q `city_id`, `district_id`, `page`. FD `lng`, `lat`, `location`, `ar/en/urd[name]`, `postal_code`, `city_id`, `district_id`, `is_active`, `area[i][lat]`, `area[i][lng]` (closed polygon, last = first) | card `name, is_active, city.name, district.name, postal_code`; show `ar/en/urd.name, city.id, district.id, location, lat, lng, is_active, area.coordinates[0][][lng,lat]` (GeoJSON) |
| POST | `features/{zoneId}/toggle-active-item` | FD `_method=PATCH` | **The ZonesCard bug: it targets features** |
| GET | `cities-without-paginated`, `districts-without-paginated[?city_id=]`, `countries_without_pagination`, `cities_without_pagination`, `country/{id}/cities`, `city/{id}/districts`, `countries` | — | `data[]{id,name}`; `countries` also `phone_code`, `phone_number_limit`, `image` (BasePhone) |

### 6.4 Geography and settings (`/scope-settings`)

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET | `countries` | Q `page`, `keyword` | `data[]{id,image,name,phone_number_limit,phone_code,short_name,nationality,currency,is_active}`, `meta` |
| GET | `countries/{id}` | — | `ar/en.{name,slug,currency,nationality}`, `short_name`, `phone_code`, `continent`, `image`, `phone_number_limit` |
| POST | `countries`, `countries/{id}` (PUT-spoof) | FD `ar/en[name\|slug\|nationality\|currency]`, `continent`, `short_name`, `phone_code`, `phone_number_limit`, `image?` | — |
| DELETE | `countries/{id}` | — | — |
| GET | `cities` | Q `page`, `country_id`, `keyword` | `data[]{id,name,is_shapping (sic),shipping_price,postal_code,country.name}` |
| GET | `cities/{id}` | — | `ar/en.{name,slug}`, `postal_code`, `country.id`, `is_shapping`, `short_name`, `shipping_price` |
| POST | `cities`, `cities/{id}` | FD `ar/en[name\|slug]`, `short_name?`, `shipping_price?`, `country_id`, `postal_code`, **`is_shipping`** | — |
| DELETE | `cities/{id}` | — | — |
| GET | `districts` | Q `page`, `keyword` | `data[]{id,name,city.name,postal_code}` |
| GET | `districts/{id}` | — | `ar/en.{name,slug}`, `city.id`, `postal_code`, `short_name`, `area[]{lat,lng}` |
| POST | `districts`, `districts/{id}` | FD `ar/en[name]`, `ar/en[slug]` (sent = the name), `city_id`, `postal_code`, `short_name?`, `area[i][lat\|lng]` | — |
| DELETE | `districts/{id}` | — | — |
| GET | `about`, `terms`, `privacy` | Q `page`, `keyword` | `data[]{id,title,image,ordering,created_at}`, `meta` |
| GET | `about/{id}`, `terms/{id}`, `privacy/{id}` | — | `ar/en.{title,desc,slug}`, `ordering`, (about) `images.{ar,en}` |
| POST | `about[/{id}]`, `terms[/{id}]`, `privacy[/{id}]` | FD `ar/en[title\|slug\|desc]`, `ordering`, (about) `ar[image]?`, `en[image]?` | — |
| DELETE | `about/{id}`, `terms/{id}`, `privacy/{id}` | — | — |
| GET | `settings` | — | `data[]{key,value}` |
| POST | `settings` | **JSON** flat object of every key from GET (+ `email`), values may be strings | — |

### 6.5 Website CMS (singletons and lists)

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET / POST | `home-hero-section` | FD `image?`, `ar/en[title\|desc]` | `data[0].{ar,en}.{title,desc}, image.media, id` |
| GET / POST | `home-hero-point` | FD `data[0..2][image]` (always sent, `""` = keep), `data[i][ar\|en][title\|desc]` | `data[0..2]` same fields |
| GET / POST | `home-united-nations-goals-content`, `about-hero-content`, `blog-hero-content`, `event-hero-content`, `our-service-hero-content` | FD `ar[desc]`, `en[desc]` | `data[0].{ar,en}.desc, id` |
| GET / POST | `about-content` | FD `data[visions\|goals\|strategies][ar\|en][desc]` | `data[0..2]` = visions, goals, strategies **in that order**; `.ar.desc`, `.en.desc` |
| GET / POST | `about-values` | FD `data[0..3][image]` (`""` = keep), `data[i][ar\|en][title]` | `data[0..3].{ar,en}.title, image.media` |
| GET / POST | `governance-disclosure-and-orality` | FD `image?`, `file?` (may be the existing URL string) | `data[0].image.media, file.media, id` |
| GET / POST | `governance-policies-and-regulations` | FD `image?`, `file?`, `ar/en[desc]` | `data[0].{ar,en}.desc, image.media, file.media` |
| GET / POST / DELETE | `blogs`, `blogs/{id}` | Q `page`, `keyword`. FD `ar/en[title\|sub_title\|desc]`, `image?` (attachment) | list `image.media, name, {ar,en}.{title,desc}`; show `ar/en.{title,sub_title,desc}, image` (used as a URL) |
| GET / POST / DELETE | `events`, `events/{id}` | Q `page`, `keyword`. FD `ar/en[title\|desc]`, `main_image?`, `images[i]`, `videos[i]` (attachment values) | list `main_image.media, {ar,en}.{title,desc}`; show `ar/en.{title,desc}, images[]{id,media}, videos[]{id,media}, main_image.media` |
| GET / POST | `goals-and-service`, `goals-and-service/{id}` | Q `keyword`. FD `image?`, `ar/en[title\|desc]` | `image.media, {ar,en}.{title,desc}, is_active, name` |
| DELETE / POST | `services/{id}`, `services/{id}/toggle-active-item` | (via ServicesCard) | **Different resource name from CRUD** |
| GET / POST / DELETE | `united-nations-goals`, `united-nations-goals/{id}` | Q `keyword`, `page`. FD `image?`, `ar/en[title\|desc]`, `background` | `{ar,en}.{title,desc}, image.media, background` |
| GET / POST / DELETE | `members`, `members/{id}` | Q `keyword` (no page). FD `ar/en[name\|job_title]` | `{ar,en}.{name,job_title}` |
| GET / POST / DELETE | `organizational-structure`, `organizational-structure/{id}` | Q `page`, `keyword`. FD `ar/en[name]`, `parent_id?`, `image?` | `{ar,en}.name, parent.id, parent.{ar,en}.name, image.media, is_active` |
| GET | `list/organizational_structure` | — | `data[]{id,name}` |
| POST | `G:attachments` | FD `file`, `model` (e.g. contents, blogs, brands, events, facility_types, goals, org_structures, shipping_companies, story_themes, users), `attachment_type` (image\|file) | `data` (opaque value posted back by the page) |
| POST | `G:multi-attachments` | FD `data[i][file]`, `data[i][model]`, `data[i][attachment_type]` | `data[]` |
| DELETE | `general/attachments/{id}` (**on D:, not G:**, because the leading `/` doesn't escape baseURL) | FD `id` | `message` |

### 6.6 Products, stories, deals (v1 + v2)

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET | `products` | Q `keyword`, `category_id`, `provider_id`, `status` (verification), `page`, `sort=created_at`, `order=desc` | `data[]{id,name,desc,media[0].image,provider{id,avatar,full_name},ordering,code,is_active,verification_status}`, `meta`, top-level `accepted_products`, `almost_sold_out_products`, `pending_products`, `refused_products` |
| GET | `products/{id}` | — | `{en,ar}.{name,desc}`, `id`, `is_active`, `created_at`, `categories[]{id,image,label}`, `number_of_orders`, `rate_avg`, `images[].media`, `main_image`, `media[].image`, `name` |
| DELETE | `products/{id}` | FD `id` | — |
| GET | `V2:products` | Q `keyword`, `category_id`, `provider_id`, `verification_status?`, `page`, `sort`, `order` | `data[]` (same row fields), `meta` |
| GET | `V2:products/{id}` | — | `ordering, code, is_active, provider.id, product_details[0].quantity, categories[].id, values[]{id,size,color}, ar/en.{name,desc}, media[].image, id` |
| POST | `V2:products`, `V2:products/{id}` (PUT-spoof) | FD `verification_status=verified`, `products_image[i][image]` (File), `category_ids[i]`, `product_details[i][value_id\|color_id\|size_id]` (may all be `""`), `provider_id`, `ar/en[name\|desc]`, `code`, `ordering?`, `is_active` | — |
| GET | `V2:verification/products/{id}` | — | `data.verification_status` |
| POST | `V2:verification/products/{id}/verify` | — | `message` |
| POST | `V2:verification/products/{id}/reject` | JSON `{rejection_reason}` | `message` |
| DELETE | `feature/{productId}/details/{detailId}` (apiV1) | — | practically unreachable |
| GET | `stories` | Q `keyword`, `provider_id`, `status` (pending\|active\|refused), `page` | `data[]{id,status,quantity,price,price_before_discount,discount,product{main_image,name,main_category.name,sub_category.name},provider{id,full_name,facility_type.name}}`, `meta`, top-level `pending_stories`, `canceled_stories`, `active_stories` |
| GET | `stories/{id}` | — | `id, status, notes, price, discount, price_before_discount, enquiries_count, views_count, likes_count, orders_count, product{name,desc,features[]{id,name,value},images[].media,main_image,media[].image}` |
| POST | `stories/{id}/update-status` | FD `status=refused`, `notes` **or** JSON `{status:"accepted"}` | `data.status` |
| GET | `deals` | Q `keyword`, `status`, `category_id`, `page` (overridden by `type` if present) | `data[]{id,products_count,created_at,first_product{main_image,name},sub_total,sub_categories[]{id,name},offers_count,status}`, `meta` |
| GET | `deals/{id}` | — | `id, status, serial_number, created_at, offers_count, total, user{facility_type.name,full_name,email,created_at}, address{address,lat,lng}, sub_total, shipping_type, date, shipping_price, notes, offers[]{id,sub_total,order_id,date,user.full_name,pay_type,is_available_all}, products[]{name,main_category.name,sub_category.name,price,quantity,images[].media,main_image}` |
| POST | `deals/{id}/update-status` | FD `status=refused`, `notes` **or** JSON `{status:"accepted"}` | `data.status` |

### 6.7 People (providers, clients, admins, RBAC, joins)

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET | `provider` | Q `status`, `city_id`, `country_id`, `keyword`, `page` | `data[]{id,avatar,image,full_name,email,phone_code,phone,country.name,number_of_orders,is_active,company.name,account_verification,is_admin_active_user,status}`, `meta` |
| GET | `provider/{id}` | Q `provider_id` (form only) | `full_name, email, is_active, country{id,name,currency}, categories[].id, phone, phone_code, avatar, id, status, lat, lng, company{lat,lng,email,whats}, commercial_registration_number, commercial_registration_date, store_data{store_name,email,is_open,image,phone,phone_code,lat,lng,location_description,location_instruction,country{id,name,currency},city{id,name},district{id,name},category{name_ar,name_en}}` |
| POST | `provider`, `provider/{id}` | FD `avatar?`, `image?`, `lng?`, `lat?`, `location_description?`, `location_instruction?`, `provider_id` (edit), `password?`, `full_name`, `store_name`, `country_id`, `provider_country_id`, `city_id`, `district_id`, `phone`, `email`, `provider_phone`, `provider_email`, `is_active`, `is_open`, `category_ids[i]` (child ids only) | — |
| DELETE | `provider/{id}` (list) and `providers/{id}` (requests) | FD `id` | — |
| POST | `providers/{id}/toggle-active-user` | FD `_method=PATCH` | — |
| POST | `change-provider-status/{id}` | FD `status=refused`, `notes` \| JSON `{status:"accepted"}` | `data.status` (lists); **on Show, `data` replaces the whole provider** (full show shape) |
| GET | `transactions/{userId}` | — | `data.balance` (number), `data.transactions[]{id,type,amount,create_at,balance_before,balance_after}` |
| POST | `charge/{userId}` | FD `amount`, `type` (charge\|withdrawal) | — |
| GET | `provider_orders/{id}`, `client_orders/{id}` | Q `page` | `data[]{id,items[]{id,product_detail.name},pay_type,status,distance,price_details{total_price,currency}}`, `meta` |
| GET | `provider_products/{id}` | Q `page` | `data[]{id,name,media[0].image,product_details[0]{quantity,price,offer_price}}`, `meta` |
| GET | `providers_without_pagination`, `providers-without-paginated`, `clients_without_pagination` | — | `data[]{id,name\|full_name}` |
| GET | `client` | Q `keyword`, `page` | `data[]{id,avatar,full_name,email,phone_code,phone,country.name,number_of_orders,is_active}`, `meta` |
| GET | `client/{id}` | — | `full_name, email, is_active, country{id,name,currency,phone_code,phone_number_limit}, lat, lng, location_description, phone, phone_code, image ?? avatar, id, status, company{lat,lng}` |
| POST | `client`, `client/{id}` | FD `avatar?`, `lng?`, `lat?`, `location_description?`, `full_name`, `country_id`, `phone`, `phone_code`, `email`, `is_active`, `password?` | — |
| DELETE | `client/{id}` | FD `id` | — |
| POST | `change-user-status/{id}` | FD `status=refused`, `notes` \| JSON `{status:"accepted"}` | **`data` replaces the user** (users/Show) |
| GET | `managers` | Q `keyword` (**no page**) | `data[]{id,full_name,avatar,email,role.name,phone_code,phone,created_at}`, `meta` |
| GET | `managers/{id}` | — | `full_name, email, is_active, phone, country{phone_code,phone_number_limit,…}, gender, role.id, image ?? avatar, id` |
| POST | `managers`, `managers/{id}` | FD `image?`, `full_name`, `phone`, `phone_code`, `email`, `gender`, `is_active`, `role_id?`, `password?`, `password_confirmation?` | — |
| DELETE | `managers/{id}` | FD `id` | — |
| GET | `role_not_paginated` | — | `data[]{id,name}` |
| GET | `role` | — | `data[]{id, name (flat)}`, `meta` |
| GET | `role/{id}` | — | `ar.name, en.name, permission[]{id}` (**singular key**) |
| POST | `role`, `role/{id}` | FD `ar/en[name]`, `permission_ids[i]` | — |
| DELETE | `role/{id}` | FD `id` | — |
| GET | `permission_category_not_paginated` | — | `data[]{id, ar.name, en.name, permissions[]{id (number), title?, ar.title, en.title}}` |
| GET | `permission` | — | **Categories** `data[]{ar/en.name, key, created_at, permissions[]{id, ar.title, en.title, show_in_side_bar, is_control_permission}}`, `meta` |
| GET | `permission/{id}` | — | `ar.title, en.title, icon, front_route_name, show_in_side_bar, is_control_permission, permission_category` (**localized category NAME string**), `id` |
| POST | `permission` | FD per row `titles[i][ar\|en][title]`, `icons[i]`, `back_route_names[i]?`, `front_route_names[i]?`, `is_control_permissions[i]`, `show_in_side_bar[i]`, plus `permission_category_id` | — |
| POST | `permission/{id}` | FD `_method=PUT` (x2), `ar/en[title]`, `icon?`, `back_route_name`, `front_route_name`, `is_control_permission`, `show_in_side_bar`, `permission_category_id` | — |
| DELETE | `permission/{id}` | FD `id` | — |
| GET | `permission_category` | — | `data[]{id, ar/en.name, permission_label.{ar,en}.name, key, created_at}`, `meta` |
| GET | `permission_category/{id}` | — | `ar/en.name, key, icon, permission_label.id` |
| POST | `permission_category[/{id}]` | FD `ar/en[name]`, `icon`, `permission_label_id`, `key` | — |
| DELETE | `permission_category/{id}` | FD `id` | — |
| GET | `permission_label`, `permission_label/{id}`, `permission_label_not_paginated` | — | `{ar,en}.name, key, icon, id`; select `id, name` |
| POST | `permission_label[/{id}]` | FD `ar/en[name]`, `icon`, `key` | — |
| DELETE | `permission_label/{id}` | FD `id` | — |
| GET | `join-request` | Q `user_type`, `keyword`, `page` | `data[]{name,email,phone,work_place,id_card_number,id_card_resource,d_o_b,residence_place,annual_subscription_amount,created_at}`, `meta` |

### 6.8 Orders, finance, support

| Method | Path | Request | Response read / notes |
|---|---|---|---|
| GET | `orders` | Q (always all keys) `from_date`, `pay_type`, `user_id`, `provider_id`, `to_date`, `status`, `match_order_code`, `page` | `data[]{id,match_order_code,client{id,avatar,full_name},provider?{id,avatar,full_name},price_details{total_price,currency},address.location_description,pay_type,status,status_trans}`, `meta` |
| GET | `orders/{id}` | — | `id, status, desc_status_trans, is_payment, pay_type, order_status[]{key,icon,status}, distance, provider_reject_reason, note, provider{avatar,full_name,email,phone,phone_code,country.name}, client{…same} (non-null), address{country.name,city.name,location_description,postal_code,lat,lng}, items[]{id,price (number),total_price (number),product_detail{media[0].image,name,quantity,price,currency}}, price_details{app_price,app_percentage,total_item_price_before_discount,total_item_price_after_discount,shipping_price,vat_price,vat_percentage,discount_value,total_price,currency}` (plus the Recept invoice fields) |
| DELETE | `orders/{id}` | FD `id` | — |
| GET | `return_orders` | Q `page`, `from_date`, `user_id`, `provider_id`, `to_date` | `data[]{id,order.id,client{id,avatar,full_name},provider{…},return_order_items[]{id,item{id,product_detail.name}},total_returned_price (number),created_at}`, `meta` |
| GET | `return_orders/{id}` | — | **The same order shape as `orders/{id}`** |
| DELETE | `delete_return_order/{id}` | FD `id` | — |
| GET | `rates` | Q `from_date`, `to_date`, `page` | `data[]{user{id,avatar,full_name},provider{…},provider_product{id,name,media[0].image},order.id,rate,review}`, `meta` |
| GET | `coupon` | Q `page`, `code`, `start_at`, `end_at` | `data[]{id,image,code,discount_type,discount_amount,max_discount,max_used_num,max_used_for_user,created_at,start_at,end_at,is_active}`, `meta` |
| GET | `coupon/{id}` | — | `code, start_at (date), start_time, end_at, end_time, max_used_for_user, max_used_num, is_active, max_discount, discount_type, discount_amount, image` |
| POST | `coupon`, `coupon/{id}` | FD `image?`, `start_at`/`end_at` as `"yyyy-MM-dd HH:mm"`, `code`, `max_used_for_user`, `max_used_num`, `is_active`, `discount_type`, `discount_amount`, `max_discount` | — |
| DELETE | `coupon/{id}` | FD `id` | — |
| GET | `withdrawals` | Q `page` | `data[]{id,client{id,avatar,full_name},account_number,bank_name,amount,status,created_at}`, `meta` |
| POST | `change_status/{withdrawalId}` | FD `status` (accepted\|rejected), `rejected_reason` | `message \|\| messages` |
| POST | `withdrawals` | FD `amount`, `bank_name`, `city`, `branch`, `account_number`, `iban` | — |
| GET | `all_transations` (sic) | Q `user_type`, `keyword`, `page` | `data[]{object.key_data{avatar,full_name,phone},type,amount,balance_before,balance_after,currency,create_at,create_time}`, `meta` |
| POST | `charge` (no id) | FD `amount`, `transaction_id` | — |
| GET | `contacts` | Q `page`, `keyword` | `data[]{id,image,full_name,email,content,created_at,read_at}`, `meta` |
| GET | `contacts/{id}` | Q `keyword=""` | `id,status,email,full_name,created_at,read_at,content,replies[]{id,content,created_at}` |
| POST | `contacts/{id}/reply` | FD `reply` | **`data.replies`** (the whole contact) |
| GET | `tickets` | Q `page`, `keyword` | `data[]{id,ticket_number,user{image,full_name,facility_type.name},ticket_type.title,status,created_at,unread_messages}`, `meta` |
| GET | `tickets/{id}` | Q `keyword=""` | `id,ticket_number,status,phone,created_at,content,ticket_type.title,user{id,image,full_name,email,phone_code,phone},replies[]{id,sender{id,image,full_name},content,created_at}` |
| POST | `tickets/{id}/reply` | FD `reply` | **`data`** = the single new reply |
| GET | `close-ticket/{id}` | — | `data.status` (state change via GET) |
| GET / POST / DELETE | `ticket-types`, `ticket-types/{id}` | Q `page` (from `page_num`). FD `type=about`, `ar/en/urd[title]` | `data[]{id,title,ar.title,en.title,urd.title}`, `meta` |
| GET | `join-request` | see §6.7 | |

### 6.9 Endpoints present in code but NOT reachable from the live UI

These are informational. .NET does not need them for the portal to keep working.

- **DEAD-UI in routed files:**
  - `POST change_status/{id}` from orders, returned-orders and rates (copy-paste, never rendered).
  - `POST products/{id}/update-status`.
  - `POST V2:verification/products/{id}/update-status`.
  - `POST change-user-status/{id}` from categories, joins and transactions.
  - `POST import_sub_category`.
  - `DELETE rates/{id}`, `DELETE joins/{id}`, `joins/{id}/toggle-*`, `members/{id}/toggle-active-user`, `admins/{id}/toggle-active-user`, `users/{id}/toggle-ban-user`, `products/{id}/toggle-active-product`, `Transactions/{id}*`.
  - `GET close-contact/{id}`.
  - Toggle URLs passed to cards with a hidden switcher: banks, blogs, colors, events, features, cancel-reasons, sizes, districts.
  - `is_active/{id}` with models `cities` and `brand_countries`.
- **ORPHAN components:** `PUT/POST order/{id}/change_status` (OrderTable, ChangeStatus), `faq/*`, `package/*`, `delete_product_deal/{id}`, `delete_availability`, `restore_ids`, `delete_ids`, `employee/archive-all`, `order_discount/*`, `availabilities`, `pos_order_type`, `online_order_type`, `delivery_area/trashed`, `sub_category/*`, `categories*` (categories1), `facility-types-without-paginated`, `users*` (joins/Form, transactions/Form), `delete_blog_section/{id}`, `return_orders/{id}` (withdrawals/Show), `orders/{id}` (rates/Show).
- **Legacy POS trees** (Appendix B, C): about 130 endpoints. Examples: `store*`, `kot*`, `printer*`, `table*`, `area`, `all_area`, `work_time`, `holiday*`, `token_screen`, `table_available*`, `pos_waiting_time*`, `central_kitchen*`, `available_order_type*`, `integration_setting`, `subscribe`, `subscribe_confirm`, `subscriptions`, `cancel_subscription/{id}`, `packages`, `loyal_program/{id}`, `food_icon*`, `item_discount*`, `item_modifier*`, `menu_item*`/`product*`, `modifier*`, `sub_modifier*`, `order_discount*`, `payment_method*`, `surcharge*`, `tax_rate*`, `item_lists`, `export_*`/`import_*`, and `pos/*` (pos store).
- **COMMENTED:** `permission_not_paginated`, `update_lang`, `un-read-messages-count`, `export_sub_category?lang=`, `export_sample_sub_category_data?lang=`, `GET charge`, `GET Withdrawals`, `subscriptions/{id}`, `report/{id}/client-feedbacks-excel-sheet`, and socket notification channels.

### 6.10 Mismatches worth flagging when cross-checking the Laravel routes

The orders/finance extractor already cross-referenced `routes/api/dashboard.php`. These live calls **have no matching dashboard route today**, so they are currently broken in Laravel too:

| Live call | Laravel today |
|---|---|
| `DELETE delete_return_order/{id}` | Only the provider API has it, as POST |
| `GET all_transations` | Exists only in the client/provider APIs; the dashboard has `transactions/{user_id}` |
| `POST charge` (no id) | Laravel has `charge/{user_id}` |
| `DELETE products/images/{id}` (would go to v1) | Laravel defines it in v2. It is practically unreachable because previews carry no `id` |

Verify the rest in the backend cross-check doc. Preserve current behaviour; do not "fix" it in a way that requires FE changes.

**Distinct endpoint count:** a script count over the §6.1–§6.8 tables gives **174 distinct LIVE path templates and ≈285 distinct method+path combinations**. Of these, 7 are V2 (`products`, `products/{id}`, `verification/products/{id}[/verify|/reject]`), 2 are on `/api/general` (`attachments`, `multi-attachments`), and the rest are on `/api/dashboard`.

---

## 7. Files read appendix

The complete list of every file with its line count, generated with `wc -l`, and binary assets counted per folder, is appended after Appendices A–H. In summary:

| Group | Files | Lines |
|---|---|---|
| Root config (`index.html`, `vite.config.ts`, `package.json`, `tsconfig*.json`, `tailwind.config.js`, `postcss.config.js`, `vercel.json`, `auto-imports.d.ts`, `components.d.ts`, `json-typings.d.ts`, `.env`, `README.md`, `.eslintrc.js`, `.editorconfig`, `.browserslistrc`, `.gitignore`, `.vscode/launch.json`) | 19 | ≈570 |
| `src/` code (`.vue`/`.ts`/`.js`/`.json`/`.scss`/`.css`) | 541 | 85,269 |
| Binary assets | 141 svg, 86 png, 2 jpg, 1 gif under `src/assets`; 19 ttf, 4 woff, 8 woff2 under `src/styles`; 31 files under `public/` | — |

`package-lock.json` (252 KB) was not read line by line; only the installed axios version was checked (1.9.0).

---

# Appendices A–H — per-area call inventories (extractor notes, verbatim)

> These are the raw extractor notes. Each lists every call site with `file:line`, method, URL, query, body encoding and fields, response paths, error handling, and indirect calls via shared components. Paths inside a note are relative to the folder named in its header. Two corrections apply to these notes:
> 1. Appendix D says products/{accepted,pending,rejected}.vue ignore the router's `statusFilter` prop. That is wrong: the wrapper has a single root, so `statusFilter` falls through to `ProductsList` and is used (`verification_status` is sent).
> 2. Appendix A lists `order/OrderTable.vue` as used by orders pages. It is actually unreachable (§1.5).


## Appendix A — source: `A-components-layouts.md`

### A — src/components/** + src/layouts/** (Ewan-Vue-Admin) — consumer-side API contract notes

Scope: `D:\Ewan-Vue-Admin\Ewan-Vue-Admin\src\components\**` (115 files) + `src\layouts\**` (6 files). Every file read in full with `cat -n`.
Global component registrations confirmed in `src/plugins/components.ts`: `BaseSelect` = `components/inputs/BaseSelect.vue`, `action-menu` = `menus/ActionMenu.vue`, `Deleter` = `global/Deleter.vue`, `GlobalSwitcher` = `inputs/GlobalSwitcher.vue`, `notify` = `global/NotificationModal.vue`.

Conventions below: "global axios" = `import axios from "axios"` (baseURL `{host}/api/dashboard`, Bearer `localStorage.token_ewan`, `Accept-language`). axios `combineURLs` strips a leading `/`, so `/notifications/5` still resolves to `{host}/api/dashboard/notifications/5`.

---

#### A. Files read (path relative to repo root, line count from `wc -l`)

Totals: **121 files, 12,342 lines.** **Binary assets in these folders: 0** (no images/svg/fonts live under components/ or layouts/; all assets are referenced from `src/assets/**` or `/public`).

### src/components/cards (26 files)
| file | lines |
|---|---|
| src/components/cards/BaseCard.vue | 11 |
| src/components/cards/BaseCard1.vue | 32 |
| src/components/cards/BlogCard.vue | 84 |
| src/components/cards/brands/BrandCard.vue | 72 |
| src/components/cards/CancelDetailsCard.vue | 93 |
| src/components/cards/Categories/Category.vue | 123 |
| src/components/cards/CategoryCard.vue | 116 |
| src/components/cards/ColorsCard.vue | 87 |
| src/components/cards/DetailsCard.vue | 92 |
| src/components/cards/EventCard.vue | 84 |
| src/components/cards/Faq.vue | 77 |
| src/components/cards/FeaturesCard.vue | 141 |
| src/components/cards/items.vue | 36 |
| src/components/cards/NotificationsCard.vue | 76 |
| src/components/cards/ServicesCard.vue | 84 |
| src/components/cards/SettingCard.vue | 28 |
| src/components/cards/ShippingCard.vue | 48 |
| src/components/cards/SliderCard.vue | 74 |
| src/components/cards/SmallDetailsCard.vue | 59 |
| src/components/cards/StateCard.vue | 29 |
| src/components/cards/StaticsCard.vue | 49 |
| src/components/cards/StoryCard.vue | 51 |
| src/components/cards/StructureCard.vue | 89 |
| src/components/cards/TermsCard.vue | 46 |
| src/components/cards/ThemeCard.vue | 55 |
| src/components/cards/zones/ZonesCard.vue | 104 |

### src/components (root + small folders)
| file | lines |
|---|---|
| src/components/CartImagesSwiper.vue | 47 |
| src/components/GlobalError.vue | 17 |
| src/components/ImagesSwiper.vue | 60 |
| src/components/InputIcon.vue | 23 |
| src/components/Loader.vue | 94 |
| src/components/Map.vue | 185 |
| src/components/Map1.vue | 161 |
| src/components/SectionLoader.vue | 20 |
| src/components/SectionTitle.vue | 33 |
| src/components/SvgIcon.vue | 27 |
| src/components/charts/Bar.vue | 137 |
| src/components/charts/Doughnut.vue | 85 |
| src/components/charts/Line.vue | 80 |
| src/components/charts/OrderRate.vue | 85 |
| src/components/core/BaseForm.vue | 17 |
| src/components/customers/FeedbackCard.vue | 52 |
| src/components/customers/MostOrdered.vue | 25 |
| src/components/customers/ReviewCard.vue | 48 |
| src/components/deals/DealsCard.vue | 192 |
| src/components/deals/DealsDetails.vue | 181 |
| src/components/deals/DealsOffers.vue | 33 |
| src/components/deals/DealsOffersCard.vue | 76 |
| src/components/deals/DealsProductCard.vue | 101 |
| src/components/deals/DealsProducts.vue | 73 |
| src/components/email/CreateMessage.vue | 82 |
| src/components/email/EmailCard.vue | 100 |
| src/components/home/MostProducts.vue | 115 |
| src/components/home/Orders.vue | 20 |
| src/components/home/Products.vue | 135 |
| src/components/home/Stories.vue | 146 |
| src/components/icons/Check1.vue | 7 |
| src/components/marketing-reports/card.vue | 25 |
| src/components/messages/MessageCard.vue | 53 |
| src/components/notifications/NotificationCard.vue | 81 |
| src/components/order/OrderTable.vue | 296 |
| src/components/order/Recept.vue | 331 |
| src/components/packages/PackageCard.vue | 94 |
| src/components/products/ProductsList.vue | 340 |
| src/components/reports/HourlySalesReport.vue | 53 |
| src/components/reports/Items.vue | 52 |
| src/components/reports/OrdersByStore.vue | 22 |
| src/components/reports/SalesStats.vue | 11 |
| src/components/reports/SalesStore.vue | 22 |
| src/components/reports/TopGrossingItems.vue | 35 |
| src/components/skelton/FormSkelton.vue | 48 |
| src/components/store-setup/Popup.vue | 24 |

### src/components/filters, global, inputs, menus
| file | lines |
|---|---|
| src/components/filters/BaseDate.vue | 127 |
| src/components/filters/BaseFilter.vue | 242 |
| src/components/filters/BaseSelect.vue | 150 |
| src/components/filters/BaseSideFilter.vue | 278 |
| src/components/global/AddNew.vue | 51 |
| src/components/global/BasePagination.vue | 130 |
| src/components/global/BreadCrumbs.vue | 80 |
| src/components/global/ConfirmModal.vue | 53 |
| src/components/global/Deleter.vue | 140 |
| src/components/global/Modal.vue | 81 |
| src/components/global/MultiArchive.vue | 98 |
| src/components/global/MultiSelect.vue | 49 |
| src/components/global/NormalDelete.vue | 63 |
| src/components/global/NotificationModal.vue | 40 |
| src/components/global/Restore.vue | 72 |
| src/components/global/SuccessModal.vue | 18 |
| src/components/inputs/AvailabilitySelect.vue | 183 |
| src/components/inputs/BaseButton.vue | 54 |
| src/components/inputs/BaseCheckbox.vue | 265 |
| src/components/inputs/BaseChoices.vue | 99 |
| src/components/inputs/BaseDate.vue | 167 |
| src/components/inputs/BaseEditor.vue | 62 |
| src/components/inputs/BaseFile.vue | 294 |
| src/components/inputs/BaseFileMulti.vue | 317 |
| src/components/inputs/BaseInput.vue | 117 |
| src/components/inputs/BaseInputColor.vue | 89 |
| src/components/inputs/BasePassword.vue | 87 |
| src/components/inputs/BasePhone.vue | 178 |
| src/components/inputs/BaseQuantity.vue | 96 |
| src/components/inputs/BaseSelect copy.vue | 44 |
| src/components/inputs/BaseSelect.vue | 323 |
| src/components/inputs/BaseTreeSelect.vue | 211 |
| src/components/inputs/GlobalSwitcher.vue | 136 |
| src/components/inputs/NoramlSelect.vue | 80 |
| src/components/inputs/Quill.vue | 177 |
| src/components/inputs/Select.vue | 159 |
| src/components/inputs/SelectDateTime.vue | 226 |
| src/components/inputs/SelectItems.vue | 4 |
| src/components/inputs/Switcher.vue | 116 |
| src/components/menus/ActionMenu.vue | 170 |
| src/components/menus/Menu.vue | 86 |
| src/components/menus/NotificationMenu.vue | 128 |
| src/components/menus/SideMenu.vue | 104 |

### src/layouts
| file | lines |
|---|---|
| src/layouts/auth/Auth.vue | 37 |
| src/layouts/auth/Navbar.vue | 45 |
| src/layouts/default/Default.vue | 85 |
| src/layouts/default/Navbar.vue | 114 |
| src/layouts/default/ProfileMenu.vue | 95 |
| src/layouts/default/Sidebar.vue | 538 |

---

#### B. API call inventory

### B.1 Shared HTTP components — exact behavior (these are what pages call indirectly)

#### B.1.1 `src/components/menus/ActionMenu.vue` (global `action-menu`)
- `ActionMenu.vue:150-151` | **DELETE** | `` `${props.name}/${props.item?.id}` `` → `{host}/api/dashboard/{name}/{id}` | global axios
- Props: `item` (Object; uses `item.id`), `name` (String = resource path), booleans `edit`, `show`, `add`, `remove`, `restore`, `archive`, `showTitle` (default `"show"`, rendered as `$t('BUTTONS.'+showTitle)`).
- Trigger: "delete" menu item (`remove=true`) AND "archive" menu item (`archive=true`) BOTH open the same confirm modal and BOTH send the same `DELETE {name}/{id}` (the `archiveType` flag is set but never used). So "archive" == soft-delete via DELETE on the backend.
- If `item.id` is falsy, no HTTP; just emits `remove`.
- Body: none. Query: none.
- Response read: `res.data.messages ?? res.data.message` (toast.success). Note plural `messages` checked first.
- Error read: `err.response.data.message` (toast.error). No 422 field errors.
- Emits: `remove` (no payload) on success; `edit`, `show` (no HTTP); `restore` (emitted — parent must do the HTTP, usually via `Restore.vue`). Declares `reload` is NOT emitted (pages bind `@reload` but it never fires).
- The `add` menu item has no click handler (dead).

#### B.1.2 `src/components/global/Deleter.vue` (global `Deleter`)
- `Deleter.vue:118-122` | **`props.method` (default `"post"`)** | `props.url` verbatim | global axios
- Body: **FormData** always (even for DELETE): `id` = `props.id` (only if truthy), `model` = `props.modalType` (only if set). No `_method`.
- If `props.url` is empty → no HTTP, emits `remove` immediately.
- Response read: `res.data.message ? res.data.message : res.data.messages` (toast.success); `res.data.data` is emitted as the `remove` payload.
- Error read: `err.response.data?.message` → shown in a "Sorry" `notify` modal for 2s (no toast).
- Props also: `icon`, `iconName` (default `trash`), `iconClass`, `classes`, `title`, `noIcon`, `buttonName` (default `BUTTONS.delete`), `message` (default `TITLES.finalDelete`).
- **Backend implication:** DELETE requests arrive with a multipart body containing `id` (and maybe `model`); .NET must tolerate/ignore a body on DELETE. When `method` is omitted the call is a **POST** with FormData `id`/`model`.

#### B.1.3 `src/components/global/Restore.vue` (local import name `Restore`)
- `Restore.vue:59-60` | **POST** (method-spoofed PUT) | `props.url` verbatim | global axios
- Body: **FormData** `_method=PUT` only.
- Response: `res.data.message` (toast.success). Error: `err.response.data.message` (toast.error).
- Emits `remove` on success, `close` on cancel.
- Note: the Modal is rendered with `v-if="true"` → the confirm dialog is shown immediately when the component mounts (parents mount it conditionally). The trigger button is also always rendered.

#### B.1.4 `src/components/global/MultiArchive.vue`
- `MultiArchive.vue:78-79` | **POST** | `props.url` verbatim | global axios
- Body: **FormData** `model` = `props.model`; `ids[0]`, `ids[1]`, ... = each element of `props.items` (indexed bracket encoding); if `props.url == "restore_ids"` also `_method=PUT`.
- Known URL values (from in-component comparisons): `delete_ids`, `employee/archive-all` (label "archive"), `restore_ids` (label "restore", PUT-spoofed).
- Response: `res.data.message` (toast.success). Then emits `reload` and pushes `route.query.page = 1`.
- Error: `t(err.response.data.message)` — backend message is passed through i18n `t()` (works as passthrough if no key matches).

#### B.1.5 `src/components/global/MultiSelect.vue`
- **No HTTP.** Confirmation modal for "print"; emits `print`. Props `message`, `btnName`.

#### B.1.6 `src/components/global/NormalDelete.vue`
- `NormalDelete.vue:50-51` | **DELETE** | `props.url` verbatim | global axios
- Body: none. Response: `res.data.messages` (plural only!) toast.success. Error: `t(err.response.data.message)` toast.error. Emits `remove`.
- (Not used inside components/layouts; pages may use it.)

#### B.1.7 `src/components/inputs/GlobalSwitcher.vue` (global `GlobalSwitcher`)
- `GlobalSwitcher.vue:86-87` | **POST** | either `props.url` or `` `is_active/${props.id}` `` | global axios
- Mode 1 (`url` prop given): FormData **only** `_method` = `props.method` (default `"PATCH"`). No status value is sent — backend must toggle.
- Mode 2 (no `url`): URL `is_active/{id}`; FormData `model` = `props.model`, `is_active` = `+(!modalValue)` → `"1"`/`"0"`, `_method=PUT`.
- Response: **not read** (success toast is client-side `t("Edited successfully")`); emits `update:modalValue` (flipped locally) and `refresh`.
- Error: `err.response.data.message ?? err.response.data.messages` (toast.error).
- Pitfall: cards pass `:url="activate"`; when `activate` is undefined, it falls back to `is_active/{id}` with `model` = `undefined` → FormData field `model="undefined"`.

#### B.1.8 `src/components/inputs/Switcher.vue` (`switcher`)
- `Switcher.vue:73` | **POST** (PUT-spoofed) | `props.url` | global axios
- FormData: `_method=PUT`; `[props.name]` = `+(!modalValue)` → `"1"`/`"0"`; if `name == "is_ban"` and new status truthy also `ban_reason` (textarea; UI shows textarea when `name=='is_ban' && modalValue==false`).
- Response: `res.data.message` toast.success. **No catch** (errors unhandled). Emits `update:modalValue`.

#### B.1.9 `src/components/inputs/BaseSelect.vue` (global `BaseSelect` / `base-select`)
- `BaseSelect.vue:191-195` | **GET** | `props.url` with `baseURL: props.baseUrl ?? axios.defaults.baseURL` | global axios (baseURL overridable)
  - Skipped when `props.options` given (uses options directly) or when list already loaded. Re-fetched when `url` prop changes (clears list). Also fetched when `itemValue` changes while list empty.
  - No query params.
  - Response read: `res.data.data` (array). Each element mapped to `{...el, label: el[optionLabel] ?? el.name ?? el.label, name: el.name ?? el.label ?? el.full_name ?? el[locale].label ?? el[locale].name}` (locale = `en`/`ar`; **throws if all of name/label/full_name are null and `el[locale]` is missing**). Uses `el.id` for matching (`==` loose compare against itemValue → numeric strings OK).
  - Multiple mode (PrimeVue MultiSelect without `optionValue`): v-model holds **full objects**; preselection compares `el.id == sub` for each id in `itemValue` array; field value set to array of objects. Single mode (Dropdown `optionValue="id"`): v-model holds id.
  - Filter fields client-side: `name`, `email`, `question`.
  - Error: swallowed.
- `BaseSelect.vue:238` | **POST** | `` `${props.deleteUrl}` `` | global axios — **JSON** body `{ user_id: props.user, category_id: itemToDelete.id }` (delete an option, e.g. unlink category from user). Response not read (toast "success"); error toast "error" (literal strings).
- Emits `update:itemValue` (id or objects), `update:item` (matched object), `change`.

#### B.1.10 `src/components/inputs/Select.vue`, `NoramlSelect.vue`, `BaseSelect copy.vue`, `BaseChoices.vue`, `SelectItems.vue`
- **No HTTP** — all options come from props. Select.vue tracks a list of selected objects (`item.image || item.avatar`, `item.name || item.full_name`), special-cases `name == "availabilities"` (dedupe by `name`+`type`). NoramlSelect emits the selected object (`change`). `BaseSelect copy.vue` = legacy chip multiselect (options prop). BaseChoices displays `option.name`, `option.price`, `option.size` ("gm") and emits `option.name`. SelectItems is a 4-line stub.

#### B.1.11 `src/components/inputs/AvailabilitySelect.vue`
- No direct axios; uses `<Deleter url="delete_availability" :id="item.availability_id" :modal-type="modalName" icon="fas fa-times">` (line 18) for already-saved items → **POST `delete_availability`** FormData `id={availability_id}`, `model={modalName}`; on success removes the chip.
- Items are matched by `id` + `name` + `type` (strict `===`), so `id` type must be consistent between options and saved values.

#### B.1.12 `src/components/inputs/BaseFile.vue` (single upload)
- `BaseFile.vue:181-193` | **POST** | url = `props.attachment` (default **`"attachments"`**), baseURL = `props.baseUrl` ?? **`import.meta.env.VITE_GENERAL_URL + "/general"`** → default `{host}/api/general/attachments` | global axios instance with overridden baseURL (still sends Bearer `token_ewan` + Accept-language)
- Body: **FormData** `file` (binary), `model` = `props.modalName.trim()`, `attachment_type` = `props.modalType`. Upload progress + cancel token.
- Skipped entirely when `props.returnFile` truthy (then the raw `File` is set as field value and the page uploads it).
- Response read: `res.data.data` → emitted as `update:image` and set as the vee-validate field value (pages then submit this value — likely an attachment id/path/name; shape opaque here). Preview uses a local `blob:` URL, not the response.
- Error: `err.response?.data.message || t("STATUS.uploadCanceled")`.
- `itemValue` (preview) expected to be a full image URL string.

#### B.1.13 `src/components/inputs/BaseFileMulti.vue` (multi upload)
- `BaseFileMulti.vue:188-201` | **POST** | `"multi-attachments"`, baseURL = `props.baseUrl` ?? **`VITE_GENERAL_URL + "/general"`** → `{host}/api/general/multi-attachments` | global axios
- Body: **FormData** per file `data[{i}][attachment_type]` = modalType, `data[{i}][file]` = File, `data[{i}][model]` = modalName (not trimmed).
- Response: `res.data.data` (array expected; spliced by index on remove) → `update:image` + field value.
- Existing images (`itemValue` array) render `image.media || image`; if `deleteUrl` prop and `image.id`: `<Deleter method="delete" :url="deleteUrl + '/' + image.id" :id="image.id">` → **DELETE `{deleteUrl}/{image.id}`** with FormData `id`.
- `accept` containing `video` renders `<video>`.
- Error: `err.response?.data.message || t("STATUS.uploadCanceled")`.

#### B.1.14 `src/components/inputs/BaseCheckbox.vue`
- `BaseCheckbox.vue:194-197` | **GET** | `` `${props.secondUrl}${id}` `` (id = `props.item.id`, concatenated with no separator; caller supplies trailing `/`) | global axios
- Query: `product_id = route.params.id` only when `route.path` includes `"menu-items"` and param exists (URLSearchParams).
- Not called when `secondProducts` is true (uses `subOptions` prop).
- Response: `res.data.data[]` → `id`, `name`, `image`.

#### B.1.15 `src/components/inputs/BasePhone.vue`
- `BasePhone.vue:117-120` | **GET** | `props.url` (only if provided) | global axios
- Response: `res.data.data[]` (countries) → `id`, `phone_code`. Default selection = `props.phone_code` (object) or first item. The vee field `phoneCode` (or `props.phoneCode` name) is set to the **whole country object**.

#### B.1.16 `src/components/inputs/BaseTreeSelect.vue`
- `BaseTreeSelect.vue:89-91` | **GET** | `props.url`, baseURL `props.baseUrl || axios.defaults.baseURL` | global axios (skipped if `options` prop)
- Response: `res.data.data[]` recursive → `key: item.id`, `label: item[optionLabel] (default "label") || item.name || item.label`, `children: item.children` (recursive).
- Value: single → key; multiple → PrimeVue selection object `{ "<id>": true, ... }` (code reads `Object.keys(itemValue)[0]`). Node lookup uses strict `===` on key, so id type (number vs string) matters.
- Error: console only.

#### B.1.17 `src/components/filters/BaseSelect.vue` (filter dropdown used by BaseFilter)
- `filters/BaseSelect.vue:82-85` | **GET** | `props.item.url` | global axios (skipped if `item.options`)
- Fired on mount and on dropdown `before-show` (once).
- Response: `res.data.data[]` mapped `{...item, label: item.full_name ?? item[optionLabel] ?? item.name ?? item.label ?? item[locale].label, name: item.name ?? item.label ?? item.full_name ?? item[locale].label}`; prepends `{id:"", name: t("STATUS.All")}`. Matches `el.id == itemValue` (loose).
- Emits `update:itemValue` (id, or array of objects in multiple mode) + `change` → BaseFilter pushes it into `route.query`.

#### B.1.18 `src/components/filters/BaseFilter.vue` (`base-filter`) — no HTTP itself; writes the query string pages read
- Keyword input bound to `form[keywordQuery]` (prop `keywordQuery`, default **`keyword`**), read back from `route.query[keywordQuery]`.
- `setFilter()` → `router.push({query: {...route.query, page: 1, page_num: 1, ...obj}})`, where for each input `name`:
  - array value (multiselect) non-empty → `JSON.stringify(value.map(el => el.id))` e.g. `category=[1,2]`;
  - key `date` → `JSON.stringify(value)`;
  - otherwise the raw value (incl. empty string `""`).
- `setDateFilter(e, name)` → `query[name] = e` (string `yyyy-MM-dd` from filters/BaseDate), plus `page=1`, `page_num=1`.
- On mount: values parsed back from route.query with `JSON.parse` when they parse to an object/array.
- Input descriptor fields consumed: `name`, `type` (`select` | `date` | other=text), `label`, `placeholder` (i18n `LABELS.{placeholder}`), `url`, `options`, `multiple`, `filter` (initial value), `icon`, `canSearch`, `maxDate`.
- Button: `btnName` shown when `canStore` (default true) → emits `action`.

#### B.1.19 `src/components/filters/BaseSideFilter.vue` — no HTTP; writes query
- `setFilter()` → `query = {...route.query, page: 1, ...obj}` with arrays → `JSON.stringify(value)` (raw values, NOT mapped to ids — checkbox values are already ids), `date` key JSON-stringified, others raw. **Does not set `page_num`** (BaseFilter does).
- `clearAll()` → `query = { page: 1 }` (drops every other param).
- Types: `select` / `tree` (checkbox/radio lists over `item.options[]` using `option.id`, `option.name`; tree via element-plus `ElTreeV2` with props `{value:"value", label:"name", children:"children"}` → checked keys array), `dropdown` (inputs/BaseSelect with options), `date` (inputs/BaseDate → `yyyy-MM-dd`), `time` (inputs/BaseDate timePicker, 12h `hh:mm aa`).
- Special key `availabilities_tree` restores default checked keys.

#### B.1.20 `src/components/global/BasePagination.vue` — no HTTP
- Prop `item` = paginator/meta object; reads **`item.last_page`** (renders only if `> 1`). Writes `route.query.page` (number). Reads `+route.query.page`.

#### B.1.21 `src/components/filters/BaseDate.vue`, `inputs/BaseDate.vue`, `inputs/SelectDateTime.vue` — no HTTP; date formats emitted
- filters/BaseDate: VueDatePicker `model-type="yyyy-MM-dd"`; emits `date.value` i.e. **`yyyy-MM-dd`** (clear → `""`).
- inputs/BaseDate: emits **`yyyy-MM-dd`**, or **`yyyy-MM-dd HH:mm`** (24h, `getHours()`) when `enableTimePicker`; when `timePicker` emits the picker value with model-type `HH:mm` (is24) or `hh:mm aa` (12h with am/pm). Display format `yyyy/M/d`. Clearing sets `""` → `new Date("")` → emits `"NaN-NaN-NaN"` (bug).
- SelectDateTime: emits `{ date: "yyyy-MM-dd", time: Date.toLocaleTimeString() }` — **time format is browser-locale dependent** (e.g. `3:05:00 PM` or `15:05:00`). Reads `cart.order_date`, `cart.order_time` for preset.

### B.2 Other direct call sites (components)

| # | file:line | METHOD | URL (as written) → resolved | client | payload | response read | error |
|---|---|---|---|---|---|---|---|
| 1 | cards/NotificationsCard.vue:42 | GET | `` `/notifications/${item.value.id}` `` → `{host}/api/dashboard/notifications/{id}` (marks as read) | global axios | — | `res.data.data` replaces the notification object; then `appStore.unreadNotification -= 1` | none |
| 2 | deals/DealsCard.vue:145 | POST | `` `deals/${id}/update-status` `` | global axios | **FormData** `status="refused"`, `notes`=reject_reason | `res.data.data.status` | `err.response.data.message` via `toast.error` — **`toast` is NOT imported → ReferenceError** |
| 3 | deals/DealsCard.vue:162 | POST | `` `deals/${id}/update-status` `` | global axios | **JSON** `{status:"accepted"}` | `res.data.data.status` | `err.response.data.message` in notify modal (3s) |
| 4 | deals/DealsProductCard.vue:78 | POST | `"delete_product_deal/" + id` | `useNuxtApp().$axios` (**Nuxt leftover — dead/broken in Vite app**) | none | `res.data.message` | `e.response.data.message` |
| 5 | order/OrderTable.vue:236 | POST (PUT-spoofed) | `` `order/${id}/change_status` `` (singular `order`) | global axios | **FormData** `status="admin_rejected"`, `_method=PUT`, `rejected_reason` | `res.data.message`, `res.data.data.status` | `err.response.data.message` toast |
| 6 | order/OrderTable.vue:259 | **PUT** (real) | `` `order/${id}/change_status` `` | global axios | **JSON** `{status:"admin_accept"}` | `res.data.message`, `res.data.data.status` | `err.response.data.message` notify modal |
| 7 | products/ProductsList.vue:230 | POST | `` `/verification/products/${id}/verify` `` → `{host}/api/v2/dashboard/verification/products/{id}/verify` | **apiV2** | none | `res.data.message` | **error swallowed: shows SUCCESS toast** `MESSAGES.ProductVerifiedSuccessfully`; always refetches |
| 8 | products/ProductsList.vue:242 | POST | `` `/verification/products/${id}/reject` `` (v2) | **apiV2** | JSON `{rejection_reason}` | `res.data.message` | **error swallowed: success toast** `MESSAGES.ProductRejectedSuccessfully` (fallback Arabic literal) |
| 9 | products/ProductsList.vue:297 | GET | `"products"` → `{host}/api/v2/dashboard/products` | **apiV2** | query (URLSearchParams): `keyword`=route.query.keyword\|\|"", `category_id`=route.query.category\|\|"", `provider_id`=route.query.provider\|\|"", `verification_status`=prop statusFilter \|\| route.query.status (only if non-empty), `page`=+route.query.page\|\|1, `sort=created_at`, `order=desc` | `res.data.data[]`, `res.data.meta` (→ BasePagination `last_page`) | swallowed |
| 10 | Map1.vue:72 | GET (fetch) | `https://maps.googleapis.com/maps/api/geocode/json?latlng={lat},{lng}&key=<HARDCODED KEY REDACTED>` | `fetch` (external) | — | `res.results[0].formatted_address`, fallback `res.plus_code.compound_code` | none |
| 11 | layouts/default/ProfileMenu.vue:75-79 | POST | `"logout"` with explicit `baseURL: import.meta.env.VITE_BASE_URL` → `{host}/api/dashboard/logout` | global axios | none | `res.data.message` (toast after 400ms) then `appAuth.logout()` | if `err.response?.status == 401` → `appAuth.logout()`; other errors ignored |

ProductsList rows read: `item.media[0]?.image` (**`media` must be an array** or render crashes), `name`, `id`, `desc`, `main_category?.name`, `sub_category?.name`, `quantity`, `minimum_stock_notification` (numeric compare `>`), `provider.id/avatar/full_name`, `price.toFixed(2)` and `price_after.toFixed(2)` (**must be JSON numbers, not strings**), `code`, `percentage`, `is_active` (truthy), `ordering`, `verification_status` (`pending` | `verified` | `rejected`, else `$t('STATUS.'+value)`). Row delete: `<Deleter :url="`products/${item.id}`" :id method="DELETE">` → **DELETE `{host}/api/dashboard/products/{id}` (v1 via global axios, not v2!)** with FormData `id`. Filters (BaseFilter inputs): `category` → GET `get_all_category`, `provider` → GET `providers_without_pagination` (both global axios v1, `res.data.data[]`).

### B.3 Store-action triggers (HTTP lives in stores)
| file:line | action | when |
|---|---|---|
| layouts/default/Default.vue:42 | `appAuth.getProfile()` (GET profile) | layout mount |
| layouts/default/Default.vue:48 | `appStore.getNotifications()` | watch `appAuth.userData.id` changes (immediate) |
| layouts/default/Navbar.vue:14 | `appStore.getNotifications()` | bell button click (opens NotificationMenu) |
| menus/NotificationMenu.vue:81 | `appStore.getNotifications("next")` | infinite scroll reaching bottom (guarded by `notificationsLoading`) |
| layouts/default/ProfileMenu.vue:83/88 | `appAuth.logout()` | after POST logout (local, presumably clears token/redirects) |
| menus/SideMenu.vue:37 | reads `posStore.getPosStore` (`image`, `name`) | getter only, no call |

### B.4 COMMENTED-OUT calls (not live)
- layouts/default/Navbar.vue:55-64 — COMMENTED `axios.post("update_lang", { locale: locale.value })` then set cookie + reload.
- layouts/default/Sidebar.vue:420-424 — COMMENTED `axios.get("un-read-messages-count")` → `res.data.data.un_read_replies` → `appStore.unreadMessages`.
- layouts/default/Default.vue:28,36-37,59-71 — COMMENTED socket.io (see D).
- Cards: COMMENTED `<global-switcher :url="`categories/${item.id}/toggle-latest-category`">` (Category.vue:88-93, FeaturesCard.vue:106-111) and several COMMENTED `:url="activate"` switchers (BlogCard, CategoryCard, EventCard, ServicesCard, StructureCard, SliderCard, CancelDetailsCard, Category.vue, FeaturesCard).

### B.5 Indirect call sites created by components inside this scope (exact props)
| file:line | component | resulting HTTP |
|---|---|---|
| cards/Faq.vue:13-14 | action-menu `name="faq"` `:restore=true` (trashed) | none directly; emits restore → Restore below |
| cards/Faq.vue:16 | Restore `` :url="`faq/restore/${item.id}`" `` | POST `faq/restore/{id}` FormData `_method=PUT` |
| cards/Faq.vue:23 | action-menu `name="faq"` `:archive=true` | **DELETE `faq/{id}`** |
| cards/Faq.vue:43 | global-switcher `:id` `model="faqs"` (no url) | POST `is_active/{id}` FormData `model=faqs`, `is_active=1/0`, `_method=PUT` |
| cards/Faq.vue reads | `item[$i18n.locale].question` (nested locale object `{en:{question},ar:{question}}`), `item.deleted_at`, `item.is_active` | |
| packages/PackageCard.vue:9 | switcher `url="test"` (placeholder!) | POST `test` FormData `_method=PUT`, `undefined=1/0` (name prop not passed) — broken |
| packages/PackageCard.vue:11 | Restore `` `package/restore/${item.id}` `` | POST `package/restore/{id}` `_method=PUT` |
| packages/PackageCard.vue:12 | Deleter `` `package/force-delete/${item.id}` `` (no method, no id prop) | **POST** `package/force-delete/{id}` with empty FormData |
| packages/PackageCard.vue:14 | action-menu `name="package"` | DELETE `package/{id}` |
| cards/zones/ZonesCard.vue:13 | global-switcher `` :url="`features/${item.id}/toggle-active-item`" `` | POST `features/{id}/toggle-active-item` FormData `_method=PATCH` |
| cards/zones/ZonesCard.vue:15 | action-menu `:name="url"` | DELETE `{url}/{id}` |
| cards/NotificationsCard.vue:12 | Deleter `` `notifications/${item.id}` `` `method="delete"` | DELETE `notifications/{id}` FormData `id` |
| inputs/AvailabilitySelect.vue:18 | Deleter `url="delete_availability"` `:id=item.availability_id` `:modal-type=modalName` | POST `delete_availability` FormData `id`, `model` |
| inputs/BaseFileMulti.vue:65 | Deleter `method="delete"` `` :url="deleteUrl + '/' + image.id" `` | DELETE `{deleteUrl}/{id}` FormData `id` |
| products/ProductsList.vue:88 | Deleter `` `products/${item.id}` `` `method="DELETE"` | DELETE `products/{id}` (v1) |
| products/ProductsList.vue:6 | base-filter inputs `get_all_category`, `providers_without_pagination` | GET each (via filters/BaseSelect) |
| products/ProductsList.vue:118 | base-pagination `:item="paginator"` (= `res.data.meta`) | — |
| email/CreateMessage.vue:25 | base-select `:item="item"` only (no `url`/`options` props; `item.url="dashboard/all_country"` is ignored by inputs/BaseSelect) | **GET with `url` undefined → request to baseURL root `{host}/api/dashboard`** (broken/dead component) |
| Pass-through cards (name/url/activate come from the page): BlogCard, BrandCard, CancelDetailsCard, Category.vue, CategoryCard, ColorsCard, DetailsCard, EventCard, FeaturesCard, ServicesCard, ShippingCard, SliderCard, StoryCard, StructureCard, TermsCard (`:name="name"`), ThemeCard | action-menu `:name="url"` → DELETE `{url}/{item.id}`; global-switcher `:url="activate"` → POST `{activate}` `_method=PATCH` (or `is_active/{id}` with `model=undefined` if `activate` missing) | page agent must resolve `url`/`activate` |

---

#### C. Per screen / component

### Layouts
- **layouts/default/Default.vue** — app shell (sidebar + navbar + router-view + footer "Ewan @{year}"). Calls `appAuth.getProfile()` on mount; `appStore.getNotifications()` whenever `appAuth.userData.id` changes. No permission checks.
- **layouts/default/Navbar.vue** — hamburger toggles `appStore.sidebar`; ProfileMenu (if `appAuth.getUserData`); bell shows `appStore.unreadNotification` (number, `> 0`) / spinner while `appStore.notificationsLoading`, click → `getNotifications()` + open NotificationMenu; language button → cookie `SAAS_DASHBOARD_LANG` = opposite of current (`ar`↔`en`) then `window.location.reload()`. Label `$t('locale.'+locale)`.
- **layouts/default/ProfileMenu.vue** — shows `profile.image ?? profile.avatar`, `profile.full_name`, `profile.email`; "View Profile" → `/profile`; Logout → POST `logout` (B.2 #11).
- **layouts/default/Sidebar.vue** — permission-gated menu (see table below). Badge for `support-tickets` path uses `appStore.unreadMessages` (no live source — the fetch is commented). Responsive: `< 992px` collapses.
- **layouts/auth/Auth.vue** + **layouts/auth/Navbar.vue** — login shell; language toggle same cookie logic `SAAS_DASHBOARD_LANG`.

#### Sidebar menu items (Sidebar.vue:98-385). Only `main.permission` is evaluated in the template (`v-if="main.permission"`); **child `permission` values are computed but never checked**. `checkRootPermission([...])` is evaluated once at setup (non-reactive).
| # | title (i18n) | route `/path` | icon | active match | permission call |
|---|---|---|---|---|---|
| 1 | LABELS.sliders | /sliders | slideshow | `sliders` | `checkRootPermission(["sliders"])` |
| 2 | LABELS.Categories | /categories | category | `categories` | `checkRootPermission(["categories"])` |
| 3 | LABELS.Users | /users | users-group | `users` | `checkRootPermission(["clients"])` |
| 4 | LABELS.Providers | /providers | user-bolt | `providers` | `checkRootPermission(["providers"])` |
| 5 | LABELS.Products (dropdown) | (parent `products`) | shopping-cart | `products` | `checkRootPermission(["products"])` |
| 5a | LABELS.Verifyproducts | /products/accepted | SharpVerifiedUser | `products/accepted` | `checkRootPermission(["products"])` (unchecked) |
| 5b | LABELS.Pendingproducts | /products/pending | SharpPendingActions | `products/pending` | `checkRootPermission(["products"])` (unchecked) |
| 5c | LABELS.Rejectedproducts | /products/rejected | BaselineDoNotTouch | `products/rejected` | `checkRootPermission(["products"])` (unchecked) |
| 6 | LABELS.Orders | /orders | truck-delivery | `/orders` | `checkRootPermission(["orders"])` |
| 7 | LABELS.ReturnedOrders | /returned-orders | truck-return | `returned-orders` | `checkRootPermission(["returned-orders"])` |
| 8 | LABELS.Sizes | /sizes | ruler-measure-2 | `sizes` | `checkRootPermission(["sizes"])` |
| 9 | LABELS.Colors | /colors | palette | `colors` | `checkRootPermission(["colors"])` |
| 10 | LABELS.Rates | /rates | message-star | `rates` | `checkRootPermission(["rates"])` |
| 11 | LABELS.Withdrawals | /withdrawals | basket-minus | `withdrawals` | `checkRootPermission(["withdrawals"])` |
| 12 | LABELS.Coupons | /coupons | rosette-discount | `coupons` | `checkRootPermission(["coupons"])` |
| 13 | LABELS.Notifications | /notifications | bell | `notifications` | `checkRootPermission(["notifications"])` |
| 14 | LABELS.Cancellation reasons | /cancel-reasons | presentation-off | `cancel-reasons` | `checkRootPermission(["cancel-reasons"])` |
| 15 | LABELS.settings | /scope-settings | settings-bolt | `scope-settings` | `checkRootPermission(["settings"])` |
| 16 | LABELS.permissionLabels (section label LABELS.permissions) | /permission-labels | folder-pause | `permission-labels` | `checkRootPermission(["permission-labels"])` |
| 17 | LABELS.permissionCategories | /permission-categories | folder-pause | `permission-categories` | `checkRootPermission(["permission-categories"])` |
| 18 | LABELS.permissions | /permissions | folder-pause | `permissions` | `checkRootPermission(["permissions"])` |
| 19 | LABELS.Admins | /admins | user-shield | `admins` | `checkRootPermission(["admins"])` |
| 20 | LABELS.Roles | /roles | user-shield | `roles` | `checkRootPermission(["roles"])` |
COMMENTED items: home (`/`, active `home-page`), Wallet dropdown (`wallet/transactions` `checkRootPermission(["transactions","charge","Withdrawals"])`, children `checkRootPermission(["transactions"])`, `["charge"]`, `["Withdrawals"]`), Charge `wallet/charge-form` and Withdrawals `wallet/withdrawals-form` (`checkRootPermission(["wallet"])`), Features `/features` (`["features"]`).
Note the permission root keys the backend must emit for the logged-in admin: `sliders, categories, clients, providers, products, orders, returned-orders, sizes, colors, rates, withdrawals, coupons, notifications, cancel-reasons, settings, permission-labels, permission-categories, permissions, admins, roles`.

### Permission checks in components (exact args)
- cards/CancelDetailsCard.vue:17-18 — `checkPermission(permissionKey, 'update')`, `checkPermission(permissionKey, 'destroy')` (permissionKey prop from page).
- cards/ColorsCard.vue:17-18, 49 — same two + `!checkPermission(permissionKey, 'update')` disables switcher.
- cards/DetailsCard.vue:17-18, 54 — same as ColorsCard.
- cards/Categories/Category.vue:9-10 — `checkPermission('categories','update')`, `checkPermission('categories','destroy')` (+ commented ones).
- cards/FeaturesCard.vue:9-10 — `checkPermission('categories','update')`, `checkPermission('categories','destroy')` (note: features use the **categories** permission).
- cards/SliderCard.vue:11-12 — `checkPermission('sliders','update')`, `checkPermission('sliders','destroy')`.
- layouts/default/Sidebar.vue — `checkRootPermission` as tabled. (`settings`, `checkPermission` imported but unused.)

### Components (business function, calls, data shapes)
- **menus/ActionMenu, global/Deleter, Restore, MultiArchive, MultiSelect, NormalDelete, inputs/GlobalSwitcher, Switcher, BaseSelect, BaseTreeSelect, BaseCheckbox, BasePhone, BaseFile, BaseFileMulti, AvailabilitySelect, filters/*, BasePagination** — see B.1.
- **menus/NotificationMenu.vue** — slide-over list of `appStore.notifications[]`; per item path: `notify_type=='order'` → `/orders/show/{notify_id}`, `'withdrawal'` → `/withdrawals/show/{notify_id}`; delete removes from store array; infinite scroll → `getNotifications("next")`.
- **cards/NotificationsCard.vue** — notification row: reads `is_readed` (bool; unread highlight), `title`, `body`, `id`, `created_time` (preformatted string). Click: if unread GET `/notifications/{id}` (B.2 #1) then routes by: `key=="deal"`→`/deals/{key_id}`; `notify_type=="order"`→`/orders/show/{notify_id}`; `key=="notify_type"`→`/withdrawals/show/{notify_id}`; `key=="user"`→`/retailers/show/{key_id}`; `key=="product"`→`/products/show/{key_id}`; `key=="provider"`→`/providers/show/{key_id}`. Delete via Deleter (B.5).
- **menus/SideMenu.vue** — POS store header (`posStore.getPosStore.image/name`), online/offline indicator. **menus/Menu.vue** — generic slide-over, no data.
- **order/OrderTable.vue** — orders table (home "New Orders" & orders pages). Row fields: `id`, `client?.full_name`, `created_at` (parsed with `new Date()` → must be ISO/parseable), `order_type` (`$t('order_type.'+v)`), `shipping_company?.name`, `pay_type` (`$t('LABELS.'+v)`; `'cash'` gates actions), `status` (`$t('STATUS.'+v)`, `getStatusColor`; `'pending'` gates accept/reject), `total` (**number**, `.toFixed(2)`), link `/orders/show/{id}`. Accept/Reject calls B.2 #5/#6. Reads `$route.query.keyword`/`status` for empty-state text.
- **order/Recept.vue** — printable invoice (html2canvas + jsPDF, no HTTP). Reads `invoice.id`, `invoice.pay_type`, `invoice.provider.full_name/phone_code/phone`, `invoice.items[].id/quantity/total_price/product_detail.name/product_detail.price`, `invoice.price_details.total_price/currency/app_price/app_percentage/total_item_price_before_discount/total_item_price_after_discount/shipping_price/vat_percentage/vat_price/discount_value`. Link `/pos/orders/{id}`.
- **products/ProductsList.vue** — product list by verification status (used by /products/accepted|pending|rejected via `statusFilter` prop = `verified`/`pending`/`rejected`): list (v2), verify/reject (v2), delete (v1), filters. Add button → `/products/form`; edit `/products/form/{id}`; show `/products/show/{id}`.
- **deals/DealsCard.vue** — deal card: `deal.id`, `products_count`, `created_at`, `first_product.main_image/name`, `sub_total`, `sub_categories[].id/name`, `offers_count`, `status` (`pending|refused|accepted`). Accept/refuse via B.2 #2/#3.
- **deals/DealsDetails.vue** — `serial_number`, `created_at` (Date-parsed), `offers_count`, `total`, `user.facility_type.name`, `user.full_name`, `user.email`, `user.created_at`, `address.address/lat/lng`, `sub_total`, `shipping_type`, `date`, `shipping_price`, `notes`. Google Maps directions link (browser geolocation).
- **deals/DealsOffers(Card).vue** — `deal.offers[]`: `id`, `sub_total`, `order_id` (awarded), `date`, `user.full_name`, `pay_type` (`'card'` vs other), `is_available_all`. Links `/orders/{order_id}` or `/deals/{route.params.id}/offers/{offer.id}`.
- **deals/DealsProducts.vue** — `deal.products[]`: `name`, `main_category.name`, `sub_category.name`, `price`, `quantity`, images via CartImagesSwiper (`product.images[].media`, `product.main_image`). Imports `@/components/CartImagesSwiper` without extension.
- **deals/DealsProductCard.vue** — Nuxt leftover (dead).
- **home/MostProducts.vue** — `products[]`: `id`, `main_image`, `name`, `main_category?.name`, `sub_category?.name`, `price`, `quantity` vs `minimum_stock_notification`. **home/Products.vue** / **home/Stories.vue** — rows: `id`, `product.main_image/name/main_category.name/sub_category.name`, `provider.full_name`, `provider.facility_type.name`, `quantity`, `price`, `discount`; both link to `/stories/show/{id}`. **home/Orders.vue** — wraps OrderTable.
- **cards/*** (display-only + action-menu/switcher): fields read — BlogCard/ServicesCard: `image?.media`, `[locale].title`, `[locale].desc`; EventCard: `main_image?.media`, `[locale].title/desc`; StructureCard: `[locale].name`, `parent[locale].name`; BrandCard: `image`, `name`, `is_active`, `created_at`, `categories[].name` (**`categories` must be an array**); Category.vue/CategoryCard: `label`, `desc`, `tag`, `image`, `parent.label`, `count_of_children`, `ordering`, `count_of_products`, `is_active`, `created_at` (link route name `sub-categories` param id); FeaturesCard/DetailsCard: `name`, `categories[].label`, `ordering`, `is_active`, `created_at`; CancelDetailsCard: `name`, `type`, `category.label`, `created_at`; ColorsCard: `name`, `ordering`, `hex`, `is_active`, `created_at`; SliderCard: `name`, `image`, `type`, `ordering`, `created_at`; ShippingCard/StoryCard/ThemeCard: `name`, `image`, `is_active`, `created_at`; TermsCard: `title`, `image`, `ordering`, `created_at`; ZonesCard: `name`, `is_active`, `city.name`, `district.name`, `postal_code`; Faq: `[locale].question`; PackageCard: `name`, `monthly_price`, `yearly_price`, `is_active`. `created_at` is displayed raw → backend must send a preformatted display string.
- **customers/*, reports/*, charts/*, marketing-reports/card, messages/MessageCard, notifications/NotificationCard, email/EmailCard, cards/items, StateCard, StaticsCard (`data.title`, `data.count` via `$n`), SettingCard, SmallDetailsCard** — display only, no HTTP. Charts/Bar reads `data[].title|name|time` and `parseFloat(avg|rate_avg|values)`; Doughnut takes a number percentage; Line/OrderRate are static dummy data. reports/TopGrossingItems references undefined `topSellingItems`/`Items` (broken).
- **Map.vue** — Google Maps picker; sets vee fields `location.lat`, `location.lng` (numbers, 7-decimals) and `areas` (array of `{lat,lng}` polygon points). Reads `props.location.lat/lng` (string or number, coerced with `+`), `props.area[]`.
- **Map1.vue** — same + reverse-geocodes via Google (B.2 #10); sets `locationAddress` field.
- **core/BaseForm.vue** — dynamic form renderer; no HTTP (passes `apiUrl`, `modalName`).
- **inputs/BaseInput, BaseInputColor, BasePassword, BaseQuantity (reads `item.price.price`, `item.price.currency`), Quill (HTML string; empty → null), BaseEditor (debug console logs, default content `<p>2333</p>`), BaseButton** — no HTTP.

---

#### D. Realtime / push / i18n / storage
- **Realtime:** none live. socket.io client is fully COMMENTED in layouts/default/Default.vue: `VITE_BASE_SOCKET_URL`; channels `sybolaays-notification:{userId}` (payload `value.title[locale]`, `value.body[locale]`, increments `appStore.unreadNotification`) and `un-read-messages:{userId}` (payload `value.un_read_replies` → `appStore.unreadMessages`). No pusher/Echo/firebase. **No `setInterval` polling** in scope. Notifications are pulled only on login/userData change, on bell click, and on scroll.
- **Cookies:** `SAAS_DASHBOARD_LANG` written (`"en"` / `"ar"`) in layouts/default/Navbar.vue:66-68 and layouts/auth/Navbar.vue:24-26, followed by full page reload (the locale bootstrap presumably reads it elsewhere).
- **localStorage/sessionStorage:** not touched directly in components/layouts (token handling lives in plugins/stores).
- **Geolocation:** Map.vue, Map1.vue, DealsDetails.vue use `navigator.geolocation`.
- **i18n oddities:** backend strings passed into `$t()` — `MultiArchive` `t(err.response.data.message)`, `NormalDelete` `t(err.response.data.message)`; status/enum values used as i18n keys: `STATUS.{order.status}`, `STATUS.{deal.status}`, `STATUS.{verification_status}`, `order_type.{order_type}`, `LABELS.{pay_type}` → backend enum spellings must stay identical (`pending`, `admin_accept`, `admin_rejected`, `refused`, `accepted`, `verified`, `rejected`, `cash`, `card`...). Multilingual objects read as `item[locale].field` (`en`/`ar` keys): Faq `question`, Blog/Services/Event `title`/`desc`, Structure `name`, and BaseSelect fallbacks `el[locale].label|name`.
- **Env vars used in scope:** `VITE_GENERAL_URL` (BaseFile, BaseFileMulti → `/general/attachments`, `/general/multi-attachments`), `VITE_BASE_URL` (ProfileMenu logout explicit baseURL), `VITE_BASE_SOCKET_URL` (commented). `apiV2` used only in products/ProductsList.vue.

---

#### E. Oddities / risks for the .NET rewrite
1. **Method spoofing everywhere:** `_method=PUT` (Restore, MultiArchive restore_ids, GlobalSwitcher no-url mode, Switcher, OrderTable reject) and `_method=PATCH` (GlobalSwitcher url mode, default) inside multipart POSTs. .NET must honor `_method` form field (Laravel semantics) or expose these routes as POST.
2. **DELETE with multipart body** (Deleter always sends FormData `id`/`model`), and Deleter **defaults to POST** when `method` is not passed (e.g. PackageCard force-delete, AvailabilitySelect `delete_availability`).
3. **ActionMenu "archive" = DELETE** `{name}/{id}` (archiveType unused). ActionMenu emits no `reload` though parents listen for it.
4. Response message key inconsistency: ActionMenu reads `messages ?? message`; Deleter `message ? message : messages`; NormalDelete reads **only `messages`**; GlobalSwitcher error `message ?? messages`. Backend should keep `message` and consider also emitting `messages` for NormalDelete success toasts.
5. GlobalSwitcher url-mode sends **no new value** (pure toggle endpoint); success toast ignores the response.
6. Cards with missing `activate` prop → POST `is_active/{id}` with `model="undefined"`.
7. **apiV2 vs global axios token mismatch:** ProductsList list/verify/reject go through `apiV2` (token `localStorage.token_ewan_admin`), but its delete Deleter and filter dropdowns go through global axios (token `token_ewan`) and v1 path `products/{id}`.
8. **ProductsList verify/reject swallow errors and show SUCCESS toasts** (`catch` → `toast.success`).
9. DealsCard reject path calls `toast.error` without importing `toast` → ReferenceError on failure. Same component sends FormData for refuse but JSON for accept to the same endpoint.
10. OrderTable: reject uses POST+`_method=PUT` FormData, accept uses real PUT JSON on the same `order/{id}/change_status` (singular `order`).
11. **filters/BaseSelect.vue:4** template contains an assignment `$i18n.locale = 'en'` (should be `==`) → whenever a filter input has `item.icon`, rendering forces the UI locale to `en`.
12. Typed-number assumptions: `total.toFixed(2)` (OrderTable), `price.toFixed(2)`/`price_after.toFixed(2)` (ProductsList), `highestValue.toFixed(1)` (Bar) — backend must send JSON numbers, not numeric strings. `item.media[0]` requires `media` array; `item.categories.length` (BrandCard) requires array.
13. `created_at` sometimes displayed raw (cards → expects preformatted string) and sometimes parsed with `new Date()` (OrderTable, DealsDetails → expects ISO/parseable). Contract must satisfy both per endpoint.
14. Inconsistent pagination query: BaseFilter pushes both `page` and `page_num`; BaseSideFilter only `page`. Array filters are JSON strings in the query (`category=[1,2]`), `date` filter JSON-stringified.
15. BaseFile default endpoint lives outside `/api/dashboard`: `{host}/api/general/attachments` and `/api/general/multi-attachments`; field names `file`, `model`, `attachment_type` and `data[i][file|model|attachment_type]`; response `data` is whatever the page later submits (opaque here).
16. BaseSelect (inputs) multiple mode stores full option objects in the form value (pages must map to ids); option label fallback `el[locale].label` throws if absent.
17. BaseSelect `deleteUrl` POST sends JSON `{user_id, category_id}` and shows literal "success"/"error" toasts.
18. NotificationsCard routing compares `item.key === "notify_type"` for withdrawals (looks like a bug; NotificationMenu uses `notify_type == 'withdrawal'`). Field spelled `is_readed`.
19. Dead/broken components: `deals/DealsProductCard.vue` (Nuxt APIs `useNuxtApp`, `useLocalePath`, `nuxt-icon`, `vue-toastification`, endpoint `delete_product_deal/{id}`), `email/CreateMessage.vue` (base-select without url → GET `{host}/api/dashboard` root; `item.url="dashboard/all_country"` unused), `reports/TopGrossingItems.vue` (undefined `Items`/`topSellingItems`), `inputs/SelectItems.vue` stub, `inputs/BaseSelect copy.vue` legacy duplicate (filename with space), `inputs/BaseEditor.vue` console.log debug + `<p>2333</p>`, PackageCard `switcher url="test"` + static "50 subscriptions (This is static value)", charts Line/OrderRate static data, `cards/items.vue` & `reports/Items.vue` hardcode currency `AED` while rest of UI uses `SAR`.
20. Restore.vue modal `v-if="true"` (always open once mounted).
21. inputs/BaseDate clearing emits `"NaN-NaN-NaN"`; SelectDateTime time uses `toLocaleTimeString()` (locale-dependent string sent to backend by caller).
22. **Hardcoded Google Maps API key** in `src/components/Map1.vue:69` (value redacted here) used for direct client-side geocoding.
23. Sidebar: child-item permissions never enforced; `support-tickets` badge references a route not in the menu; unread-messages fetch commented out so the badge never populates.
24. MostProducts.vue / home/Orders.vue template use `locale` — MostProducts never destructures it (undefined → always left arrow).
25. Typo-ish names kept by code: `NoramlSelect.vue`, `skelton/`, `Recept.vue`, element id `invice`, `requred` (misspelled prop option, silently ignored), event `desceaseQuantity`.

---

### Call-site count
- Live direct HTTP call sites in scope: **26** (ActionMenu 1, Deleter 1, Restore 1, MultiArchive 1, NormalDelete 1, inputs/BaseSelect 2, GlobalSwitcher 1, Switcher 1, BaseFile 1, BaseFileMulti 1, BaseCheckbox 1, BasePhone 1, BaseTreeSelect 1, filters/BaseSelect 1, NotificationsCard 1, DealsCard 2, DealsProductCard 1 [dead Nuxt], OrderTable 2, ProductsList 3 [apiV2], ProfileMenu logout 1, Map1 external fetch 1).
- Store-action triggers: **4** (getProfile, getNotifications x2, getNotifications("next")).
- Commented-out calls: **3** (update_lang, un-read-messages-count, socket.io).
- Indirect component-instantiated call sites with concrete URLs in scope: **17** (table B.5, excluding generic pass-through cards).

## Appendix B — source: `B-menu-setup.md`

### B — menu-setup (src/views/company/menu-setup/**) API-contract notes

Scope: 62 files, 12,277 lines, all read in full (identical Home.vue x9 and Show.vue x7 verified by md5 and read once each).
Client: EVERY call in this scope uses the global `axios` (base `{host}/api/dashboard`). NO use of apiV1/apiV2, no absolute URLs, no env vars, no permission helpers (checkPermission/checkGroup/... = 0 calls), no localStorage, no realtime. One store use: `useAppStore().getSettings` (menu-items/steps/Form.vue:622-624).

#### A. Files read (path relative to repo root; line count via wc -l)
| File | Lines |
|---|---|
| src/views/company/menu-setup/Home.vue | 6 |
| src/views/company/menu-setup/index.vue | 104 |
| src/views/company/menu-setup/food-icons/Home.vue | 9 |
| src/views/company/menu-setup/food-icons/Trashes.vue | 165 |
| src/views/company/menu-setup/food-icons/index.vue | 354 |
| src/views/company/menu-setup/item-discount/Form.vue | 321 |
| src/views/company/menu-setup/item-discount/Home.vue | 9 |
| src/views/company/menu-setup/item-discount/Show.vue | 50 |
| src/views/company/menu-setup/item-discount/Trashes.vue | 225 |
| src/views/company/menu-setup/item-discount/index.vue | 237 |
| src/views/company/menu-setup/item-discount/steps/Availability.vue | 114 |
| src/views/company/menu-setup/item-discount/steps/DiscountDetails.vue | 213 |
| src/views/company/menu-setup/item-discount/steps/FoodItems.vue | 101 |
| src/views/company/menu-setup/item-discount/steps/OrderTypes.vue | 137 |
| src/views/company/menu-setup/item-discount/steps/ScheduleDiscount.vue | 88 |
| src/views/company/menu-setup/item-modifiers/Form.vue | 241 |
| src/views/company/menu-setup/item-modifiers/Home.vue | 9 |
| src/views/company/menu-setup/item-modifiers/Show.vue | 50 |
| src/views/company/menu-setup/item-modifiers/Trashes.vue | 190 |
| src/views/company/menu-setup/item-modifiers/index.vue | 285 |
| src/views/company/menu-setup/item-modifiers/steps/Form.vue | 1001 |
| src/views/company/menu-setup/items/index.vue | 83 |
| src/views/company/menu-setup/menu-items/Form.vue | 374 |
| src/views/company/menu-setup/menu-items/Home.vue | 9 |
| src/views/company/menu-setup/menu-items/Show.vue | 50 |
| src/views/company/menu-setup/menu-items/Trashes.vue | 185 |
| src/views/company/menu-setup/menu-items/index.vue | 415 |
| src/views/company/menu-setup/menu-items/steps/Form.vue | 1596 |
| src/views/company/menu-setup/menu-items/steps/combo/ComboCard.vue | 47 |
| src/views/company/menu-setup/menu-items/steps/combo/Home.vue | 9 |
| src/views/company/menu-setup/menu-items/steps/combo/Trashes.vue | 197 |
| src/views/company/menu-setup/menu-items/steps/combo/index.vue | 280 |
| src/views/company/menu-setup/modifiers-group/Form.vue | 176 |
| src/views/company/menu-setup/modifiers-group/Home.vue | 9 |
| src/views/company/menu-setup/modifiers-group/Show.vue | 50 |
| src/views/company/menu-setup/modifiers-group/Trashes.vue | 156 |
| src/views/company/menu-setup/modifiers-group/index.vue | 234 |
| src/views/company/menu-setup/modifiers-group/steps/Form.vue | 268 |
| src/views/company/menu-setup/modifiers-sub-group/Form.vue | 180 |
| src/views/company/menu-setup/modifiers-sub-group/Home.vue | 9 |
| src/views/company/menu-setup/modifiers-sub-group/Show.vue | 50 |
| src/views/company/menu-setup/modifiers-sub-group/Trashes.vue | 211 |
| src/views/company/menu-setup/modifiers-sub-group/index.vue | 302 |
| src/views/company/menu-setup/modifiers-sub-group/steps/Form.vue | 305 |
| src/views/company/menu-setup/order-discounts/Form.vue | 294 |
| src/views/company/menu-setup/order-discounts/Home.vue | 9 |
| src/views/company/menu-setup/order-discounts/Show.vue | 50 |
| src/views/company/menu-setup/order-discounts/Trashes.vue | 226 |
| src/views/company/menu-setup/order-discounts/index.vue | 241 |
| src/views/company/menu-setup/order-discounts/steps/Availability.vue | 91 |
| src/views/company/menu-setup/order-discounts/steps/DiscountDetails.vue | 417 |
| src/views/company/menu-setup/order-discounts/steps/OrderTypes.vue | 268 |
| src/views/company/menu-setup/order-discounts/steps/ScheduleDiscount.vue | 88 |
| src/views/company/menu-setup/payment-methods/index.vue | 293 |
| src/views/company/menu-setup/surchargers/Form.vue | 144 |
| src/views/company/menu-setup/surchargers/Home.vue | 9 |
| src/views/company/menu-setup/surchargers/Show.vue | 50 |
| src/views/company/menu-setup/surchargers/Trashes.vue | 105 |
| src/views/company/menu-setup/surchargers/index.vue | 113 |
| src/views/company/menu-setup/surchargers/steps/Form.vue | 318 |
| src/views/company/menu-setup/tax-rates/Trashes.vue | 110 |
| src/views/company/menu-setup/tax-rates/index.vue | 347 |
| **Total (62 files)** | **12,277** |
No binary assets in this folder (images referenced from src/assets/**).

#### B0. Endpoint summary (direct call sites = 81, of which 2 are in dead combo/Trashes.vue)
All relative to `{host}/api/dashboard/`, global axios. "FD" = multipart FormData. Writes use POST + `_method=PUT` for update (never real PUT/PATCH/DELETE directly in this scope).

| Endpoint | Method | Used by |
|---|---|---|
| `food_icon` | GET (page) / POST FD | food-icons/index |
| `food_icon/{id}` | POST FD `_method=PUT` | food-icons/index |
| `food_icon/trashed` | GET (page) | food-icons/Trashes |
| `item_discount` | GET (keyword,is_active,amount_type,page) / POST FD | item-discount |
| `item_discount/{id}` | GET / POST FD PUT | item-discount/Form |
| `item_discount/trashed` | GET (keyword,is_active,amount_type,page) | item-discount/Trashes |
| `item_modifier` | GET (keyword,page) / POST FD | item-modifiers |
| `item_modifier/{id}` | GET / POST FD PUT | item-modifiers/Form |
| `item_modifier/trashed` | GET (page,keyword) | item-modifiers/Trashes |
| `item_modifier/excel-import` | POST FD `file` | item-modifiers/index |
| `item_modifier/excel-template`, `item_modifier/excel-export` | GET blob | item-modifiers/index |
| `product` | GET (URLSearchParams: keyword,type,page,is_active,category_id[i],category[i]) / POST FD | menu-items |
| `product/{id}` | GET / POST FD PUT | menu-items/Form |
| `product/trashed` | GET (page) | menu-items/Trashes |
| `product/excel-import` | POST FD `file` | menu-items/index |
| `product/excel-template`, `product/excel-export` | GET blob | menu-items/index |
| `modifier` | GET (page,keyword) / POST FD | modifiers-group |
| `modifier/{id}` | GET / POST FD PUT | modifiers-group/Form |
| `modifier/trashed` | GET (keyword,page) | modifiers-group/Trashes |
| `modifier/excel-import` / `-template` / `-export` | POST FD / GET blob / GET blob | modifiers-group/index |
| `modifier/{id}/sub_modifier` | GET | item-modifiers/steps/Form |
| `sub_modifier` | GET (keyword,page) / POST FD | modifiers-sub-group |
| `sub_modifier/{id}` | GET / POST FD PUT | modifiers-sub-group/Form |
| `sub_modifier/trashed` | GET (page,keyword) | modifiers-sub-group/Trashes |
| `sub_modifier/excel-import` / `-template` / `-export` | POST FD / GET blob x2 | modifiers-sub-group/index |
| `order_discount` | GET (keyword,is_active,amount_type,page) / POST FD | order-discounts |
| `order_discount/{id}` | GET / POST FD PUT | order-discounts/Form |
| `order_discount/trashed` | GET (keyword,is_active,amount_type,page) | order-discounts/Trashes |
| `payment_method` | GET | payment-methods |
| `payment_method/{id}` | POST FD PUT (also used for aggregator payment method ids) | payment-methods |
| `aggregator_payment_method` | GET | payment-methods |
| `surcharge` | GET (page) / POST FD | surchargers |
| `surcharge/{id}` | GET / POST FD PUT | surchargers/Form |
| `surcharge/trashed` | GET (keyword,page) | surchargers/Trashes |
| `tax_rate` | GET (page) / POST FD | tax-rates |
| `tax_rate/{id}` | POST FD PUT (no GET-by-id; edit hydrates from list row) | tax-rates/index |
| `tax_rate/trashed` | GET (page) | tax-rates/Trashes |
| `availabilities` | GET (no params) | item-discount/Availability, item-modifiers/steps/Form, menu-items/steps/Form, modifiers-group/steps/Form, modifiers-sub-group/steps/Form, order-discounts/Availability, payment-methods, surchargers/steps/Form, tax-rates/index (9 sites) |
| `all_category` | GET | item-discount/FoodItems, menu-items/index, menu-items/steps/Form, modifiers-group/steps/Form |
| `all_sub_category/{categoryId}` | GET | menu-items/index, menu-items/steps/Form |
| `all_modifier` | GET | modifiers-sub-group/steps/Form (+ indirect base-select in item-modifiers/steps/Form) |
| `item_lists` | GET (type=products, id?) | menu-items/steps/Form |
| `visibility` | GET (id, type=item_modifiers\|modifiers\|sub_modifiers) | item-modifiers, modifiers-group, modifiers-sub-group steps |
| `aggregators_visibility` | GET (id, type=item_modifiers\|modifiers\|sub_modifiers) | same three |
| `order_types` | GET (id, type=item_discounts\|surcharges) | item-discount/OrderTypes, surchargers/steps/Form |
| `order_type_aggregators` | GET (id, type=item_discounts\|surcharges) | same two |
| `pos_order_type` | GET (id, type=order_discounts) | order-discounts/OrderTypes |
| `online_order_type` | GET (id, type=order_discounts) | order-discounts/OrderTypes |
| `franchise_group/trashed`, `franchise_group[/{id}]` | GET / POST | DEAD menu-items/steps/combo/Trashes.vue |

### Indirect (via shared components) — exact props passed
| Component | Props (verbatim) | Where |
|---|---|---|
| action-menu | `name="food_icon"` (:edit :archive) / (`:restore`) | food-icons index/Trashes |
| action-menu | `name="item_discount"` (edit/archive; restore) | item-discount index/Trashes |
| action-menu | `name="item_modifier"` | item-modifiers index/Trashes |
| action-menu | `name="product"` | menu-items index/Trashes |
| action-menu | `name="product/combo"` `:edit :remove` | menu-items/steps/combo/ComboCard |
| action-menu | `name="sub_modifier"` | modifiers-sub-group index/Trashes |
| action-menu | `name="order_discount"` | order-discounts index/Trashes |
| Restore | `:url="food_icon/restore/${item.id}"`, `item_discount/restore/${id}`, `item_modifier/restore/${id}`, `product/restore/${id}`, `sub_modifier/restore/${id}`, `order_discount/restore/${id}` | respective Trashes |
| MultiArchive (archive) | `url="delete_ids"` + `model=` `item_discounts` / `item_modifiers` / `products` / `sub_modifiers` / `order_discounts`; `:items` = array of ids | index pages |
| MultiArchive (restore) | `url="restore_ids"` + same models | Trashes pages |
| global-switcher | `model=` `food_icons`, `item_discounts`, `item_modifiers`, `products`, `sub_modifiers`, `order_discounts`, `payment_methods` (x2 incl. aggregators); `:id`, `v-model:modalValue=item.is_active` | lists |
| Deleter | `url="delete_availability"` `:id=availability_id` + `modal-type=` `item_modifier_pricing` (x7), `product_prices` (x7), `combo_prices`, `payment_availability` (x2) | forms |
| AvailabilitySelect | `modal-name=` `discount_availability`, `modifier_availability`, `sub_mod_availability`, `order_availability`, `surcharge_availability`, `payment_availability`, `tax_rate_availability`; `name="availabilities"`; options from GET availabilities | forms |
| base-select | `url="all_modifier"` (item-modifiers/steps/Form), `url="all_unit"` (menu-items/steps/Form, scale only); others with local `:options` | |
| base-checkbox | `secondUrl="products?category_id="` (+ category.id) | item-discount/FoodItems, menu-items/steps/Form (upselling), combo/index, modifiers-group/steps/Form |
| base-file | `modalName="food_icons" modalType="image" name="icon" multiple` (food icon); `modalName="importFile" :return-file="true" :not-preview="true"` (Excel imports x4) | |
| base-file-multi | `modalName="products" modalType="image" name="images" delete-url="product/image" accept="image/png, image/webp, image/jpeg"` | menu-items/steps/Form |
| base-filter | names: `taxRate`, `discountPlaceHolder`, `item`, `menuItem`, `group`, `subGroup`, `orderDiscount`, `subCategory`; filter inputs write route.query `keyword`, `status`, `type` | |
| BaseSideFilter | inputs `status`, `type`, `category` (multiple), `subcategory` (multiple) -> route.query (category/subcategory as JSON-string arrays) | menu-items/index |
| base-pagination | `:item="paginator"` (= res.data.meta) | item-discount, item-modifiers, menu-items, modifiers-group, modifiers-sub-group, order-discounts, surchargers, tax-rates (index + tax Trashes) |
| Cards w/ own HTTP | `ModifiersGroup` (`url="modifier"`, `:trashed`), `Surchargers` (`:trashed`), `TaxRate` (`:trashed`) | modifiers-group, surchargers, tax-rates |

### Common response conventions relied upon
- List: `res.data.data` (array), `res.data.meta` (Laravel paginator meta; `meta.total` decremented client-side).
- Write: `res.data.message` (toast; food-icons passes it through `t()`), sometimes `res.data.data` (full object).
- Error: `e.response.data.message` only (no `errors[field]` reading anywhere in scope).
- Translatable resources on detail/edit: `ar: {name, desc, ...}`, `en: {...}`; on most LIST rows a flat localized `name` (item_discount, item_modifier, product, sub_modifier, order_discount) — but food_icon list rows use `item[locale].name/desc` and tax_rate list rows must contain `ar/en` objects.
- Availability pivot rows (`availability[]`, `prices[]`, `aggregators_prices[]`): `{ id (pivot), availability_type, availability: {id, name, complete_name}, price?, type? }`.
- Booleans sent as "1"/"0" (`+bool`); booleans read as truthy values for v-switch.
- Key/value "maps" (visibility, aggregators_visibility, order_types, order_type_aggregators, pos_order_type, online_order_type, item_lists visibility) are JSON OBJECTS `{ "<key>": bool }`; keys are rendered as i18n keys -> backend key strings must match frontend locale files.
#### B/C. Root, food-icons, items, item-discount

### menu-setup/Home.vue (6) — `<router-view/>` wrapper. No calls.
### menu-setup/index.vue (104) — static hub of SettingCard tiles. No calls. Paths linked: /menu-setup/menu-items, /menu-setup/categories, /menu-setup/sub-categories, /menu-setup/item-discount, /menu-setup/modifiers-group, /menu-setup/modifiers-sub-group, /menu-setup/item-modifiers, /menu-setup/payment-methods, /menu-setup/tax-rates, /menu-setup/surchargers, /menu-setup/food-icons, /menu-setup/order-discounts. Images via `new URL('../../../assets/images/icons/brand/<x>.png', import.meta.url)`. No permission checks.

### menu-setup/items/index.vue (83) — DEAD/MOCK page. No HTTP. Hardcoded `categories` array rendered 10x (Category card); buttons import/export/archived do nothing; search input `@change` console.log('Good'). RouterLink to `/menu/add-category` (legacy path). Breadcrumb `/menu/${route.params.id}`.

### food-icons/Home.vue (9) — router-view wrapper.

### food-icons/index.vue (354) — list + create/edit modal for food icons.
- **food-icons/index.vue:175** | GET | `food_icon` -> {host}/api/dashboard/food_icon | global axios
  - params: `page: route.query.page || 1` (no keyword/filters)
  - Response read: `res.data.data` (array -> table), `res.data.meta` (paginator; `paginator.total--` on remove). NOTE: no `<base-pagination>` rendered on this page, so meta only used for `total`.
  - Row fields: `item.id`, `item.image` (passed to small-details-card :image -> full URL expected), `item[$i18n.locale].name`, `item[$i18n.locale].desc` (i.e. `item.ar.name`, `item.en.name`, `item.ar.desc`, `item.en.desc` — translation objects keyed by locale), `item.is_active` (v-model of global-switcher; boolean-ish).
  - Error: `.catch(() => loading=false)` silent.
- **food-icons/index.vue:307-308** | POST | `food_icon` (create) or `food_icon/${values.id}` with `_method=PUT` (edit) | global axios
  - NOTE BUG: url uses `values.id` (vee-validate submitted values; `id` is in `initialValues` passed as `:initial-values`, so values.id is present as it's an initial value — works only because initial-values includes `id`).
  - Body: FormData
    - `_method` = "PUT" (edit only)
    - `is_active` = `+initialValues.is_active` -> "1"/"0"
    - `ar[name]` = values.nameAr
    - `en[name]` = values.nameEn
    - `ar[desc]` = values.descAr (Quill HTML string)
    - `en[desc]` = values.descEn (Quill HTML)
    - `image` = values.icon (File from base-file; only appended if set). base-file props: modalName="food_icons" modalType="image" name="icon" multiple, v-model:itemValue=preview, v-model:image=icon. (Whether base-file uploads to /general first and returns a path vs a File — see components agent; here `initialValues.icon` is whatever base-file emits via `update:image`.)
  - Response: `res.data.message` (toast via `t(res.data.message)` — message passed through i18n t()), `res.data.data` (full item object; replaces row in list on edit / unshift on create) -> must have same shape as list rows.
  - Error: `toast.error(e.response.data.message)`.
- Edit hydration from row: `item.ar.name`, `item.en.name`, `item.ar.desc`, `item.en.desc`, `item.image` (preview), `item.id`, `item.is_active`.
- Indirect: `<global-switcher :id="item.id" model="food_icons" v-model:modalValue="item.is_active">` (model = "food_icons" plural table name).
- Indirect: `<action-menu :edit :archive :item name="food_icon" @edit @reload=fetchData @remove>` -> archive (soft delete) via action-menu using name `food_icon` (likely DELETE `food_icon/${item.id}`; see components agent).
- `<base-filter :inputs="[]" name="taxRate" ...>` (name copy-pasted "taxRate"; only add button + archive link slot).
- Router link to `/menu-setup/food-icons/archived`.
- Permissions: none.

### food-icons/Trashes.vue (165) — archived food icons.
- **food-icons/Trashes.vue:119-120** | GET | `food_icon/trashed` | global axios | params `page: route.query.page || 1`.
  - Response: `res.data.data` (rows), `res.data.meta`. Row fields: `item.id`, `item.image`, `item[locale].name`, `item[locale].desc`, `item.deleted_at` (displayed raw string; no formatting).
- Indirect: `<action-menu :item name="food_icon" :restore="true" @restore @reload @remove>` (restore + presumably force-delete via action-menu with name `food_icon`).
- Indirect: `<Restore :url="`food_icon/restore/${item.id}`">` — Restore component hits `food_icon/restore/{id}` (method per components agent).
  - Oddity: `showArchive` is a single ref shared by all rows and Restore is rendered inside each row's slot -> when true, a Restore modal is teleported for EVERY row; the first confirmed would restore... each with its own id (bug; item-discount version fixes with `itemToShow`).
- Unused imports: TaxRate card, toast, yup.

### item-discount/Home.vue (9) — router-view wrapper.
### item-discount/Show.vue (50) — DEAD/BROKEN copy: imports `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue` which do not exist under item-discount/ (no `show/` folder). No HTTP. Breadcrumbs to legacy `/menu`, `/menu/categories`. (Same file duplicated in item-modifiers, menu-items, modifiers-group, modifiers-sub-group, order-discounts, surchargers.)

### item-discount/index.vue (237) — list item discounts.
- **item-discount/index.vue:194-195** | GET | `item_discount` | global axios
  - params: `keyword: route.query.keyword || ""`, `is_active: route.query.status || ""` (route query `status` mapped to API `is_active`; values "" / 1 / "0"), `amount_type: route.query.type || ""` (route query `type` -> API `amount_type`; "value"|"percentage"), `page: +route.query.page || 1`.
  - Response: `res.data.data` rows; `res.data.meta` -> `<base-pagination :item="paginator">`.
  - Row fields: `item.id`, `item.name` (flat localized string, NOT ar/en object), `item.amount_value`, `item.amount_type` (rendered `$t(item.amount_type)` -> expects literal "value"/"percentage" keys), `item.is_active`.
- Indirect: `<MultiArchive url="delete_ids" model="item_discounts" :items="selectedRows">` -> bulk archive (selectedRows = array of ids since item-value="id").
- Indirect: `<global-switcher :id model="item_discounts" v-model:modalValue="item.is_active">`.
- Indirect: `<action-menu :edit :archive name="item_discount">`; edit -> route `/menu-setup/item-discount/form/${item.id}`.
- `<base-filter name="discountPlaceHolder" :inputs :keyword="true">` inputs: `status` (options id "", 1, "0"), `type` (options "", "value", "percentage") -> these write route.query.status / route.query.type / route.query.keyword.
- Permissions: none.

### item-discount/Trashes.vue (225) — archived item discounts.
- **item-discount/Trashes.vue:171-172** | GET | `item_discount/trashed` | params: `keyword`, `is_active: route.query.status||""`, `amount_type: route.query.type||""`, `page: +route.query.page||1`.
  - Response: `res.data.data`, `res.data.meta` (no base-pagination rendered!). Row fields: `item.id`, `item.name`, `item.amount_value`, `item.amount_type`, `item.deleted_at` (column key but no slot -> raw), `item.added_by?.full_name`.
- Indirect: `<multi-archive url="restore_ids" model="item_discounts" :items="selectedRows">` (bulk restore).
- Indirect: `<action-menu :restore name="item_discount">`, `<Restore :url="`item_discount/restore/${item.id}`">`.
- base-filter `@action` pushes to form (no btn-name passed).

### item-discount/Form.vue (321) — 5-step wizard create/edit.
- **item-discount/Form.vue:279** | GET | `item_discount/${route.params.id}` (edit only) | global axios
  - Response `res.data.data` fields read: `result.ar.name`, `result.en.name`, `result.is_active`, `result.have_surcharge`, `result.amount_type` ("value"|"percentage"), `result.amount_value`, `result.products[].id`, `result.from_day`, `result.to_day`, `result.from_time`, `result.to_time`, `result.availability[]` with `.availability.id`, `.availability_type`, `.availability.complete_name` ?? `.availability.name`, `.id` (pivot row id).
  - No catch (loading stays true on error).
- **item-discount/Form.vue:243-244** | POST | `item_discount` or `item_discount/${route.params.id}` + `_method=PUT` | global axios
  - FormData fields:
    - `_method`="PUT" (edit)
    - `from_day` = scheduleDiscount.from (BaseDate output; format per BaseDate component), `from_time` = fromTime, `to_day` = to, `to_time` = toTime
    - `ar[name]`, `en[name]`
    - `is_active` = `+bool` ("1"/"0"), `have_surcharge` = `+bool`
    - `amount_type` = "value"|"percentage"
    - `amount_value` = value or percentage
    - `products[${index}]` = product id (from base-checkbox selection)
    - `availability[${index}][availability_type]` = el.type, `availability[${index}][availability_id]` = el.id, `availability[${index}][id]` = existing pivot id (edit only, when present)
    - `order_type` = JSON.stringify({<orderTypeName>: status-bool,...}) — JSON STRING inside FormData
    - `order_type_aggregators` = JSON.stringify({<aggregatorName>: bool})
  - Response: `res.data.message` (toast after 300ms), then router.push list. Error: `toast.error(e.response.data.message)`.
- Steps:
  - steps/DiscountDetails.vue (213): no HTTP (axios imported unused). Emits {nameAr, nameEn, type, value, percentage, is_active, have_surcharge}.
  - steps/Availability.vue (114): **steps/Availability.vue:78-79** | GET | `availabilities` | no params. Response `res.data.data` -> options for `<AvailabilitySelect modal-name="discount_availability" name="availabilities">`. Selected items are objects with `{id, type, name, availability_id}` (see Form.vue hydration) — AvailabilitySelect must produce `id` + `type` per option (shape of /availabilities items determined by components agent).
  - steps/FoodItems.vue (101): **steps/FoodItems.vue:85-86** | GET | `all_category` | no params. Response `res.data.data` -> categories (each `category.id` + whatever base-checkbox reads). Indirect: `<base-checkbox :item="category" secondUrl="products?category_id=" ...>` -> base-checkbox lazily GETs `products?category_id=${category.id}` (see components agent). Emits `products` = array of product ids.
  - steps/ScheduleDiscount.vue (88): no HTTP. BaseDate fields `from`, `fromTime`, `to`, `toTime` (from/to date-picker no time; fromTime/toTime time-picker 12h display `:is24=false`).
  - steps/OrderTypes.vue (137):
    - **steps/OrderTypes.vue:77-78** | GET | `order_types` | params `id: route.params.id || ""`, `type: "item_discounts"`. Response `res.data.data` is an OBJECT map `{ "<orderTypeName>": <status> }` iterated via Object.entries -> each name displayed with `$t(name)` (backend key used as i18n key!) and status bound to v-switch (boolean).
    - **steps/OrderTypes.vue:102-103** | GET | `order_type_aggregators` | params `id`, `type: "item_discounts"`. Same object-map response shape.
- Oddity: in setData step5 branch, the `else { step5.value = true }` then `handleSubmit()` is called only if all previous steps filled; the `return`s prevent submit otherwise.
- Oddity: `availabilities.value.availabilities.length` will throw if step2 never visited (availabilities null) — but guarded only by categoriesDetails check first.

#### B/C. item-modifiers

### item-modifiers/Home.vue (9), Show.vue (50) — identical copies (md5 verified) of router-view wrapper / dead Show page (broken `./show/*` imports).

### item-modifiers/index.vue (285) — list of item modifiers + Excel import/export.
- **item-modifiers/index.vue:170-171** | GET | `item_modifier` | global axios | params: `keyword: route.query.keyword || ""`, `page: +route.query.page || 1`.
  - Response: `res.data.data` rows, `res.data.meta` -> base-pagination. Row fields: `item.id`, `item.name` (flat string), `item.modifier.name` (table column key "modifier.name" — nested object), `item.sub_modifier.name`, `item.is_active`.
- **item-modifiers/index.vue:240-241** | POST | `item_modifier/excel-import` | FormData `file` = values.importFile (base-file with `:return-file="true"` -> raw File; accept .csv/.xlsx/.xls) | Response `res.data.message` toast; error `e.response.data.message`.
- **item-modifiers/index.vue:255-258** | GET | `item_modifier/excel-template` | `axios({url, method:"GET", responseType:"blob"})` | reads `res.data` (Blob) and `res.data.type` (MIME). Downloads via anchor click with NO `download` attribute/filename (navigates to blob URL). No error handling.
- **item-modifiers/index.vue:271-274** | GET | `item_modifier/excel-export` | blob, same handling.
- Indirect: `<MultiArchive url="delete_ids" model="item_modifiers">`; `<global-switcher model="item_modifiers">`; `<action-menu :edit :archive name="item_modifier">`; edit -> `/menu-setup/item-modifiers/form/${item.id}`.
- base-filter name="item", inputs [], keyword only.
- Dead fn `exportItme()`.

### item-modifiers/Trashes.vue (190)
- **item-modifiers/Trashes.vue:153-154** | GET | `item_modifier/trashed` | params `page: route.query.page || 1` (string, not +), `keyword`.
  - Row fields: `item.id`, `item.name`, `item.modifier.name`, `item.sub_modifier.name`, `item.deleted_at` (raw), `item.added_by?.full_name`.
- Indirect: `<multi-archive url="restore_ids" model="item_modifiers">`, `<action-menu :restore name="item_modifier">`, `<Restore :url="`item_modifier/restore/${item.id}`">`.
- COMMENTED: older action-menu variant (same name).

### item-modifiers/Form.vue (241) — create/edit wrapper.
- **item-modifiers/Form.vue:143** | GET | `item_modifier/${route.params.id}` | edit only. No catch.
  - Response `res.data.data` fields: `result.ar.name`, `result.en.name`, `result.ar.desc`, `result.en.desc`, `result.modifier?.id`, `result.sub_modifier?.id`, `result.is_active`, `result.is_mandatory_price`,
    `result.aggregators_prices[]` each: `.type` (aggregator NAME, grouped; must equal the keys returned by `aggregators_visibility`), `.availability?.id`, `.availability?.complete_name || .availability?.name`, `.availability_type`, `.price`, `.id` (pivot id),
    `result.prices[]` each: `.type` (one of `rule_based_value|online|dine_in|carhop|delivery|take_away` — converted by getComponentName() snake->PascalCase to FieldArray names `RuleBasedValue|Online|DineIn|Carhop|Delivery|TakeAway`), `.availability?.id`, `.availability?.complete_name||name`, `.price`, `.availability_type`, `.id`.
  - BUG: price grouping `Object.keys(prices).find(key => prices[key] === getComponentName(el.type))` compares array to string -> never found -> each price OVERWRITES the bucket: only the LAST price row per type survives hydration (and if found ever truthy, `found.push` on a string would throw).
- **item-modifiers/Form.vue:101-102** | POST | `item_modifier` or `item_modifier/${route.params.id}` + `_method=PUT` | FormData:
  - `_method`="PUT" (edit)
  - `is_mandatory_price` = +bool, `is_active` = +bool
  - `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]` (desc plain textarea; may be "" or undefined -> "undefined" string if never set? initialValues has "" so OK)
  - `visibility` = JSON.stringify({<name>: bool}) — from GET visibility keys
  - `aggregators_visibility` = JSON.stringify({<aggName>: bool})
  - `modifier_id`, `sub_modifier_id`
  - `prices[${i}][type]` = price_type (rule_based_value|online|dine_in|carhop|delivery|take_away), `prices[${i}][availability_type]` = el.type, `prices[${i}][availability_id]` = el.id, `prices[${i}][id]` = pivot id (edit, if present), `prices[${i}][price]` (only if truthy or ==0; so empty-string price `""==0` is TRUE in JS -> "" is sent as price)
  - `aggregators_prices[${i}][type]` = aggregator name, `aggregators_prices[${i}][availability_type]`, `aggregators_prices[${i}][availability_id]`, `aggregators_prices[${i}][id]` (optional), `aggregators_prices[${i}][price]` (same ==0 rule)
  - Response: `res.data.message` toast (400ms delay); router.push list. Error `e.response.data.message`.

### item-modifiers/steps/Form.vue (1001) — the actual form.
- **steps/Form.vue:810** | GET | `modifier/${id}/sub_modifier` | when modifier selected / on edit. Response `res.data.data` -> options for base-select sub_modifier (base-select reads id/name per components agent). No catch.
- **steps/Form.vue:819-820** | GET | `availabilities` | no params. Response `res.data.data` array reused as options for all 6 price buckets and every aggregator. Option objects are spread into field rows `{...$event, price:''}` so each option must carry `id`, `type`, `name` (used in `field.value.name`, `el.id`, `el.type`).
- **steps/Form.vue:842-843** | GET | `visibility` | params `id: route.params.id || ""`, `type: "item_modifiers"`. Response `res.data.data` = OBJECT map `{name: status}`; names shown with `$t(item.name)` in `LABELS.availableOn`.
- **steps/Form.vue:866-867** | GET | `aggregators_visibility` | params `id`, `type: "item_modifiers"`. Response `res.data.data` = OBJECT map `{aggName: status}`; agg names are also used as `aggregators_prices[].type` and i18n keys `$t(aggregator.value.name)`.
- Indirect: `<base-select url="all_modifier" name="modifier" :multiple=false>` -> base-select GETs `all_modifier` (see components agent).
- Indirect: `<Deleter url="delete_availability" :id="field.value.availability_id" modal-type="item_modifier_pricing">` (x7: RuleBasedValue, Online, DineIn, Carhop, Delivery, TakeAway, each aggregator) -> deletes an existing price/availability pivot row by id with modal type `item_modifier_pricing` (see components agent for exact method/body).
- `<NoramlSelect>` (local options only).
- Cancel link goes to `/menu-setup/modifiers-sub-group` (wrong list; copy-paste).
- Bug: Carhop remove calls `removeItem(field,'basedaVailabilities')` (returns option to wrong list). `removeItem` find predicate `el.id && el.type == item.value.id && item.value.type` is nonsense.

#### B/C. menu-items (products)

### menu-items/Home.vue (9), Show.vue (50) — identical wrapper / dead Show (md5 verified).

### menu-items/index.vue (415) — product list, filters, Excel import/export.
- **menu-items/index.vue:279-281** | GET | `product` | global axios | params built as `URLSearchParams`:
  - `keyword` = route.query.keyword || ""
  - `type` = route.query.type || "" ("regular"|"combo"|"scale")
  - `page` = `route.query.type || +route.query.page || 1`  **BUG: when a type filter is set, page = the type string (e.g. page=combo)**
  - `is_active` = route.query.status if ==0 or ==1 else ""
  - `category_id[${i}]` = each id from `JSON.parse(route.query.subcategory)` **(sub-category filter is sent as `category_id[]`!)**
  - `category[${i}]` = each id from `JSON.parse(route.query.category)` (category filter sent as `category[]`)
  - route.query.category / .subcategory are JSON-stringified arrays written by BaseSideFilter.
  - Response: `res.data.data` rows; `res.data.meta` -> base-pagination. Row fields: `item.id`, `item.image` (single image URL for list thumb), `item.name` (flat), `item.category?.name`, `item.sub_category?.name`, `item.type` (rendered `$t(item.type)`), `item.is_active`.
- **menu-items/index.vue:298** | GET | `all_category` | Response read as `res.data` then `.data` (array) -> filter options; uses `category.data[0].id`.
- **menu-items/index.vue:305-306** | GET | `all_sub_category/${category.data[0].id}` | sub-categories of FIRST category only -> filter options (`res.data.data`).
- COMMENTED (index.vue:291-294): `Promise.all([axios.get("all_category"), axios.get("all_sub_category")])`.
- **menu-items/index.vue:369-370** | POST | `product/excel-import` | FormData `file` (raw File). Resp `res.data.message`; err `e.response.data.message`.
- **menu-items/index.vue:384-387** | GET | `product/excel-template` | responseType blob; reads `res.data`, `res.data.type`. (COMMENTED `link.download = "feedback-clients"`.)
- **menu-items/index.vue:400-403** | GET | `product/excel-export` | blob, same.
- Indirect: `<MultiArchive url="delete_ids" model="products">`; `<global-switcher model="products">`; `<action-menu :edit :archive name="product">` (edit -> `/menu-setup/menu-items/form/${item.id}`); `<BaseSideFilter :inputs>` with inputs `status` (ids "",1,0), `type` ("",regular,combo,scale), `category` (multiple, options from all_category), `subcategory` (multiple).
- base-filter name="menuItem", keyword.
- Unused import Category card.

### menu-items/Trashes.vue (185)
- **menu-items/Trashes.vue:149-150** | GET | `product/trashed` | params `page: route.query.page || 1` only.
  - Row fields: `item.id`, `item.image`, `item.name`, `item.added_by?.full_name`, `item.category?.name`, `item.sub_category?.name`, `item.type`, `item.deleted_at`.
- Indirect: `<multi-archive url="restore_ids" model="products">`, `<action-menu :restore name="product">`, `<Restore :url="`product/restore/${item.id}`">`.
- No pagination rendered.

### menu-items/Form.vue (374) — create/edit wrapper for products.
- **menu-items/Form.vue:230** | GET | `product/${route.params.id}` | edit only; no catch. Response `res.data.data` fields read:
  - `result.aggregators_prices[]`: `.type` (aggregator name), `.availability.id` / `.availability?.id`, `.availability.complete_name || .availability.name`, `.availability_type`, `.price`, `.id`. (NOTE: first-match branch uses `el.availability.id` WITHOUT `?.` -> crash if availability null on 2nd+ row of same aggregator.)
  - `result.prices[]`: `.type` in `rule_based_value|online|dine_in|carhop|delivery|take_away` (mapped via getComponentName to `RuleBasedValue|Online|DineIn|Carhop|Delivery|TakeAway`), `.availability.id`, `.availability.complete_name||name`, `.price`, `.availability_type`, `.id`. (Grouping works correctly here, unlike item-modifiers.)
  - `result.combo[]`: `.en.name`, `.ar.name`, `.products[]` (whole objects kept as selectedProducts — need `id`, `image`, `name`), `.prices[]` (`.availability.id`, `.availability.name`, `.availability_type`, `.price`, `.id`), `.id`, `.selection_num`.
  - `result.sub_category` (whole object passed to child as `subCategory`; child reads `.availability_days.from_day`, `.to_day`, `.from_time`, `.to_time`, `.is_available_24h`, `.available_at`), `result.sub_category?.id`, `result.category?.id`.
  - `result.is_active`, `result.ar.name|desc|slug|seo_url|meta_desc|meta_keywords`, `result.en.*` same, `result.type`, `result.unit_num`, `result.unit?.id`, `result.tax_rate?.id`, `result.barcode`, `result.food_icons` (array of objects with at least `id` + display field for SingleSelect),
  - `result.availability_days?.is_available_24h`, `.from_day`, `.to_day`, `.from_time`, `.to_time`, `.available_at` (**JSON STRING** of day-id array e.g. `["sat","sun"]`; parsed with JSON.parse if valid else [])
  - `result.images[]` -> `.image` (URL), `.id`
  - `result.upselling_products[]` -> `.id` (+ whole objects as selectedProducts: `.image`, `.name`).
- **menu-items/Form.vue:176-177** | POST | `product` or `product/${route.params.id}` + `_method=PUT` | FormData fields:
  - `_method`="PUT" (edit)
  - `is_active` (+bool), `type` (regular|combo|scale)
  - scale only: `unit_num`, `unit_id`
  - regular only: `upselling_items[${i}]` = product id
  - `barcode`
  - `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, `ar[slug]`, `en[slug]`, `ar[seo_url]`, `en[seo_url]`, `ar[meta_keywords]`, `en[meta_keywords]`, `ar[meta_desc]`, `en[meta_desc]`
  - `category_id`, `sub_category_id`
  - COMMENTED: `tax_rate_id`
  - `images[${i}]` = each element emitted by base-file-multi (File objects; component props modalName="products" delete-url="product/image")
  - `food_icon[${i}]` = el.id
  - `availability_days[available_at]` = JSON.stringify(array of day ids "sat|sun|mon|tue|wed|thu|fri") — JSON STRING
  - `availability_days[is_available_24h]` = +bool
  - `availability_days[from_time]`, `availability_days[to_time]` (only when not 24h; BaseDate time-picker output)
  - `availability_days[from_day]`, `availability_days[to_day]` (BaseDate date output)
  - `visibility` = JSON.stringify({name: bool}), `aggregators_visibility` = JSON.stringify({aggName: bool})
  - combos: `combo_items[${i}][id]` (if existing), `combo_items[${i}][ar][name]`, `combo_items[${i}][en][name]`, `combo_items[${i}][selection_num]`, `combo_items[${i}][productIDs][${j}]` (camelCase key `productIDs`!), `combo_items[${i}][prices][${k}][availability_type]`, `[availability_id]`, `[price]`, `[id]` (if existing pivot). NOTE: combos are sent for ANY type (not only combo) — `values.combos` always iterated.
  - `prices[${i}][type]`, `prices[${i}][availability_type]`, `prices[${i}][availability_id]`, `prices[${i}][price]` (only if truthy — 0 is dropped, differs from item-modifiers), `prices[${i}][id]` (optional)
  - `aggregators_prices[${i}][type]`, `[availability_type]`, `[availability_id]`, `[id]` (opt), `[price]` (only if truthy)
  - Response: `res.data.message` toast (400ms); push `/menu-setup/menu-items`. Error `e.response.data.message`.

### menu-items/steps/Form.vue (1596) — product form body.
- **steps/Form.vue:1117-1119** | GET | `item_lists` | params (URLSearchParams): `type=products`, `id=route.params.id` (only when editing). Response `res.data.data` = ARRAY of `{type, value}`:
  - `type=="visibility"` -> `value` object map `{name: bool}` -> switches (`$t(item.name)`)
  - `type=="aggregator_visibility"` -> `value` object map `{aggName: bool}` -> switches + builds `allAggregators` buckets (aggregator name used as label `{{ aggregator.value.name }}` raw, and as `aggregators_prices[].type`)
  - any other type -> `assetsOptions[el.type] = el.value`; consumed keys: `categories` (array -> base-select options, id/name), `foodIcons` (camelCase; array -> SingleSelect options; objects w/ id), `taxRates` (only in COMMENTED tax section; displays `tax.id`, `tax.name`).
- **steps/Form.vue:1230** | GET | `all_sub_category/${id}` | on category change & edit. Response `res.data.data` -> sub-category options; base-select `v-model:item="sub_category"` returns the whole selected sub-category object which MUST include `availability_days` {`from_day`,`to_day`,`from_time`,`to_time`,`is_available_24h`,`available_at` (JSON string)}. `from_time`/`to_time` are parsed by convertTime12to24 => expected format `"hh:mm AM"`/`"hh:mm PM"` (split on space, then ':'). `JSON.parse(value.availability_days.available_at)` unguarded -> crash if null/not JSON.
- **steps/Form.vue:1251-1252** | GET | `availabilities` | no params. `res.data.data` array (objects with `id`, `name`, `type`; matched by id+name+type) -> options for 6 price buckets + aggregators; then triggers item_lists.
- **steps/Form.vue:1413-1414** | GET | `all_category` | `res.data.data` -> categories for upselling modal and passed to combo list.
- Indirect: `<base-select url="all_unit" name="measured">` (scale only) -> GET all_unit.
- Indirect: `<base-file-multi modalName="products" modalType="image" name="images" delete-url="product/image" accept="image/png, image/webp, image/jpeg">` -> deletion of existing image via `product/image` (see components agent; preview items `{image, id}`).
- Indirect: `<Deleter url="delete_availability" :id="field.value.availability_id" modal-type="product_prices">` for each price bucket + aggregators.
- Indirect: `<base-checkbox :item="category" secondUrl="products?category_id=" v-model:selectedItems v-model:itemValue>` (upselling picker) -> GET `products?category_id=${id}`; selectedItems objects need `id`, `image`, `name`.
- Store: `useAppStore().getSettings` -> reads `settings.scale_menu_item` (truthy shows Scale type option). (Settings source = app store; see store agent.)
- Validation-driven: RuleBasedValue required min 1 with price truthy.
- Days ids: `sat, sun, mon, tue, wed, thu, fri`.

### menu-items/steps/combo/Home.vue (9) — identical router-view wrapper.

### menu-items/steps/combo/index.vue (280) — client-side combo editor (no direct HTTP).
- Indirect: `<base-checkbox name="products" secondUrl="products?category_id=">` -> GET `products?category_id=${category.id}`.
- Indirect: `<Deleter url="delete_availability" :id="field.value.availability_id" modal-type="combo_prices">`.
- Emits `returnedData` (array of combos {nameAr,nameEn,selection,products[],selectedProducts[],ruleBased[{id,name,type,price,availability_id}],id}). New combos get `id: ""` (initialValues.id "") — so `combo_items[i][id]` not sent (empty string falsy). On edit of unsaved combo, id = `new Date().getTime()` (!) -> a timestamp would then be sent as `combo_items[i][id]` on save. BUG.

### menu-items/steps/combo/ComboCard.vue (47)
- Indirect: `<action-menu :edit :remove :item name="product/combo">` -> action-menu remove => (likely) DELETE `product/combo/${item.id}` — note for NEW (unsaved) combos item.id is ""/timestamp -> `product/combo/` or `product/combo/<timestamp>`. Displays `item.nameAr/nameEn`, `item.selection`, `item.selectedProducts[].image/.name/.id`.

### menu-items/steps/combo/Trashes.vue (197) — DEAD copy-paste of franchise-group trash page (not combo-related).
- **combo/Trashes.vue:78** | GET | `franchise_group/trashed` (no params) | `res.data.data`, `res.data.meta`.
- **combo/Trashes.vue:164-165** | POST | `franchise_group` / `franchise_group/${values.id}` + `_method=PUT` | FormData `is_active`, `ordering`, `ar[name]`, `en[name]`. Unreachable (no form rendered; `toast` and `locale` undefined -> would throw). Reads `res.data.data[locale].name`.
- Uses `<franchise-card :trashed>` component. Breadcrumbs to /brand-settings/franchise-group/*.

#### B/C. modifiers-group (API resource `modifier`)

### modifiers-group/Home.vue (9), Show.vue (50) — identical wrapper / dead Show.

### modifiers-group/index.vue (234) — card grid of modifier groups + Excel.
- **modifiers-group/index.vue:124-125** | GET | `modifier` | params `page: route.query.page || 1`, `keyword: route.query.keyword || ""`.
  - Response `res.data.data` -> each item rendered by `<ModifiersGroup :item url="modifier" @remove @reload @edit>` (component `@/components/cards/ModifiersGroup.vue` — reads item fields & likely does archive/switch via url "modifier"; see components agent). `res.data.meta` -> base-pagination. Uses `item.id`.
- **index.vue:174-175** | POST | `modifier/excel-import` | FormData `file`. Resp `res.data.message`; err `e.response.data.message`.
- **index.vue:189-192** | GET | `modifier/excel-template` | blob; `res.data`, `res.data.type`.
- **index.vue:205-208** | GET | `modifier/excel-export` | blob.
- base-filter name="group", keyword. Edit -> `/menu-setup/modifiers-group/form/${item.id}`.

### modifiers-group/Trashes.vue (156)
- **Trashes.vue:132-133** | GET | `modifier/trashed` | params `keyword`, `page: +route.query.page || 1`. `res.data.data` -> `<ModifiersGroup :item :name="true" :trashed="true" url="modifier">` (restore/force-delete handled inside card). `res.data.meta` (no pagination component rendered).
- `@edit="openEdit(item)"` -> `openEdit` is NOT defined (dead/broken).
- COMMENTED mock items array (contains a hardcoded host `https://saas.khlod.aait-d.com/storage/tenants/ezzat/images/tax_rates` — legacy dev host) with fields ar/en name, desc, image, is_active, is_applied_in_new_item, is_applied_in_open_item, ordering, percentage, deleted_at.

### modifiers-group/Form.vue (176)
- **Form.vue:120** | GET | `modifier/${route.params.id}` | edit. Response `res.data.data`: `result.ar.name`, `result.en.name`, `result.ar.desc`, `result.en.desc`, `result.is_active`, `result.products[].id`, `result.availability[]` -> `.availability?.id`, `.availability_type`, `.availability?.complete_name` (ONLY complete_name, no fallback to name), `.id`. COMMENTED: parsing `result.aggregators_visibility[]` / `result.visibility[]` as arrays of `{key: value}` objects (now sourced from separate endpoints).
  - Error: `.catch(() => loading=false)`.
- **Form.vue:84-85** | POST | `modifier` or `modifier/${route.params.id}` + `_method=PUT` | FormData:
  - `is_active` (+bool), `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`
  - `visibility` = JSON.stringify({name: bool}), `aggregators_visibility` = JSON.stringify({aggName: bool})
  - `availability[${i}][availability_type]` = el.type, `availability[${i}][id]` (pivot, edit), `availability[${i}][availability_id]` = el.id
  - `products[${i}]` = product id
  - Resp `res.data.message` (toast 400ms); push `/menu-setup/modifiers-group`. Err `e.response.data.message`.

### modifiers-group/steps/Form.vue (268)
- **steps/Form.vue:164-165** | GET | `availabilities` -> `res.data.data` options for `<AvailabilitySelect modal-name="modifier_availability" name="availabilities">`.
- **steps/Form.vue:180-181** | GET | `visibility` | params `id: route.params.id || ""`, `type: "modifiers"` -> `res.data.data` object map `{name: bool}`; label `$t(item.name)`.
- **steps/Form.vue:204-205** | GET | `aggregators_visibility` | params `id`, `type: "modifiers"` -> object map.
- **steps/Form.vue:237-238** | GET | `all_category` -> `res.data.data` categories for `<base-checkbox secondUrl="products?category_id=">` (indirect GET `products?category_id=<id>`).
- Emits {nameAr,nameEn,descAr,descEn,availabilities,is_active,visibility,aggregators_visibility,products}.

#### B/C. modifiers-sub-group (API resource `sub_modifier`)

### modifiers-sub-group/Home.vue (9), Show.vue (50) — identical wrapper / dead Show.

### modifiers-sub-group/index.vue (302)
- **index.vue:193-194** | GET | `sub_modifier` | params `keyword: route.query.keyword || ""`, `page: +route.query.page || 1`.
  - Rows: `item.id`, `item.name` (flat), `item.modifiers_count`, `item.min_num_of_selection`, `item.max_num_of_selection`, `item.is_active`. `res.data.meta` -> base-pagination.
  - COMMENTED slot: `item[$i18n.locale].name`.
- **index.vue:256-257** | POST | `sub_modifier/excel-import` | FormData `file`. **BUG: `toast` is used but NOT imported in this file -> ReferenceError inside then/catch** (success/error toast never shows; btnLoading reset happens after toast call in then? No: `setTimeout(() => toast.success(...))` throws asynchronously (harmless to flow); in catch `btnLoading=false` runs before `toast.error` which throws).
- **index.vue:271-274** | GET | `sub_modifier/excel-template` | blob.
- **index.vue:287-290** | GET | `sub_modifier/excel-export` | blob.
- Indirect: `<MultiArchive url="delete_ids" model="sub_modifiers">`, `<global-switcher model="sub_modifiers">`, `<action-menu :edit :archive name="sub_modifier">` (edit -> `/menu-setup/modifiers-sub-group/form/${item.id}`).

### modifiers-sub-group/Trashes.vue (211)
- **Trashes.vue:168-169** | GET | `sub_modifier/trashed` | params `page: route.query.page || 1`, `keyword`.
  - Rows: `item.id`, `item.name`, `item.modifiers_count`, `item.min_num_of_selection`, `item.max_num_of_selection`, `item.deleted_at` (raw), `item.added_by?.full_name`.
- Indirect: `<multi-archive url="restore_ids" model="sub_modifiers">`, `<action-menu :restore name="sub_modifier">`, `<Restore :url="`sub_modifier/restore/${item.id}`">`.
- base-filter @action routes to `/menu-setup/modifiers-group/form` (wrong module; no btn shown anyway).
- COMMENTED mock items (fields: created_at, deleted_at, id, is_active, name, by, noOfModifierGroups, minNoOfSelection, maxNoOfSelection).

### modifiers-sub-group/Form.vue (180)
- **Form.vue:120-121** | GET | `sub_modifier/${route.params.id}` | edit. Response `res.data.data`: `result.ar.name`, `result.en.name`, `result.modifiers[]` -> `.id`, `.name`, `result.min_num_of_selection`, `result.max_num_of_selection`, `result.ar.desc`, `result.en.desc`, `result.is_active`, `result.availability[]` -> `.availability?.id`, `.availability_type`, `.availability?.complete_name || .availability?.name`, `.id`.
  - COMMENTED: `JSON.parse(result.aggregators_visibility)` / `JSON.parse(result.visibility)` (legacy: those were JSON strings of arrays of `{key:value}` objects).
- **Form.vue:85-86** | POST | `sub_modifier` or `sub_modifier/${id}` + `_method=PUT` | FormData:
  - `is_active` (+bool), `ar[name]`, `en[name]`, `min_num_of_selection`, `max_num_of_selection`, `ar[desc]`, `en[desc]`
  - `visibility` JSON string map, `aggregators_visibility` JSON string map
  - `availability[${i}][availability_type]`, `availability[${i}][availability_id]`, `availability[${i}][id]` (edit)
  - `modifiers[${i}]` = el.id (SingleSelect yields objects)
  - Resp `res.data.message` (400ms); push list. Err `e.response.data.message`.

### modifiers-sub-group/steps/Form.vue (305)
- **steps/Form.vue:208-209** | GET | `all_modifier` -> `res.data.data` options for `<SingleSelect name="modifiers">` (objects id/name).
- **steps/Form.vue:223-224** | GET | `availabilities` -> options for `<AvailabilitySelect modal-name="sub_mod_availability">`.
- **steps/Form.vue:239-240** | GET | `visibility` | params `id`, `type: "sub_modifiers"` -> object map.
- **steps/Form.vue:263-264** | GET | `aggregators_visibility` | params `id`, `type: "sub_modifiers"` -> object map.
- COMMENTED: `<base-select url="all_modifier" :multiple="true">`.

#### B/C. order-discounts (API resource `order_discount`)

### order-discounts/Home.vue (9), Show.vue (50) — identical wrapper / dead Show.

### order-discounts/index.vue (241)
- **index.vue:197-198** | GET | `order_discount` | params `keyword`, `is_active: route.query.status || ""` (NOTE: status "0" is a non-empty string so passes; numeric 0 would become ""), `amount_type: route.query.type || ""`, `page: +route.query.page || 1`.
  - Rows: `item.id`, `item.name` (flat), `item.code` (column, raw), `item.amount_value`, `item.amount_type` (`== 'value'` -> show `item.currency` else '%'; `$t(item.amount_type)`), `item.currency` (currency label string), `item.is_active`. `res.data.meta` -> base-pagination.
- Indirect: `<MultiArchive url="delete_ids" model="order_discounts">`, `<global-switcher model="order_discounts">`, `<action-menu :edit :archive name="order_discount">` (edit -> `/menu-setup/order-discounts/form/${item.id}`). base-filter name="orderDiscount", inputs status ("",1,"0") & type ("",value,percentage).

### order-discounts/Trashes.vue (226)
- **Trashes.vue:171-172** | GET | `order_discount/trashed` | params `keyword`, `is_active: route.query.status||""`, `amount_type`, `page: +page||1`.
  - Rows: `item.id`, `item.name`, `item.code`, `item.amount_value + ' ' + item.currency` (always currency, even for percentage), `item.amount_type`, `item.deleted_at` (raw), `item.added_by?.full_name`.
- Indirect: `<multi-archive url="restore_ids" model="order_discounts">`, `<action-menu :restore name="order_discount">`, `<Restore :url="`order_discount/restore/${item.id}`">`.

### order-discounts/Form.vue (294) — 4-step wizard.
- **Form.vue:243** | GET | `order_discount/${route.params.id}` | edit; no catch. `res.data.data` fields: `result.ar.name`, `result.en.name`, `result.code`, `result.limit_per_user`, `result.max_number_of_used`, `result.min_order_cost`, `result.user_type` ("employee"|"client"), `result.is_active`, `result.max_value`, `result.have_surcharge`, `result.auto_apply_discount`, `result.amount_type`, `result.amount_value`, `result.from_day`, `result.to_day`, `result.from_time`, `result.to_time`, `result.availability[]` (`.availability.id` — NO optional chaining, `.availability_type`, `.availability?.complete_name ?? .availability?.name`, `.id`), `result.has_pos`, `result.has_online`. (pos/online order-type maps come from separate endpoints.)
- **Form.vue:207-208** | POST | `order_discount` or `order_discount/${id}` + `_method=PUT` | FormData:
  - `from_day`, `from_time`, `to_day`, `to_time`
  - `ar[name]`, `en[name]`, `code`, `limit_per_user`, `max_number_of_used`, `min_order_cost`, `user_type` ("employee"|"client")
  - `is_active`, `have_surcharge`, `auto_apply_discount` (+bool -> "1"/"0")
  - `amount_type`; `amount_value` (value or percentage); `max_value` (ONLY when percentage)
  - `availability[${i}][availability_type]`, `availability[${i}][availability_id]`, `availability[${i}][id]` (edit)
  - `has_pos` (+bool), `has_online` (+bool)
  - `pos_order_type` = JSON string `{<posTypeName>: bool}`; `online_order_type` = JSON string `{<web_*|app_* key>: bool}`
  - Resp `res.data.message` (300ms); push list. Err `e.response.data.message`.
- steps/DiscountDetails.vue (417): no HTTP (axios unused). Coupon auto-generate is client-side `Math.random().toString(36).substring(2,6).toUpperCase()` (4 chars). Validation: value must be <= minCost (`ERRORS.smallThan`). **Oddity: handleSubmit reads `nameAr.value`, `nameEn.value`, `couponCode.value`, `maxNum.value`, `limitPerUser.value`, `minCost.value` — these identifiers are NOT declared; they resolve to DOM elements via window named-access of input `id`s (browser quirk).** Same quirk in item-discount/steps/DiscountDetails.vue (`nameAr.value`, `nameEn.value`).
- steps/Availability.vue (91): **Availability.vue:75-76** | GET | `availabilities` -> options for `<AvailabilitySelect modal-name="order_availability">`.
- steps/ScheduleDiscount.vue (88): no HTTP; near-identical to item-discount version (diff: labels & cancel link).
- steps/OrderTypes.vue (268):
  - **OrderTypes.vue:136-137** | GET | `pos_order_type` | params `id: route.params.id || ""`, `type: "order_discounts"`. `res.data.data` object map `{name: bool}`; label `$t(item.name)`.
  - **OrderTypes.vue:161-162** | GET | `online_order_type` | params `id`, `type: "order_discounts"`. `res.data.data` object map; keys containing `"web_"` grouped under "website", keys containing `"app_"` under "Mobile Application"; other keys DROPPED. Keys displayed as `$t(\`LABELS.${key}\`)`; group titles `$t('TITLES.website')` / `$t('TITLES.Mobile Application')`.

#### B/C. payment-methods

### payment-methods/index.vue (293) — enable/disable payment methods & aggregator payment methods, and assign availabilities to each.
- **index.vue:234-235** | GET | `payment_method` | no params. `res.data.data[]` fields: `el.id`, `el.is_active`, `el.type` (rendered `$t(\`LABELS.${payment.type}\`)` -> type is an i18n key, e.g. cash/card...), `el.availability[]` -> `item.availability.id` (no `?.` after availability), `item.availability_type`, `item.availability?.complete_name ?? el.availability?.name` (**fallback references the PARENT `el.availability` array -> always undefined; effectively only `complete_name` is used**), `item.id` (pivot). No pagination. `.catch(() => {})` silent; loading only cleared on success.
- **index.vue:255-256** | GET | `aggregator_payment_method` | no params. Same shape as above (id, is_active, type, availability[]).
- **index.vue:275-276** | GET | `availabilities` -> options for `<AvailabilitySelect modal-name="payment_availability">` in modal.
- **index.vue:184-185** | POST | `payment_method/${selectedId}` (+`_method=PUT`) — used for BOTH normal payment methods AND aggregator payment methods (aggregator ids posted to `payment_method/{id}` too). FormData:
  - `_method`="PUT"
  - `is_active` = `+initialValues.is_active` — **ALWAYS "1"** (initialValues.is_active is never changed) -> saving availabilities re-activates a disabled method (backend should probably ignore or it's a bug)
  - `availability[${i}][availability_type]`, `availability[${i}][availability_id]`, `availability[${i}][id]` (existing pivot)
  - Resp: `res.data.message` toast; `res.data.data` -> `setData(result)`: matches lists by `result.type` and reads `result.availability[]` (`.availability.id`, `.availability_type`, `.availability?.complete_name ?? el.availability?.name` — **`el` is undefined here -> ReferenceError if complete_name is null/undefined**, `.id`). Err `e.response.data.message`.
- Indirect: `<global-switcher :id="payment.id" model="payment_methods">` and `<global-switcher :id="agg.id" model="payment_methods">` (aggregators also use model `payment_methods`).
- Indirect: `<Deleter url="delete_availability" :id="item.availability_id" modal-type="payment_availability" icon="fas fa-times">`.
- Bug: for unsaved items in payment section the remove button uses `@remove` on a `<button>` (never fires); aggregator section uses `@click` correctly.
- COMMENTED: cancel/save footer.

#### B/C. surchargers (API resource `surcharge`)

### surchargers/Home.vue (9), Show.vue (50) — identical wrapper / dead Show.

### surchargers/index.vue (113) — cards list.
- **index.vue:74-75** | GET | `surcharge` | params `page: route.query.page || 1`. `res.data.data` -> each rendered by `<surchargers :item @remove @reload @edit>` (`@/components/cards/Surchargers.vue` — performs archive/switch itself; see components agent). `res.data.meta` -> base-pagination.
- base-filter name="subCategory" (copy-paste), keyword false. Edit -> `/menu-setup/surchargers/form/${item.id}`.
- Unused imports TaxRate, toast, yup.

### surchargers/Trashes.vue (105)
- **Trashes.vue:81-82** | GET | `surcharge/trashed` | params `keyword: route.query.keyword || ""`, `page: +route.query.page || 1`. `res.data.data` -> `<surchargers :item :trashed="true">` (restore/force delete inside card). No pagination rendered.

### surchargers/Form.vue (144)
- **Form.vue:117** | GET | `surcharge/${route.params.id}` | edit; no catch. `res.data.data`: `result.is_active`, `result.ar.name`, `result.en.name`, `result.amount_type` ("value"|"percentage"), `result.amount_value`, `result.availability[]` (`.availability.id` no `?.`, `.availability_type`, `.availability?.complete_name ?? .availability?.name`, `.id`).
- **Form.vue:81-82** | POST | `surcharge` or `surcharge/${id}` + `_method=PUT` | FormData:
  - `is_active` (+bool), `amount_type`, `amount_value` (value or percentage), `ar[name]`, `en[name]`
  - `order_type` = JSON string `{name: bool}`, `order_type_aggregators` = JSON string `{aggName: bool}`
  - `availability[${i}][availability_type]`, `[availability_id]`, `[id]` (edit)
  - Resp `res.data.message` (300ms); push `/menu-setup/surchargers`. Err `e.response.data.message`.

### surchargers/steps/Form.vue (318)
- **steps/Form.vue:232-233** | GET | `availabilities` -> `<AvailabilitySelect modal-name="surcharge_availability">`.
- **steps/Form.vue:247-248** | GET | `order_types` | params `id: route.params.id || ""`, `type: "surcharges"` -> object map `{name: bool}`; label `$t(item.name)`.
- **steps/Form.vue:272-273** | GET | `order_type_aggregators` | params `id`, `type: "surcharges"` -> object map.

#### B/C. tax-rates (API resource `tax_rate`)

### tax-rates/index.vue (347) — card list + create/edit modal.
- **index.vue:151-152** | GET | `tax_rate` | params `page: route.query.page || 1`. `res.data.data` -> `<TaxRate :item @remove @reload @edit>` (`@/components/cards/TaxRate.vue` handles archive/switch). `res.data.meta` -> base-pagination.
  - Edit hydration from list row: `item.ar.name`, `item.en.name`, `item.percentage`, `item.is_applied_in_open_item`, `item.is_applied_in_new_item`, `item.id`, `item.is_active`, `item.availability[]` (`.availability.id` no `?.`, `.availability_type`, `.availability?.complete_name ?? .availability?.name`, `.id`). => list endpoint MUST return translations ar/en + availability array.
- **index.vue:325-326** | GET | `availabilities` -> `<AvailabilitySelect modal-name="tax_rate_availability" name="availabilities">`.
- **index.vue:294-295** | POST | `tax_rate` or `tax_rate/${values.id}` + `_method=PUT` | FormData:
  - `_method` (edit), `is_active` (+bool), `is_applied_in_open_item` (+bool), `is_applied_in_new_item` (+bool), `ar[name]`, `en[name]`, `percentage`
  - `availability[${i}][availability_type]`, `[availability_id]`, `[id]` (edit) — from `values.availabilities` (vee field bound by AvailabilitySelect)
  - COMMENTED: `ordering`
  - Resp: `res.data.message` toast; `res.data.data` = full tax-rate object (same shape as list row: replaces row on edit / unshift on create). Err `e.response.data.message`.
- base-filter name="taxRate", no keyword.

### tax-rates/Trashes.vue (110)
- **Trashes.vue:71-72** | GET | `tax_rate/trashed` | params `page: route.query.page || 1`. `res.data.data` -> `<TaxRate :item :trashed="true">`; `res.data.meta` -> base-pagination.

#### D. Realtime / push / i18n / storage
- Realtime: none (no pusher/socket/Echo/firebase/setInterval in scope).
- Storage: none (no localStorage/sessionStorage/cookie).
- Store: `useAppStore().getSettings` -> `settings.scale_menu_item` (menu-items/steps/Form.vue:622-624, gates the "scale" item type).
- Backend-driven i18n keys (backend strings used as `$t()` keys — the .NET backend must emit the exact same keys):
  - `$t(item.name)` for keys of `visibility`, `aggregators_visibility`, `order_types`, `order_type_aggregators`, `pos_order_type`, `item_lists` visibility/aggregator_visibility; also aggregator names `$t(aggregator.value.name)` (item-modifiers).
  - `$t(\`LABELS.${key}\`)` for `online_order_type` keys (`web_*`, `app_*`).
  - `$t(\`LABELS.${payment.type}\`)` for payment_method / aggregator_payment_method `type`.
  - `$t(item.amount_type)` ("value"/"percentage"), `$t(item.type)` (product type "regular"/"combo"/"scale").
  - `toast.success(t(res.data.message))` in food-icons (message used as i18n key; falls back to raw string).
- Date/time: no moment/dayjs in scope. Dates/times sent as whatever BaseDate emits (`from_day`, `to_day`, `from_time`, `to_time`, `availability_days[...]`). Read side: `deleted_at` shown raw; `availability_days.from_time/to_time` of sub-category parsed as 12h `"hh:mm AM|PM"`.
- Day ids: `sat, sun, mon, tue, wed, thu, fri`; `available_at` exchanged as JSON-string array.

#### E. Oddities
1. **menu-items/index.vue:262** `params.append("page", route.query.type || +route.query.page || 1)` — page becomes the type string when type filter set.
2. **menu-items/index.vue:267-276** sub-category filter sent as `category_id[i]`, category filter as `category[i]` (naming swapped/inconsistent). Filter options for sub-categories come only from the FIRST category (`all_sub_category/${category.data[0].id}`).
3. **item-modifiers/Form.vue:177-200** price grouping bug -> only last price per type survives on edit hydration (compare array to string).
4. **item-modifiers/Form.vue:84 & 96** price sent when `el.price == 0` -> empty string `""` passes (`""==0` true) so `prices[i][price]=""` is sent; menu-items/Form.vue sends price only if truthy (0 dropped). Inconsistent.
5. **menu-items/Form.vue:119** `combo_items[...]` sent for every product type, not just combo; key `productIDs` is camelCase. Combo edit of unsaved combo assigns `id = new Date().getTime()` -> timestamp sent as `combo_items[i][id]`.
6. **menu-items/steps/combo/ComboCard.vue** action-menu `name="product/combo"` with `:remove` -> server delete for combos (and for unsaved ones id is ""/timestamp).
7. **menu-items/steps/combo/Trashes.vue** is a dead copy of franchise-group trash page (calls `franchise_group/trashed`, `franchise_group`; uses undefined `toast`, `locale`, `FranchiseCard`).
8. **items/index.vue** is a mock page with hardcoded data; links to legacy `/menu/add-category`.
9. All 7 `Show.vue` files are identical dead copies importing non-existent `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue` (would fail to compile if routed/imported eagerly).
10. **modifiers-sub-group/index.vue** uses `toast` without importing it (import success/error toasts throw ReferenceError).
11. **payment-methods/index.vue**: always sends `is_active=1`; fallback `el.availability?.name` references wrong/undefined `el` (ReferenceError in setData if `complete_name` nullish); aggregator payment methods updated via `payment_method/{id}`; unsaved-chip remove uses `@remove` on a button (dead).
12. **order-discounts/steps/DiscountDetails.vue** & **item-discount/steps/DiscountDetails.vue**: undeclared identifiers `nameAr`, `nameEn`, `couponCode`, `maxNum`, `limitPerUser`, `minCost` resolve to DOM inputs via window named-access (`nameAr.value`).
13. **modifiers-group/Trashes.vue**: `@edit="openEdit(item)"` with `openEdit` undefined; COMMENTED mock data contains legacy dev host `https://saas.khlod.aait-d.com/storage/tenants/ezzat/images/tax_rates`.
14. **food-icons/Trashes.vue**: single `showArchive` flag renders a Restore modal for every row simultaneously (other Trashes use `itemToShow`).
15. **food-icons/index.vue**: no base-pagination although list endpoint is paginated (only first page visible unless `?page=` in URL). Same for Trashes pages of food-icons, item-discount, item-modifiers, menu-items, modifiers-group, modifiers-sub-group, order-discounts, surchargers (no pagination component) — only tax-rates/Trashes renders it.
16. **food-icons/index.vue:293** update URL uses `values.id` (works only because `id` is part of `:initial-values`). Same pattern in tax-rates (`values.id`).
17. **item-modifiers/steps/Form.vue**: cancel goes to `/menu-setup/modifiers-sub-group`; Carhop remove returns option to RuleBasedValue list; `removeItem` predicate is nonsense (`el.id && el.type == item.value.id && item.value.type`) — same nonsense in combo/index.vue removeItem.
18. **modifiers-sub-group/Trashes.vue** base-filter action routes to `/menu-setup/modifiers-group/form`.
19. Many edit GETs (`item_discount/{id}`, `item_modifier/{id}`, `product/{id}`, `order_discount/{id}`, `surcharge/{id}`) have NO `.catch` -> skeleton loader spins forever on error.
20. Direct property access without optional chaining (crash if backend returns null nested availability): `el.availability.id` in item-discount/Form, order-discounts/Form, surchargers/Form, tax-rates/index openEdit, payment-methods (`item?.availability.id`), menu-items/Form (aggregators_prices 2nd+ row, prices 2nd+ row, combo prices), modifiers-group uses only `complete_name` (no name fallback).
21. **menu-items/steps/Form.vue:1494** `JSON.parse(value.availability_days.available_at)` unguarded — sub-category objects returned by `all_sub_category/{id}` and `product/{id}.sub_category` MUST contain `availability_days` with a JSON-string `available_at`, else the form crashes; `from_time`/`to_time` must be `"hh:mm AM|PM"`.
22. `item_lists` response must use exact `type` strings `visibility`, `aggregator_visibility` (singular "aggregator", vs `aggregators_visibility` endpoint/field elsewhere), `categories`, `foodIcons` (camelCase), `taxRates`.
23. Field-name inconsistency between write and read: write `visibility`/`aggregators_visibility` as JSON strings; read them from separate GET endpoints (legacy COMMENTED code parsed `result.visibility`/`result.aggregators_visibility` JSON strings from the detail response).
24. Copy-paste base-filter names (`taxRate` on food icons, `subCategory` on surcharges) — matter only if base-filter uses name for placeholders.
25. order-discounts/Trashes shows `item.amount_value + ' ' + item.currency` even for percentage type (index uses '%').
26. Excel downloads: anchor without `download` attribute (file name from blob URL); no error handling.
27. Unused imports everywhere (TaxRate card, toast, yup, useField, Category card); dead `exportItme()` functions in 4 index pages.

#### COMMENTED-OUT calls / fields (not active)
- menu-items/index.vue:291-294 `Promise.all([axios.get("all_category"), axios.get("all_sub_category")])`
- menu-items/Form.vue:89 `frmData.append("tax_rate_id", values.value.taxRate)`; steps/Form.vue:99-137 tax-rate radio section using `assetsOptions.taxRates`.
- menu-items/index.vue:394/410 etc. `link.download = "feedback-clients"`
- modifiers-group/Form.vue:124-146 & modifiers-sub-group/Form.vue:125-146 parsing of `result.aggregators_visibility` / `result.visibility` (sub-group version with `JSON.parse`).
- modifiers-sub-group/steps/Form.vue:20-30 `<base-select url="all_modifier" :multiple="true">`
- item-modifiers/steps/Form.vue:38-54 `<SingleSelect>` availability block.
- item-modifiers/Trashes.vue:48-55 older action-menu.
- tax-rates/index.vue `ordering` field (input, schema, FormData).
- food-icons/index.vue `ordering` schema/initial value.

## Appendix C — source: `C-storesetup-settings-auth.md`

### Agent C notes — store-setup, settings, auth, profile, root views

Repo: D:\Ewan-Vue-Admin\Ewan-Vue-Admin (read-only). All HTTP below = global axios (baseURL {host}/api/dashboard) unless stated. NO apiV1/apiV2 usage anywhere in this scope.

#### HEADLINE FINDINGS
1. **The entire `src/views/company/store-setup/**` tree (37 files, 6,510 lines, 49 call sites) is NOT ROUTED.** `src/router/index.ts` has zero routes pointing at it (only stray breadcrumb strings in views/company/zones/Form.vue & Trashes.vue reference `/store-setup/...`). It is legacy POS-SaaS code (stores, KOT kitchens, printers, dine-in tables, subscriptions). A .NET rewrite does NOT need these endpoints for the current UI to work. They are still documented exhaustively below in case the routes get re-enabled.
2. **Roles/permissions are never loaded.** `store/auth.ts#setRolesSettings` (builds `{groups: Object.keys(roles), group_permissions: roles}` and writes localStorage `ewan_user_roles`) has ZERO live callers — its only caller `getPermissions()` (GET `permission_not_paginated`) is commented out, and Login.vue's `await appAuth.getPermissions()` is commented out. So `ewan_user_roles` is never written → `appAuth.getRoles` is null → every helper in utils/permissions.ts returns `true` and the router guard skips `meta.permission(s)` checks. Login response does NOT need to carry roles today.
3. **Login contract**: POST `login` JSON `{email, password}` → reads `res.data.data.token`, whole `res.data.data` (stored as `ewan_user_data`), `res.data.message`; on error reads `e.response.data.message`, `e.response.data.register_complete_step` (==1) and `e.response.data.token` (top level of the error body).
4. **Dashboard stats**: GET `statistics` (no params) → `res.data.data` iterated directly; each entry needs only `{title, count}` (title rendered raw & used as v-for key; count passed to `$n()`).
5. **web settings** is the only JSON (non-FormData) write besides login: POST `settings` echoes back every `{key,value}` key returned by GET `settings` as a flat JSON object.

#### A. Files read (78 files, 11,813 lines — every line read)
```
   213 views/auth/CheckCode.vue
   155 views/auth/Details.vue
   135 views/auth/EditPhone.vue
    98 views/auth/ForgetPassword.vue
   154 views/auth/Login.vue
   166 views/auth/Register.vue
   122 views/auth/ResetPassword.vue
   223 views/auth/Verify.vue
   322 views/company/store-setup/Form.vue
     9 views/company/store-setup/Home.vue
   139 views/company/store-setup/POS-waiting-time/index.vue
    68 views/company/store-setup/Show.vue
    89 views/company/store-setup/Trashes.vue
   368 views/company/store-setup/available-order-types/Form.vue
   131 views/company/store-setup/central-kitchen/index.vue
     3 views/company/store-setup/dine-in-areas/Home.vue
   165 views/company/store-setup/dine-in-areas/Trashes.vue
   483 views/company/store-setup/dine-in-areas/index.vue
   190 views/company/store-setup/dine-in-areas/tables/Circle.vue
   100 views/company/store-setup/dine-in-areas/tables/Rectangle.vue
   121 views/company/store-setup/dine-in-areas/tables/Square.vue
   221 views/company/store-setup/dine-in-tables/index.vue
   101 views/company/store-setup/index.vue
   214 views/company/store-setup/integration-settings/index.vue
   179 views/company/store-setup/kot-kitchen/Form.vue
   193 views/company/store-setup/kot-kitchen/Show.vue
   127 views/company/store-setup/kot-kitchen/Trashes.vue
     9 views/company/store-setup/kot-kitchen/home.vue
   175 views/company/store-setup/kot-kitchen/index.vue
    91 views/company/store-setup/kot-kitchen/steps/FoodItems.vue
   109 views/company/store-setup/kot-kitchen/steps/GeneralDetails.vue
    40 views/company/store-setup/list/Home.vue
   269 views/company/store-setup/list/Subscription.vue
   208 views/company/store-setup/list/index.vue
   275 views/company/store-setup/list/subscriptions.vue
   123 views/company/store-setup/printers/Trashes.vue
     7 views/company/store-setup/printers/home.vue
   256 views/company/store-setup/printers/index.vue
   143 views/company/store-setup/show/Details.vue
   154 views/company/store-setup/show/Subscription.vue
   167 views/company/store-setup/table-available/index.vue
   186 views/company/store-setup/token-screen/index.vue
   310 views/company/store-setup/work-times/annual-holidays/holidays.vue
   432 views/company/store-setup/work-times/index.vue
   333 views/company/store-setup/work-times/indexcopy.vue
   183 views/profile/Account.vue
    79 views/profile/Password.vue
   233 views/profile/Provider.vue
    70 views/profile/index.vue
   125 views/settings/about/Form.vue
     9 views/settings/about/Home.vue
   111 views/settings/about/index.vue
   180 views/settings/about/steps/Form.vue
   219 views/settings/cities/Form.vue
     9 views/settings/cities/Home.vue
   172 views/settings/cities/index.vue
   314 views/settings/countries/Form.vue
     9 views/settings/countries/Home.vue
   163 views/settings/countries/index.vue
   212 views/settings/districts/Form.vue
     9 views/settings/districts/Home.vue
   170 views/settings/districts/index.vue
    80 views/settings/index.vue
   117 views/settings/privacy/Form.vue
     9 views/settings/privacy/Home.vue
   111 views/settings/privacy/index.vue
   135 views/settings/privacy/steps/Form.vue
   117 views/settings/terms/Form.vue
     9 views/settings/terms/Home.vue
   113 views/settings/terms/index.vue
   137 views/settings/terms/steps/Form.vue
   480 views/settings/web-settings/index.vue
 11351 total
   21 views/402.vue
   40 views/403.vue
   17 views/Error.vue
  197 views/Home.vue
  162 views/Inputs.vue
   25 views/NotFound.vue
  462 total
```
Context files consulted (not in scope, read only for facts): src/router/index.ts (routes+guard), src/store/auth.ts, src/utils/fetchData.ts, src/utils/permissions.ts (settings const), src/components/cards/StaticsCard.vue (stat fields), src/components/inputs/BaseInput.vue (emits update:value), src/plugins/components.ts (BackError registration).
No binary assets in scope folders.

#### B. API call inventory (86 direct call sites: 49 store-setup [UNROUTED], 20 settings, 10 auth, 6 profile, 1 Home)
Format per file: `file:line` METHOD `url` | body/params | response paths read | errors. Line numbers are relative to src/views/<folder>.

#### RAW B entries (store-setup root)
### store-setup/Form.vue (create/edit store)
- :309 GET `all_brandCity/${id}` (id = brand_country id) | global axios | reads res.data.data -> cities options (BaseSelect: id/name). No error handler.
- :249 GET `store/${route.params.id}` | global axios | reads res.data.data: is_active, location_description, en.name, ar.name, brand_country?.id (getCities), brand_country.id (non-optional -> crash if null), brand_city.id (non-optional), franchise_group?.id, phone, time_zone, image (-> preview), lat, lng (coerced with unary + : may be string). catch -> loading false only.
- :231 POST `store` (create) or POST `store/${route.params.id}` with `_method=PUT` (edit) | FormData:
  is_active = +is_active (1/0); `ar[name]`, `en[name]`; phone (values.phoneNumber); logo (File, only if set); brand_country_id; lng; lat; location_description (only if truthy); time_zone (IANA tz string e.g. "Africa/Cairo" from Intl.supportedValuesOf); phone_code_id = values.phoneCode?.id (could append "undefined" string); franchise_group_id (only if set); brand_city_id.
  success: res.data.message toast, push /store-setup. error: e.response.data.message toast.
- indirect: base-select url="all_franchise_group" (franchiseGroup); base-phone url="all_brandCountry" (phone code select); base-select url="all_brandCountry" (country); base-file modalName="stores" modalType="image" (logo upload - see components agent).
- Map component emits set-location {lat,lng}.
### store-setup/index.vue (stores list)
- :84 GET `store` | no query params passed explicitly (base-pagination presumably changes route.query.page but fetchData never reads it -> pagination not wired!) | reads res.data.data (items), res.data.meta (paginator; meta.total used for count + decremented on remove).
- Renders StoreCard (components/cards/store/StoreCard.vue) with @remove(id) @reload — StoreCard makes calls (components agent).
- base-filter :keyword=false :inputs=[] -> add button routes /store-setup/form. `openEdit` referenced but undefined.
### store-setup/Trashes.vue
- :72 GET `store/trashed` | reads res.data.data, res.data.meta(.total). StoreCard with :trashed=true.
### store-setup/Show.vue — no calls; prop storeData; reads storeData.image, storeData[locale].name, storeData.id. Breadcrumb path /brand-settings (oddity).
### store-setup/show/Details.vue
- :136 POST `cancel_subscription/${id}` (id = item.subscription.id) | uses `axios` WITHOUT import (relies on global window.axios or ReferenceError) | reads res.data.data -> emit reload. Only rendered if subscription_type=='active' inside block v-if subscription_type != 'active' => dead/unreachable button.
- reads item: subscription_type ('active'/'no_subscription' strings), subscription (truthy), [locale].name, brand_country.name, brand_city.name, time_zone, phone_code_data?.image/.name/.phone_code, phone, lat, lng, location_description, id.
### store-setup/show/Subscription.vue
- :146 POST `cancel_subscription/${id}` (item.subscription.id) | global axios | no body | reads res.data.data (emit reload), res.data.message toast; emitter.emit("reload"). No catch.
- reads item.subscription_type ('no_subscription'|'active'), subscription_status (display string from backend), subscription.package.name, subscription.price, subscription.start_date / end_date (parsed with new Date(), displayed toLocaleDateString en-EG/ar-EG).
- router-link `/store-setup/${item.id}/subscriptions?store_id=${item.id}`.
### store-setup/available-order-types/Form.vue (store order-type toggles; route /store-setup/:id/available-order-types; props data, storeData from parent)
- :254 GET `available_order_type/${route.params.id}` (store id) | reads res.data.data.{id, has_pos, has_online}; then calls getPosTypes(result.id), getOnlineTypes(result.id) — NOTE: passes the available_order_type record id, not store id.
- :157 GET `pos_order_type` params {id: result.id, type: "store_settings"} | reads res.data.data as OBJECT map {<orderTypeName>: bool}; Object.entries -> {name,status}; label `$t(item.name)` (keys are i18n keys).
- :182 GET `online_order_type` params {id, type:"store_settings"} | res.data.data OBJECT map; keys containing "web_" -> website group, "app_" -> mobile application group; values compared `== true` (bool or 1). Labels `$t('LABELS.'+key)`.
- :145 POST `available_order_type` | FormData: has_pos (+bool → 1/0), has_online (1/0), pos_order_type = JSON.stringify({name: bool,...}), online_order_type = JSON.stringify({web_x: bool, app_y: bool...}), store_id = route.params.id | success res.data.message toast; error e.response.data.message. isLoading never set.
### store-setup/central-kitchen/index.vue (props storeData; reads storeData[locale].name)
- :111 GET `central_kitchen/${route.params.id}` | res.data.data may be null/falsy (handled); reads .store_as_central_kitchen (bool).
- :95 POST `central_kitchen` | FormData: store_as_central_kitchen (1/0), store_id | reads res.data.data.store_as_central_kitchen, res.data.message; error e.response.data.message.
### store-setup/dine-in-areas/index.vue (areas + tables floor view; route /store-setup/:id/dine-in-areas; query area_id, page)
- :360 GET `all_area` params {store_id: route.params.id} | reads res.data.data[].id, .name (name is single string, not localized object).
- :379 GET `table` params {store_id, page: route.query.page||1, area_id: route.query.area_id||""} | reads res.data.data[] (items: id, type 'square'|'circle'|'rectangle', table_num, num_of_chairs (number, used in v-for count and numeric compare), area.id), res.data.meta (paginator - never rendered). Refetch on any route.query change; auto-sets area_id to first area if none.
- :304 POST `table` (create) / POST `table/${initialValues.id}` + `_method=PUT` (edit) | FormData: num_of_chairs, table_num, type ('circle'|'square'|'rectangle'), area_id, is_active=1, store_id | res.data.message; error e.response.data.message.
- :328 POST `area` | FormData: name (single, non-localized; `en[name]` COMMENTED), is_active=1, store_id | res.data.message.
- base-filter name="taxRate" (oddity: wrong name, :inputs=[] so no filter request presumably).
### dine-in-areas/tables/Circle.vue / Square.vue / Rectangle.vue — presentational; read item.num_of_chairs, item.table_num.
### store-setup/dine-in-areas/Trashes.vue — COPY-PASTE of menu-setup food-icons trashes (wrong folder, breadcrumbs to /menu-setup/food-icons)
- :120 GET `food_icon/trashed` params {page: route.query.page||1} | reads res.data.data[] .image, [locale].name, [locale].desc, deleted_at (displayed raw), id; res.data.meta (.total--).
- indirect: action-menu :item name="food_icon" :restore=true; Restore :url=`food_icon/restore/${item.id}`. Imports unused TaxRate.
### store-setup/dine-in-tables/index.vue (QR list of tables; query page, keyword)
- :117 GET `table` params {store_id: route.params.id, page: route.query.page||1, keyword: route.query.keyword||""} | reads res.data.data[].id, .qr_code (full image URL – loaded into <img> and new Image(), printed in new window), .table_num; res.data.meta -> base-pagination.
- base-filter name="table" :keyword=true :inputs=[] (writes route.query.keyword). MultiSelect @print (local print only, no HTTP expected — check component).
### store-setup/integration-settings/index.vue (aggregator integration per store)
- :195 GET `store/${route.params.id}/aggregators-integration-setting` | reads res.data.data[] .is_active, .brand_id, .vendor_branch_id, .branch_id, .type (aggregator type string, rendered via $t(type) -> i18n key), .id.
- :181 POST `integration_setting` | FormData: `integration_setting[${index}][${key}]` for each key in {is_active, brand_id, vendor_branch_id, branch_id, type, id}; is_active sent as +value (1/0) always; other keys appended ONLY if truthy (so null id omitted on new; brand_id 0 omitted); plus store_id. res.data.message; error e.response.data.message.
### store-setup/kot-kitchen/Form.vue (route params id=store, kot_id)
- :155 GET `kot/${route.params.kot_id}` | reads res.data.data.ar.name, en.name, printer.id (non-optional), is_active, ar.desc, en.desc, products[] (passed to FoodItems as listProduct; .id mapped). NOTE bug: products.value set to array of ids, but submit reads products.value.products -> if user doesn't revisit step2, crash (undefined.map). No catch.
- :121 POST `kot` / POST `kot/${route.params.kot_id}` + `_method=PUT` | FormData: is_active (1/0), `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, printer_id, store_id, `products[${index}]` = product id | res.data.message; error e.response.data.message; push /store-setup/:id/kot-kitchens.
### store-setup/kot-kitchen/index.vue
- :151 GET `kot` | NO params at all (no store_id, page, status filter) though it watches route.query and has base-pagination + filter inputs (status 1/0/"", availabilities_tree). reads res.data.data[], res.data.meta(.total).
- kotCard (components/cards/kot-kitchen/kotCard.vue) url="kot" @remove @reload — indirect calls via card. base-filter name="kotKitchen" :keyword=false. BaseSideFilter never shown (filterLoader stays true).
### store-setup/kot-kitchen/Show.vue — COPY-PASTE of loyalty-program show (likely dead; breadcrumbs to /brand-settings/loyalty-program)
- :140 GET `loyal_program/${route.params.id}` params {keyword: route.query.keyword||"", page: +route.query.page||1} | reads res.data.data.id, res.data.data[locale].name, res.data.data (ProgramCardShow item), res.data.meta. Table items never populated (commented `items.value = res.data.data`).
- action-menu name="product" :show=true -> push /brand-settings/loyalty-cards/show/:id. Template reads code, brand_country.name, customer?.full_name, points.
### kot-kitchen/steps/FoodItems.vue
- :76 GET `all_category` | reads res.data.data[] (categories; passed to base-checkbox item: id + name presumably).
- indirect: base-checkbox secondUrl="products?category_id=" (component appends category id -> GET products?category_id=<id>; see components agent). Emits returned-data {products: [ids]}. props.data = product objects (.id).
### kot-kitchen/steps/GeneralDetails.vue — no direct calls; base-select url="printer/all" (printer_related_to). Emits {kotNameAr,kotNameEn,printer_related_to,descAr,descEn,is_active}.
### kot-kitchen/Trashes.vue
- :95 GET `kot/trashed` params {page: route.query.page||1, keyword: route.query.keyword||""} (no store_id) | res.data.data[], res.data.meta(.total). kotCard :trashed url="kot". Edit route typo `/kot-kitchen/form/` (singular) vs `/kot-kitchens/form/`.
### store-setup/list/Home.vue (parent wrapper for /store-setup/:id/* children; passes :store-data)
- :22 GET `store/${route.params.id}` | res.data.data -> pageData (storeData prop for all child screens) | error toast err.response.data.message. Refetch on route.path change.
### store-setup/list/index.vue (store settings hub /store-setup/:id) — no calls. reads storeData.image, [locale].name, subscription_type == "active" (else shows Popup forcing subscription), id. Inventory section links hardcoded to "/store-setup/1" (dead placeholders). Links: delivery-areas, kot-kitchens, printers, token-screen, central-kitchen, dine-in-areas, dine-in-tables, table-available, POS-waiting-time, work-times, available-order-types, integration-settings.
### store-setup/list/Subscription.vue (subscribe store to package)
- indirect: base-select url="packages" :custom-name=`${subscription_type}ly_price` -> option label field `monthly_price` / `yearly_price` (so packages response items must have monthly_price & yearly_price) custom-icon " $ ".
- :191 POST `subscribe` | FormData: package_id, store_id, type ("month"|"year") | reads res.data.data.id -> confirmPayment. Card fields (cardName, cardNumber, expDate, cvv) collected but NEVER SENT.
- :210 POST `subscribe_confirm` | FormData: subscription_id = res.data.data.id, transaction_id = HARDCODED "231231521522" (fake payment) | res.data.message; push /store-setup/:id/show. errors e.response.data.message.
- COMMENTED: GET `subscriptions/${route.params.id}` reading result.package.id, result.type.
- Cancel link hardcoded to "/store-setup/1". Card display hardcoded "**** **** **** 4244".
### store-setup/list/subscriptions.vue (store subscription history; query store_id, brand_id, status, keyword, page)
- :187 GET `subscriptions` params {status: route.query.status||"" (values "", paid, expired, cancelled, unpaid, pending), page, store_id: route.query.store_id||"", brand_id: route.query.brand_id||"", keyword} | reads res.data.data[].id, .start_date (new Date -> toLocaleDateString), .package.name, .price (+'$'), .status (-> $t(`STATUS.${status}`) and CSS class), .name (slot item.barnd - typo, no header so unused); res.data.meta.
- :234 GET `store/${route.query.store_id}/subscribes-excel-sheet` responseType blob (export; uses query store_id not params.id; "undefined" if missing) | link.click without download attr. Error: toast err.response.status.
- action-menu name="brand_country" :edit :archive (COPY-PASTE from countries; no actions header so not rendered) -> would DELETE/archive brand_country.
- COMMENTED: GET `report/${route.params.id}/client-feedbacks-excel-sheet`.
- method column hardcoded "cash".
### store-setup/POS-waiting-time/index.vue
- :92 GET `pos_waiting_time/${route.params.id}` | res.data.data nullable; reads .pos_waiting_time (minutes integer).
- :77 POST `pos_waiting_time` | FormData: pos_waiting_time, store_id | res.data.data.pos_waiting_time, res.data.message; error e.response.data.message.
### store-setup/printers/index.vue
- :139 GET `printer` | NO params (no store_id, no page) despite watching route.query & base-pagination | res.data.data[], res.data.meta(.total).
- :227 GET `printer/${printerId}` | res.data.data.name, .ip, .port.
- :200 POST `printer` / POST `printer/${printerId}` + `_method=PUT` | FormData: name, ip (validated IPv4), port (string), store_id | res.data.message; error e.response.data.message.
- printerCard (components/cards/printers/printerCard.vue) url="printer" @remove @reload @edit. Typo `:diabled` on save button.
### store-setup/printers/Trashes.vue
- :91 GET `printer/trashed` params {page, keyword} (no store_id) | res.data.data[], res.data.meta. printerCard :trashed url="printer".
### store-setup/table-available/index.vue
- :120 GET `table_available/${route.params.id}` | res.data.data nullable; reads .time_available (minutes).
- :105 POST `table_available` | FormData: time_available (form field time_remain), store_id | res.data.data.time_available, res.data.message.
### store-setup/token-screen/index.vue
- :135 GET `token_screen` params {store_id: route.params.id} | res.data.data nullable; reads .is_active, .id, .reset_start_num_daily, .token_number.
- :120 POST `token_screen` | FormData: token_number (only if truthy; 0 omitted), store_id, is_active (1/0), reset_start_num_daily (1/0) | res.data.data (same fields), res.data.message.
### store-setup/work-times/annual-holidays/holidays.vue (annual holidays table, embedded in work-times)
- :176 GET `holiday` params {store_id: route.params.id, page: route.query.page||1} | res.data.data[] .id, .[locale].name, .ar.name, .en.name, .from_day, .to_day (new Date() parse; displayed day+month en-GB/ar-EG), .is_active; res.data.meta (unused).
- :192 DELETE `holiday/${id}` | reads res.data.messages (PLURAL! -> t(undefined)) — oddity. catch silent.
- :273 POST `holiday` / POST `holiday/${values.id}` + `_method=PUT` | FormData: is_active (1/0), `ar[name]`, `en[name]`, from_day, to_day (value format from BaseDate with enable-time-picker — see components agent), store_id | reads res.data.message (passed through t()), res.data.data (full holiday object, replaces/unshifts row) | error e.response.data.message.
- indirect: global-switcher :id=item.id model="holidays" :holiday=true v-model:modalValue=item.is_active (components agent: toggles status for model "holidays").
### store-setup/work-times/index.vue (weekly work times + report schedule; embeds holidays.vue)
- :356 GET `work_time` params {store_id: route.params.id} | reads res.data.data[] .available_at (day codes: "sat","sun","mon","tues","wed","thurs","fri" — matched with ==), .is_active, .from_time, .to_time, .id ; AND **res.data.report_schedule** (TOP-LEVEL sibling of data, not inside data!). No catch (loader stuck on error).
- :341 POST `work_time` | FormData: report_schedule (time string from BaseDate time-picker, is24=false — format per BaseDate component), store_id, `work_times[${i}][available_at]`, `work_times[${i}][is_active]` (1/0), `work_times[${i}][id]` (only if exists), `work_times[${i}][from_time]`, `work_times[${i}][to_time]` (empty string "" when inactive & null) | reads res.data.data[] (same day objects via setData) , res.data.message. NOTE: response of POST does not re-read report_schedule.
- day code inconsistency: initialValues uses "tues" but unused `items` array uses "tue".
- Cancel <button> has no type inside form -> acts as submit (also triggers getData).
### store-setup/work-times/indexcopy.vue (LEGACY duplicate of work-times)
- :266 GET `work_time` params {store_id} | res.data.data (object/array iterated by Object.entries; .available_at), res.data.report_schedule (top-level).
- :250 POST `work_time` | FormData: report_schedule, store_id, `work_times[i][is_active]` (1/0), `work_times[i][id]` (if), `work_times[i][available_at]` + `work_times[i][from_time]` ONLY if from_time set, `work_times[i][to_time]` only if set (different encoding than index.vue). Day codes "tue" here vs "tues" in index.vue.
### ROUTING FACT: src/router/index.ts contains NO route for any views/company/store-setup/** file (grep "store-setup" in router -> 0 hits). Entire store-setup folder is ORPHANED / unreachable legacy (POS-era code, not Ewan e-commerce). Only references elsewhere: zones Form/Trashes (breadcrumb strings).

#### RAW settings
### settings/index.vue (/scope-settings hub; route meta permissions: allRoles.settings (group list) via includesSome(getRoles.groups,...))
- no calls. permission: checkRootPermission(settings) (settings imported from utils/permissions). Label mix-up: link /scope-settings/cities/all labelled LABELS.Districts and /districts/all labelled TITLES.Cities.
### settings/about/index.vue (route /scope-settings/about, meta permission ["pages","index"])
- :81 GET `about` params {page: route.query.page||1, keyword: route.query.keyword||""} | res.data.data[] (to TermsCard), res.data.meta (.total--).
- indirect: terms-card name="about" :item @remove @reload (TermsCard.vue in components — likely DELETE `about/${id}`; components agent). base-filter name="About" :keyword=false.
### settings/about/Form.vue (routes form, form/:id; perms ["pages","store"]/["pages","update"])
- :102 GET `about/${route.params.id}` | res.data.data.ar.title, en.title, ar.desc, en.desc, ar.slug, en.slug, ordering, images.ar, images.en (preview URLs -> base-file itemValue). No catch.
- :63 POST `about` / POST `about/${id}` + `_method=PUT` | FormData: `en[image]` (File, only if new file chosen), `ar[image]` (File, only if chosen), `ar[title]`, `en[title]`, `ar[slug]`, `en[slug]`, `ar[desc]`, `en[desc]` (Quill HTML), ordering | res.data.message -> push /scope-settings/about; error e.response.data.message.
- NOTE: request uses `ar[image]` but response exposes `images.ar` / `images.en`.
### settings/about/steps/Form.vue — child form; base-file :returnFile=true accept png/webp/jpeg (no upload request expected when returnFile - components agent to confirm). Cancel link goes to /scope-settings/terms (copy-paste bug). arrangedArray undefined (dead branch).
### settings/cities/index.vue (route /scope-settings/cities/all, perm ["cities","index"]) — NOTE UI labels this "Districts" in hub
- :134 GET `cities` params {page: route.query.page||1, country_id: route.query.country_id ?? "", keyword: route.query.keyword ?? ""} | res.data.data[] .name (column city), .is_shapping (TYPO field name, truthy -> yes/no), .shipping_price (raw column), .postal_code (raw column), .country?.name, .is_active (switcher slot exists but no header -> not rendered), .id; res.data.meta.
- indirect: global-switcher :id model="cities" (not rendered, header commented); action-menu :edit :remove name="cities" -> DELETE `cities/${item.id}` (components agent). base-filter name="Cities" :keyword=true :inputs=[] (country filter COMMENTED: url "countries" name country_id). useAppStore imported unused.
### settings/cities/Form.vue (perms store/update)
- indirect: base-select url="countries" (country select; id/name).
- :192 GET `cities/${route.params.id}` | res.data.data.ar.name, en.name, ar.slug, en.slug, postal_code, country.id (non-optional), is_shapping (TYPO), short_name, shipping_price, id. No catch.
- :157 POST `cities` / POST `cities/${values.id}` + `_method=PUT` (id from initialValues.id carried in form values) | FormData: `ar[name]`, `en[name]`, `ar[slug]`, `en[slug]`, short_name (only if initialValues.shortName truthy — BUG: on create the typed value lives in values.shortName, never sent), shipping_price (only if truthy; 0 not sent), country_id, postal_code, is_shipping (1/0; note request key is_shipping vs response is_shapping) | res.data.message; push /scope-settings/cities/all; error e.response.data.message.
- COMMENTED: lng/lat appends, Map.
### settings/countries/index.vue (perm ["countries","index"])
- :126 GET `countries` params {page, keyword: route.query.keyword ?? ""} | res.data.data[] .image (flag URL, small-details-card), .name (localized single string), .phone_number_limit, .phone_code (rendered `+${phone_code}`), .short_name, .nationality, .currency (all plain strings, current locale), .is_active (slot exists, header commented), .id; res.data.meta.
- indirect: global-switcher :id model="brand_countries" (NOTE: model name brand_countries, not countries; not rendered since no header); action-menu :edit :remove name="countries" -> DELETE `countries/${id}`. base-filter name="Countries" :keyword=true :inputs=[].
### settings/countries/Form.vue
- :279 GET `countries/${route.params.id}` via utils/fetchData.ts (thin wrapper `axios.get(url, params)` — global axios) | res.data.data.ar.name, en.name, ar.slug, en.slug, en.currency, ar.currency, en.nationality, ar.nationality, short_name, phone_code, continent (string id: africa|asia|europe|south_america|north_america|australia), image (preview URL), phone_number_limit, id. No catch.
- :244 POST `countries` / POST `countries/${values.id}` + `_method=PUT` | FormData: `ar[name]`, `en[name]`, `ar[slug]`, `en[slug]`, `ar[nationality]`, `en[nationality]`, `ar[currency]`, `en[currency]`, continent, short_name, phone_code, phone_number_limit, image (File, only if new; base-file :return-file=true) | res.data.message; push /scope-settings/countries/all; error e.response.data.message.
- COMMENTED: is_active switch/append, shortNameEn, national_id_limit. Cancel link to /scope-settings/countries (redirects to /all).
### settings/districts/index.vue (perm ["districts","index"]) — hub labels it "Cities"
- :132 GET `districts` params {page, keyword: route.query.keyword ?? ""} (city_id COMMENTED) | res.data.data[] .name, .city?.name, .city?.country?.name (slot; header commented), .postal_code, .is_active (slot not rendered), .id; res.data.meta.
- indirect: global-switcher :id :url=`districts/${item.id}/toggle-active-item` (custom URL prop; not rendered); action-menu :edit :remove name="districts" -> DELETE `districts/${id}`. COMMENTED filter url "cities-without-paginated" name city_id. base-filter name="Districts" keyword.
### settings/districts/Form.vue
- indirect: base-select url="cities_without_pagination" :filter="[]" (city). COMMENTED base-select url="countries".
- Map component canDraw -> setPath(coordinates[] {lat,lng}) polygon.
- :183 GET `districts/${route.params.id}` | res.data.data.ar.name, en.name, ar.slug, en.slug, city.id (non-optional), postal_code, short_name, area[] ({lat,lng} polygon; may be empty), id. No catch.
- :148 POST `districts` / POST `districts/${values.id}` + `_method=PUT` | FormData: `ar[name]`, `en[name]`, `ar[slug]` = values.nameAr (BUG: slug fields ignored, name sent as slug), `en[slug]` = values.nameEn, city_id, postal_code, short_name (only if initialValues.shortName — same create-mode bug as cities), `area[${i}][lat]`, `area[${i}][lng]` (polygon points; default single {0,0} point when none drawn) | res.data.message; push list; error e.response.data.message.
### settings/privacy/index.vue (perm ["pages","index"])
- :81 GET `privacy` params {page, keyword: route.query.keyword||""} | res.data.data[] -> TermsCard, res.data.meta(.total--).
- indirect: terms-card name="privacy" (components agent: likely DELETE `privacy/${id}`). base-filter name="Privacy Policy" :keyword=false.
### settings/privacy/Form.vue
- :96 GET `privacy/${route.params.id}` | res.data.data.ar.title, en.title, ar.desc, en.desc, ar.slug, en.slug, ordering. No catch.
- :57 POST `privacy` / POST `privacy/${id}` + `_method=PUT` | FormData: `ar[title]`, `en[title]`, `ar[slug]`, `en[slug]`, `ar[desc]`, `en[desc]` (Quill HTML), ordering | res.data.message -> push /scope-settings/privacy; error e.response.data.message. (no images)
### settings/privacy/steps/Form.vue — child form; no calls; cancel link to /scope-settings/terms (copy-paste).
### settings/terms/index.vue (perm ["pages","index"])
- :83 GET `terms` params {page, keyword} | res.data.data[] -> TermsCard; res.data.meta(.total--). terms-card name="terms".
### settings/terms/Form.vue
- :96 GET `terms/${route.params.id}` | res.data.data.ar.title, en.title, ar.desc, en.desc, ar.slug, en.slug, ordering.
- :57 POST `terms` / POST `terms/${id}` + `_method=PUT` | FormData: `ar[title]`, `en[title]`, `ar[slug]`, `en[slug]`, `ar[desc]`, `en[desc]`, ordering | res.data.message -> push /scope-settings/terms.
### settings/terms/steps/Form.vue — identical structure to privacy/steps; no calls.
### settings/web-settings/index.vue (route /scope-settings/settings, perm ["settings","index"])
- :440 GET `settings` | res.data.data = ARRAY of {key, value} pairs; every pair assigned initialValues[el.key] = el.value (so ANY key the backend returns is echoed back on save). Expected keys used by UI: app_percentage, vat_percentage, vat_price, min_provider_wallet, max_charge, shipping_on, description_location, phone, facebook, twitter, instagram, youtube, snapchat, tik_tok, pinterest, whatsapp, lat, lng (+ email in initialValues, unused field). No catch (loader stuck).
- :426 POST `settings` | **JSON body** (not FormData) = the whole reactive initialValues object: {email, phone, app_percentage, min_provider_wallet, max_charge, facebook, instagram, lat, lng, whatsapp, pinterest, tik_tok, youtube, twitter, snapchat, description_location, vat_percentage, vat_price, shipping_on, ...+ every other key returned by GET}. Values: strings from inputs (BaseInput emits update:value with $event.target.value) — numeric fields sent as strings once edited, as whatever type GET returned otherwise; lat/lng numbers from Map. phone initial null. | res.data.message; push /scope-settings; error e.response.data.message.
- checkPermission imported; commented `checkPermission('settings','store')` for save button (COMMENTED) and `checkPermission("settings","index")` around getData (COMMENTED). Cancel link -> /brand-settings (non-existent route; falls to NotFound).
- COMMENTED fields: website_title_en/ar, email, linkedin, locationInformation_en/ar, footer_desc_en/ar, google_play, app_store, meta_title_*, meta_desc_*, keywords_*.

#### RAW auth
### auth/Login.vue (route /auth/login, meta guest)
- :94 POST `login` | **JSON body** = VeeForm values = {email, password} (only those two fields are registered; TS type `schem` mentions phoneCode/phoneNumber but phone input is COMMENTED). global axios -> {host}/api/dashboard/login.
- Success reads: res.data.data.token (string), res.data.data (whole user object), res.data.message.
  - localStorage.setItem("token_ewan", res.data.data.token)
  - localStorage.setItem("ewan_user_data", JSON.stringify(res.data.data))
  - axios.defaults.headers.common.Authorization = `Bearer ${token}`
  - appAuth.token = token; appAuth.userData = res.data.data; appStore.is_auth = `Bearer ${token}`
  - COMMENTED: `await appAuth.getPermissions()`, `appAuth.user_type = res.data.data.user_type`.
  - lastPage: reads localStorage "lastPage"; if set -> removeItem + full reload `location.href = lastPage`; else router.push("/") + removeItem.
  - **NO ewan_user_roles written; setRolesSettings NOT called** (see store/auth.ts note below).
- Error reads: e.response.data.message (toast); e.response?.data?.register_complete_step == 1 -> localStorage "token_ewan_register" = e.response.data.token (top-level on error body), set axios Authorization header, location.href="/auth/details".
- COMMENTED: base-phone url="countries"; forgot-password link; register link.
### store/auth.ts facts (for context)
- state.roles = JSON.parse(localStorage "ewan_user_roles"); getRoles getter.
- setRolesSettings(roles) builds {groups: Object.keys(roles), group_permissions: roles} where roles is an object map {<control>: [<permission>,...]} and writes localStorage "ewan_user_roles". It was fed by COMMENTED getPermissions(): GET `permission_not_paginated` -> res.data.data. **setRolesSettings has ZERO live callers in src** -> ewan_user_roles never set -> getRoles null -> utils/permissions helpers all return true and router guard permission checks are skipped (every authenticated admin sees everything).
- getProfile(): GET `profile` -> userData=res.data.data, user_type=res.data.data.user_type (called from layouts/default/Default.vue onMounted).
- logout(): removes ewan_user_data, token_ewan, ewan_user_roles; Authorization=null; push /auth/login.
- plugins/axios.ts & api.ts write localStorage "lastPage" = current route path (on 401 presumably) — consumed by Login.
### auth/ForgetPassword.vue (route /auth/forget-password)
- indirect: base-phone url="countries" phoneCode="phoneCode" (phoneCode value object with .id).
- :80 POST `forgot_password` | FormData: phone, country_id (= phoneCode.id) | res.data.message | sessionStorage set "phone", "country_id" -> push /auth/check-code | error e.response.data.message.
### auth/ResetPassword.vue (route /auth/reset-password, name changePassword)
- reads sessionStorage "phone", "country_id", "verifyCode"; redirects to /auth/forget-password if none, /auth/verify if no verifyCode.
- :82 POST `reset_password` | FormData: phone, password, country_id, code (= sessionStorage verifyCode) | res.data.message shown in notify modal; removes the 3 sessionStorage keys; push /auth/login after 3s | error e.response.data.message.
### auth/CheckCode.vue (route /auth/check-code; forgot-password OTP step)
- reads sessionStorage "phone", "country_id" (if both missing -> push /auth/register).
- :118 POST `check_code` | FormData: code (4-char OTP, letter-numeric), phone, country_id | res.data.message | sessionStorage set "verifyCode"=code -> push /auth/reset-password | error e.response.data.message.
- :149 POST `resend_code` | FormData: phone, country_id | res.data.message.
- countdown setInterval 60s (local only). changePhone dead (button commented); assigns to computed (no-op).
### auth/Verify.vue (route /auth/verify; registration OTP step)
- :119 POST `verify` | FormData: code, phone, country_id | reads res.data.data.token, res.data.message | removes sessionStorage phone/country_id/verifyCode; sets axios Authorization Bearer token; localStorage "token_ewan_register" = token; push /auth/details | error e.response.data.message.
- :156 POST `resend_code` | FormData: phone, country_id | reads res.data.data.token (sets Authorization header — assumes resend returns token in data!), res.data.message.
- Edit phone button -> /auth/edit-phone.
### auth/Register.vue (route /auth/register; links to it are commented on Login, but route live)
- indirect: base-phone url="countries" phoneCode="phoneCode" :regularPhone.
- :117 POST `first_step_for_register` | FormData: email (APPENDED TWICE — duplicate key), password, full_name, phone, country_id (= phoneCode.id) | res.data.message | sessionStorage "phone","country_id" -> push /auth/verify | error e.response?.data?.message. COMMENTED: token_ewan / ewan_user_data storage, Cookies SAAS_DASHBOARD_LANG.
### auth/EditPhone.vue (route /auth/edit-phone)
- indirect: base-phone url="countries".
- :94 POST `edit_number` | FormData: phone, country_id (phoneCode.id), old_phone (sessionStorage phone), old_country_id (sessionStorage country_id) | res.data.message | sessionStorage updated -> push /auth/verify. COMMENTED token storage.
### auth/Details.vue (route /auth/details; registration step 2 "store details")
- indirect selects: base-phone url="countries"; base-select url="categories" :multiple=true (values = OBJECTS, uses item.id); base-select url="countries" (country); base-select :url=`country/${country}/cities` (dynamic); base-select :url=`city/${city}/districts` (dynamic).
- :119 POST `second_step_for_register` with explicit header `Authorization: Bearer ${localStorage token_ewan_register}` (overrides interceptor token) | FormData: store_name, location_description, email, country_id (= values.country), city_id, district_id, phone, country_id AGAIN (= phoneCode.id; duplicate key — PHP keeps last => phone country wins), `category_id[${index}]` = item.id | res.data.message -> push /auth/login; removes token_ewan_register | error e.response.data.message. COMMENTED category_id single append.

#### RAW profile
### profile/index.vue (layout /profile; nav: account, reset-password; provider link COMMENTED)
- :55 POST `logout` with explicit `baseURL: import.meta.env.VITE_BASE_URL` (same as global default -> {host}/api/dashboard/logout), no body | res.data.message toast; appAuth.logout() (clears token_ewan, ewan_user_data, ewan_user_roles) | on error only if err.response?.status == 401 -> appAuth.logout() (other errors: user stays logged in).
### profile/Account.vue (route /profile)
- :134 GET `profile` | reads res.data.data.full_name, .email, .gender ("male"|"female"), .phone, .country (OBJECT passed to base-phone v-model:phone_code — must contain .phone_code), .image ?? .avatar (preview URL) | localStorage "ewan_user_data" = JSON.stringify(res.data.data); appAuth.userData = result. No catch.
- :107 POST `update_profile` | FormData: avatar (File, only if new; base-file modalName="users" modalType="image" :returnFile=true), full_name, phone, phone_code (= values.phoneCode.phone_code — the NUMERIC CODE, not an id), email, gender | reads res.data.message, res.data.data.full_name, .email, .gender, .phone, .phone_code (assigned to phoneCode — scalar here vs object from GET; inconsistency), .avatar; appAuth.userData = result (localStorage NOT updated after save) | error e.response.data.message. COMMENTED `_method=PUT`.
- indirect: base-phone url="countries".
### profile/Password.vue (route /profile/reset-password)
- :59 POST `change_password` | FormData: password (= old password oPassword), new_password, new_password_confirmation | res.data.message | error e.response.data.message. COMMENTED `_method=put`.
### profile/Provider.vue (route /profile/provider — routed but nav link COMMENTED; reachable by URL)
- :180 GET `provider_data` | reads res.data.data.store_name, .email, .location_description, .city?.id, .district?.id, .categories[].id (ARRAY), .phone, .country (object with .id & .phone_code), .is_open, .image ?? .avatar | localStorage "ewan_data" = JSON (unique key, only written here, never read in my scope); appAuth.providerData = result. No catch.
- :149 POST `provider_data` | FormData: image (File, if new), store_name, location_description, email, city_id, district_id, `category_ids[${index}]` = item.id (NOTE: here `category_ids` vs Details.vue `category_id`; and items assumed OBJECTS though GET pre-fills with plain ids -> item.id undefined on unedited submit), phone, phone_code (= phoneCode.phone_code), country_id (= phoneCode.id), is_open (1/0) | reads res.data.data.store_name, email, location_description, city?.id, district?.id, category?.id (singular! vs categories[] on GET), phone, country?.id, avatar, is_open; res.data.message.
- indirect selects: base-phone url="countries"; base-select url="categories" multiple; base-select :url=`country/${phoneCode?.id}/cities`; base-select :url=`city/${city}/districts`.

#### RAW root views
### Home.vue (route "/" name dashboard, meta auth)
- :164 GET `statistics` | NO query params (dateFilter watch pushes route.query.date but getStatistics ignores it; date picker COMMENTED anyway) | res.data.data -> statistics; template `v-for="item in statistics" :key="item.title"` -> StaticsCard :data=item. So res.data.data must be an ARRAY (or object of objects) of stat entries, each with EXACTLY: `title` (display string, already localized by backend — rendered raw, also used as v-for key so must be unique) and `count` (number; rendered `$n(count)` -> must be numeric; falsy -> 0). No other fields read (route/value/percentage/level/past_week/this_week are COMMENTED in StaticsCard). catch -> loader off.
- local `items` reactive (revenues{title,count,past_week,this_week}, orders{title,past_week,this_week}; COMMENTED wholesale_users, providers) is DEAD (never rendered); COMMENTED mapping loop over res.data.data keys with past_week/this_week.
- COMMENTED sections reading statistics.most_sold_clients[].image/.name/.created_at/.total_orders, statistics.products, statistics.stories, LineChart, "SAR".
### 402.vue (route /402 name too-many-requests — but content = "Access Denied"; interceptor sends 403 here) — no calls; link to name dashboard.
### 403.vue (route /403 name not-authorized — content = "too many requests"; interceptor sends 402/429 here) — no calls; 60s setInterval countdown then router.back(). (Names/contents swapped vs filenames.)
### Error.vue — not routed; registered globally as <BackError> in plugins/components.ts; used by deals/index, deals/Show, products/Show, stories/Show when error.status == 500. No calls.
### NotFound.vue — catch-all route "/:pathMatch(.*)*" (inside default layout). No calls.
### Inputs.vue — NOT routed, not imported anywhere (dev playground). base-file without returnFile (BaseFile default behaviour - components agent: may upload to VITE_GENERAL_URL /general). No direct calls.

### B.1 Consolidated endpoint table (LIVE = routed screens only)
| Method | URL | Body | Used by |
|---|---|---|---|
| POST | `login` | JSON {email,password} | auth/Login |
| POST | `first_step_for_register` | FD email(x2),password,full_name,phone,country_id | auth/Register |
| POST | `verify` | FD code,phone,country_id | auth/Verify |
| POST | `resend_code` | FD phone,country_id | auth/Verify, auth/CheckCode |
| POST | `edit_number` | FD phone,country_id,old_phone,old_country_id | auth/EditPhone |
| POST | `second_step_for_register` | FD store_name,location_description,email,country_id(x2),city_id,district_id,phone,category_id[i]; header Bearer token_ewan_register | auth/Details |
| POST | `forgot_password` | FD phone,country_id | auth/ForgetPassword |
| POST | `check_code` | FD code,phone,country_id | auth/CheckCode |
| POST | `reset_password` | FD phone,password,country_id,code | auth/ResetPassword |
| POST | `logout` | none (explicit baseURL VITE_BASE_URL) | profile/index |
| GET | `profile` | — | profile/Account (+ store/auth getProfile) |
| POST | `update_profile` | FD avatar?,full_name,phone,phone_code,email,gender | profile/Account |
| POST | `change_password` | FD password,new_password,new_password_confirmation | profile/Password |
| GET/POST | `provider_data` | FD image?,store_name,location_description,email,city_id,district_id,category_ids[i],phone,phone_code,country_id,is_open | profile/Provider |
| GET | `statistics` | — | Home |
| GET | `countries` ?page&keyword | — | settings/countries/index |
| GET | `countries/{id}` | — | settings/countries/Form |
| POST | `countries` / `countries/{id}`+_method=PUT | FD ar/en[name,slug,nationality,currency],continent,short_name,phone_code,phone_number_limit,image? | settings/countries/Form |
| GET | `cities` ?page&country_id&keyword | — | settings/cities/index |
| GET | `cities/{id}` | — | settings/cities/Form |
| POST | `cities` / `cities/{id}`+PUT | FD ar/en[name,slug],short_name?,shipping_price?,country_id,postal_code,is_shipping | settings/cities/Form |
| GET | `districts` ?page&keyword | — | settings/districts/index |
| GET | `districts/{id}` | — | settings/districts/Form |
| POST | `districts` / `districts/{id}`+PUT | FD ar/en[name,slug],city_id,postal_code,short_name?,area[i][lat],area[i][lng] | settings/districts/Form |
| GET | `about` / `terms` / `privacy` ?page&keyword | — | settings/{about,terms,privacy}/index |
| GET | `about/{id}` / `terms/{id}` / `privacy/{id}` | — | Form pages |
| POST | `about`,`terms`,`privacy` (+`/{id}` & _method=PUT) | FD ar/en[title,slug,desc],ordering (+ about: ar[image]?,en[image]?) | Form pages |
| GET | `settings` | — | settings/web-settings |
| POST | `settings` | JSON flat object of all setting keys | settings/web-settings |
Indirect (via shared components, verify in components agent): BaseSelect/BasePhone urls `countries`, `categories`, `cities_without_pagination`, `country/{id}/cities`, `city/{id}/districts`; action-menu DELETE names `countries`,`cities`,`districts`; global-switcher model `cities`, `brand_countries`, url `districts/{id}/toggle-active-item` (these switchers sit in columns whose headers are commented → not rendered); TermsCard name `about`/`terms`/`privacy`; BaseFile modalName `users` (Account/Provider, returnFile=true).
UNROUTED store-setup endpoints (not needed by live UI): store, store/{id}, store/trashed, all_brandCity/{id}, all_franchise_group, all_brandCountry, available_order_type(/{id}), pos_order_type, online_order_type, central_kitchen(/{id}), all_area, area, table(/{id}), food_icon/trashed, food_icon/restore/{id}, store/{id}/aggregators-integration-setting, integration_setting, kot(/{id}), kot/trashed, all_category, products?category_id=, printer/all, printer(/{id}), printer/trashed, loyal_program/{id}, packages, subscribe, subscribe_confirm, subscriptions, store/{id}/subscribes-excel-sheet, cancel_subscription/{id}, pos_waiting_time(/{id}), table_available(/{id}), token_screen, holiday(/{id}) incl DELETE, work_time, global-switcher model holidays.

### B.2 Response envelope assumptions (all screens)
- Success: `res.data.message` (string, toasted), `res.data.data` (object or array), lists use `res.data.meta` handed whole to `<base-pagination :item>` and `meta.total` decremented locally on remove → meta must contain `total` (plus whatever BasePagination reads).
- Error: `e.response.data.message` everywhere (no field-level `errors[...]` reading in this scope). Most `.catch` access `e.response.data` without optional chaining → a network error/no response throws.
- Localized entity shape for edit forms: `{ ar: {name|title, slug, desc, nationality, currency}, en: {...} }` alongside a flat current-locale `name` used in list tables (countries/cities/districts index read `item.name`, `item.country.name`, `item.city.name`).
- Booleans are sent as `1`/`0` via unary `+` in FormData; read back as truthy values (`is_shapping`, `is_active`, `is_open`).
- Edit = POST to `{resource}/{id}` with FormData `_method=PUT` (Laravel method spoofing) — .NET must accept POST+_method override or equivalent.

#### C. Per screen / component (business purpose, permissions, route inputs)
LIVE (routed):
- **Home.vue** `/` (meta auth) — dashboard tiles: GET statistics → StaticsCard {title,count}. No permission checks.
- **settings/index.vue** `/scope-settings` — hub; route meta `permissions: allRoles.settings` = ["countries","cities","settings","pages","blogs","districts"] (includesSome on getRoles.groups — inert since roles null); template `checkRootPermission(settings)`.
- **settings/countries/index** perm ["countries","index"]; **Form** create ["countries","store"], edit ["countries","update"] — manage countries (flag image, phone code, phone length limit, continent, nationality/currency AR/EN).
- **settings/cities/index & Form** perms ["cities","index"/"store"/"update"] — cities with shipping availability/price & postal code (hub card labelled "Districts").
- **settings/districts/index & Form** perms ["districts",...] — districts with drawn polygon area (hub card labelled "Cities").
- **settings/about|terms|privacy index & Form** perms ["pages","index"/"store"/"update"] — CMS pages (title/slug/desc AR/EN + ordering; About also AR/EN image). Child steps/Form.vue emits `returned-data` to parent which posts.
- **settings/web-settings** `/scope-settings/settings` perm ["settings","index"] — global platform settings (app %, VAT %, VAT price, min provider wallet, max charge, shipping_on, location text, phone, socials, map lat/lng).
- **auth/** (meta guest): Login (email+password), Register → Verify (OTP) → Details (store details step 2) flow; EditPhone; ForgetPassword → CheckCode (OTP) → ResetPassword. Login only links nowhere else (register/forgot links commented) but routes are live.
- **profile/index** `/profile` (layout + logout), **Account** (admin profile edit), **Password** (change password), **Provider** `/profile/provider` (provider/store data; nav link commented).
- **402.vue** `/402` "Access Denied" (target of 403 responses & failed permission guard); **403.vue** `/403` "Too many requests" with 60s countdown → router.back (target of 402/429). **NotFound.vue** catch-all. **Error.vue** global `<BackError>` for status 500 in deals/products/stories.
UNROUTED: all store-setup screens (store CRUD & trash, store hub with subscription popup, subscribe/payment, subscription history+excel export, available order types, central kitchen, dine-in areas/tables floor plan, QR tables print, integration (aggregator) settings, KOT kitchens CRUD/trash (+copy-paste loyalty Show), printers CRUD/trash, POS waiting time, table-available time, token screen, weekly work times + annual holidays). Inputs.vue (dev playground) unrouted.
Emitted events relevant to data flow: settings steps/Form `returned-data`; kot steps `returned-data`; store-setup show/Details & show/Subscription `reload` (+ global `emitter.emit("reload")`); store/kot/printer cards `remove(id)`/`reload`.

#### D. Realtime / push / i18n / storage
- No pusher/socket.io/firebase/Echo/websocket in scope. Timers: setInterval 60s countdowns in auth/CheckCode, auth/Verify, 403.vue (UI only, no polling). `emitter` (mitt global) used in store-setup/show/Subscription.
- **localStorage written**: `token_ewan` (Login), `ewan_user_data` (Login = full login `data`; profile/Account GET = full profile `data`), `token_ewan_register` (Login on register_complete_step==1 error; Verify success; removed by Details success), `ewan_data` (profile/Provider GET — write-only), `lastPage` (written by plugins/axios.ts & api.ts; read+removed by Login → `location.href=lastPage`). `ewan_user_roles` only written by never-called setRolesSettings; removed on logout.
- **localStorage removed** on logout (store/auth): ewan_user_data, token_ewan, ewan_user_roles.
- **sessionStorage**: `phone`, `country_id` (Register, EditPhone, ForgetPassword set; Verify/ResetPassword remove), `verifyCode` (CheckCode sets; ResetPassword reads+removes; Verify removes).
- axios.defaults.headers.common.Authorization mutated by Login, Login-error (register token), Verify (verify & resend), store logout (null). Details.vue passes explicit per-request Authorization header.
- i18n oddities (backend-driven keys): available-order-types uses `$t(item.name)` / `$t('LABELS.'+key)` / `$t('TITLES.'+item.title)` on backend map keys (web_*/app_* order types); integration-settings `$t(field.value.type)` (aggregator type); subscriptions `$t('STATUS.'+item.status)`; holidays toast `t(res.data.message)` and `t(res.data.messages)`. Dashboard stat `title` is displayed raw (backend must localize via Accept-language). Cookie `SAAS_DASHBOARD_LANG` only in COMMENTED code.

#### E. Oddities
- store-setup tree entirely unrouted (see headline). Within it: dine-in-areas/Trashes.vue is a copy of food-icons trash (GET food_icon/trashed); kot-kitchen/Show.vue is a copy of loyalty program show (GET loyal_program/{id}); list/subscriptions.vue action-menu name="brand_country" copy-paste; work-times/indexcopy.vue legacy duplicate with different FormData encoding and day code "tue" vs "tues".
- store-setup/show/Details.vue calls `axios.post` without importing axios.
- Pagination not wired: store-setup index/printers/kot index GET without page/store_id params despite pagination UI.
- `res.data.report_schedule` read at TOP LEVEL (sibling of data) in work_time GET.
- holidays DELETE reads `res.data.messages` (plural).
- Fake payment: subscribe_confirm sends hardcoded transaction_id "231231521522"; card fields never sent; hardcoded "/store-setup/1" links.
- cities: response field typo `is_shapping` (read in list & form) vs request `is_shipping`. cities/districts Form send `short_name` from `initialValues.shortName` → never sent on create. districts Form sends name as slug (`ar[slug]`=nameAr, `en[slug]`=nameEn) ignoring slug inputs. cities shipping_price 0 not sent.
- countries list global-switcher model="brand_countries" (vs resource `countries`); switchers & is_active columns not rendered (headers commented).
- about Form: request `ar[image]`/`en[image]` vs response `images.ar`/`images.en`. Cancel links in about/privacy steps point to /scope-settings/terms. web-settings cancel → `/brand-settings` (no such route → NotFound).
- settings hub labels swapped: cities link titled "Districts", districts link titled "Cities".
- web-settings POST echoes every key from GET (backend must tolerate unknown/extra keys and string-typed numerics).
- Register appends `email` twice; Details appends `country_id` twice (address country then phone country — PHP keeps last). Details uses `category_id[i]`, Provider uses `category_ids[i]`; Provider POST response read as `category?.id` (singular) vs GET `categories[]`.
- Verify resend reads `res.data.data.token` from `resend_code` (CheckCode's resend does not) — resend_code response must include data.token for the register flow.
- profile/Account: phoneCode set from GET `country` (object) but from POST response `phone_code` (scalar) — subsequent submit reads `.phone_code` of a scalar → undefined. Update does not refresh localStorage ewan_user_data.
- profile/index logout: only clears local session if logout API succeeds or returns 401.
- 402.vue/403.vue content swapped relative to their names (402 file = Access Denied; 403 file = Too Many Requests) — matches interceptor mapping (403→/402, 402/429→/403).
- Home.vue: dateFilter watcher pushes `?date=` but stats request ignores it; dead `items` object.
- Login TS type mentions phoneCode/phoneNumber but only email/password are sent.
- COMMENTED calls (not executed): GET `permission_not_paginated` (store/auth getPermissions); GET `subscriptions/{id}` (store-setup list/Subscription); GET `report/{id}/client-feedbacks-excel-sheet` (store-setup list/subscriptions); `en[name]` for area; lng/lat for cities; is_active for countries; many web-settings keys (website_title_*, email, linkedin, google_play, app_store, meta_*, keywords_*, footer_desc_*, locationInformation_*); base-select filters `countries` (cities index) and `cities-without-paginated` (districts index); `checkPermission('settings','store'|'index')` in web-settings.
- Hardcoded external URL: `http://maps.google.co.uk/maps?q=${lat},${lng}` (store-setup show/Details). No secrets found.

## Appendix D — source: `D-products-providers-stories-users.md`

### Agent D — views/company/{products, providers, stories, users}

Repo root: `D:\Ewan-Vue-Admin\Ewan-Vue-Admin`. All paths below relative to `src/views/company/`.
Read-only; nothing modified.

#### A. Files read (46 files, 9,125 lines)

md5 check showed many byte-identical copies. Every unique file was read in full with `cat -n`; for an identical copy, reading one counts as reading all of them.

| File | Lines | Note |
|---|---|---|
| products/accepted.vue | 7 | wraps `@/components/products/ProductsList.vue` status="accepted" |
| products/pending.vue | 7 | same, status="pending" |
| products/rejected.vue | 7 | same, status="rejected" |
| products/Home.vue | 9 | `<router-view/>` (identical to providers/stories/users Home.vue) |
| products/index.vue | 691 | routed `/products` |
| products/Form.vue | 492 | routed `/products/form`, `/products/form/:id` |
| products/Show.vue | 246 | routed `/products/show/:id` |
| products/show/Items.vue | 54 | DEAD (not imported by any routed view) |
| products/show/ItemsDetails/history.vue | 72 | DEAD |
| products/show/ItemsDetails/modifications.vue | 67 | DEAD |
| products/show/ItemsDetails/payment.vue | 103 | DEAD |
| products/show/ItemsDetails/receipt.vue | 321 | DEAD |
| products/show/OrderDetails.vue | 83 | DEAD |
| products/show/ProviderDetails.vue | 136 | DEAD |
| products/show1/** (7 files) | 54+72+67+103+321+83+136 = 836 | byte-identical to products/show/** — DEAD |
| providers/Home.vue | 9 | router-view |
| providers/index.vue | 395 | routed `/providers` |
| providers/requests.vue | 359 | routed `/providers/requests` |
| providers/Form.vue | 531 | routed `/providers/form[/:id]` |
| providers/Show.vue | 233 | routed `/providers/show/:id` |
| providers/show/ProviderDetails.vue | 234 | used by providers/Show |
| providers/show/TransactionsDetails.vue | 256 | used by providers/Show |
| providers/show/WarehouseDetails.vue | 134 | used by providers/Show |
| providers/show/OrdersDetails.vue | 238 | used by providers/Show |
| providers/show/ProductsDetails.vue | 211 | used by providers/Show |
| providers/show/SellerDetails.vue | 113 | DEAD (never imported) |
| stories/Home.vue | 9 | router-view |
| stories/index.vue | 457 | routed `/stories` |
| stories/Show.vue | 385 | routed `/stories/show/:id` |
| stories/show/** (7 files) | 836 | byte-identical to products/show/** — DEAD |
| users/Home.vue | 9 | router-view |
| users/index.vue | 388 | routed `/users` |
| users/Form.vue | 331 | routed `/users/form[/:id]` |
| users/Show.vue | 205 | routed `/users/show/:id` |
| users/show/UserDetails.vue | 661 | used by users/Show |

Identical groups (md5): `{products/show, products/show1, stories/show}` × {Items, OrderDetails, ProviderDetails, ItemsDetails/history, modifications, payment, receipt}; `{products,providers,stories,users}/Home.vue`.

Router meta (`router/index.ts` L1332-1580): products `["products","index"|"show"|"update"|"store"]`; stories `["stories","index"|"show"]`; providers `["providers","index"|"show"|"update"|"store"]` (requests reuses `index`); users: **all permission metas commented out** (only `auth:true`). The router passes `props: { statusFilter: 'verified'|'pending'|'rejected' }` to accepted/pending/rejected.vue, but those views ignore it and hard-code `:status="'accepted'|'pending'|'rejected'"` to ProductsList. Note that the router value 'verified' and the view value 'accepted' disagree.

No `checkPermission`/`checkGroup`/`checkSinglePermission`/`checkRootPermission` calls anywhere in scope (grep-verified).

---

#### B. API call inventory

Unless marked otherwise, the client is the global `axios` with base `{host}/api/dashboard`. `apiV2` resolves to `{host}/api/v2/dashboard/...` and `apiV1` to `{host}/api/dashboard/...` (token `token_ewan_admin`).

### B1. products/index.vue  (`/products`)

**[P1] `products/index.vue:566-567` | GET | `products` → /api/dashboard/products | global axios**
- Query params come from a `URLSearchParams`, and every key is always sent, even when empty:
  - `keyword` = route.query.keyword || ""
  - `category_id` = route.query.category || ""
  - `provider_id` = route.query.provider || ""
  - `status` = route.query.status || "". The filter select offers `""`, `pending`, `verified`, `rejected`, so this is the *verification* status.
  - `page` = +route.query.page || 1
  - `sort` = `created_at` (hard-coded)
  - `order` = `desc` (hard-coded)
- Response fields read:
  - `res.data.data[]` holds the rows, spread shallowly.
  - `res.data.meta` goes to base-pagination.
  - `res.data.accepted_products`, `res.data.almost_sold_out_products`, `res.data.pending_products`, `res.data.refused_products` are top-level siblings of data/meta. They are stored in `stats`, but the stats cards are commented out.
- Row fields rendered (columns: name, desc, provider.full_name, ordering, code, is_active, actions, verification_status):
  - `item.media[0]?.image` (image URL), `item.name`, `item.id`, `item.desc`
  - `item.provider?.id`, `item.provider?.avatar`, `item.provider?.full_name`
  - `item.ordering` (raw), `item.code` (shows "notFound" text when falsy)
  - `item.is_active` (truthy test)
  - `item.verification_status`, compared `=== 'pending' | 'verified' | 'rejected'`
- Unreachable slots (their headers are commented out, but they show the expected shape):
  - `item.main_category?.name`, `item.sub_category?.name`
  - `item.status` (with `== 'pending'`)
  - `item.quantity > item.minimum_stock_notification`
  - `item.price.toFixed(2)`, `item.price_after.toFixed(2)` (both must be numbers)
  - `item.percentage`
- Errors: catch only stops the loader.

**[P2] `products/index.vue:377` | POST | `/verification/products/${id}/verify` → /api/v2/dashboard/verification/products/{id}/verify | apiV2**
- No body.
- Success: `toast.success(res.data.message)`.
- Error: **shows a success toast** `t("ERRORS.ProductVerifiedSuccessfully") || "تم قبول المنتج بنجاح."`. Errors are therefore masked as success.
- `finally` re-fetches P1.

**[P3] `products/index.vue:388` | POST | `/verification/products/${id}/reject` | apiV2**
- JSON body `{ rejection_reason: values.reject_reason }`.
- Success: `toast.success(res.data.message)`.
- Error: generic toast `ERRORS.ErrorOccurredDuringVerification`.
- `finally` re-fetches.
- Triggered from the teleported Modal at L260-273 (`openRejectModal = item.id`).

**[P4] `products/index.vue:598-599` | POST | `/verification/products/${id}/update-status` | apiV2 | DEAD**
- `cancelOrder()` is never called.
- FormData `status=refused`, `notes=<reject_reason>`.
- Reads `res.data.data.status` and `res.data.message || res.data.messages`; error reads `err.response.data.message`.

**[P5] `products/index.vue:621-622` | POST | `products/${id}/update-status` | global axios | UNREACHABLE UI**
- `acceptOrder` is wired only inside the `item.status` slot, and the status header is commented out.
- JSON body `{ status: "accepted" }`.
- Reads `res.data.data.status` and `res.data.message || res.data.messages`.
- Error: `err.response.data.message` goes to the fail modal for 3s.

**Indirect calls:**
- `products/index.vue:83` `<base-filter name="Products" :inputs :keyword="true">`. Its select inputs fetch:
  - `url: "get_all_category"` (query key `category`)
  - `url: "providers_without_pagination"` (query key `provider`)
  - The `status` select uses static options.
- `products/index.vue:218` `<Deleter :url="products/${item.id}" method="DELETE">` → DELETE /api/dashboard/products/{id}.
- `products/index.vue:245` `<base-pagination :item="paginator">` (writes `route.query.page`).
- `products/index.vue:200-204` COMMENTED: `global-switcher :url="products/${item.id}/toggle-active-product"`.
- `products/index.vue:512-544` COMMENTED: an older fetchData, the same GET `products` without status/sort/order.

### B2. products/Form.vue  (`/products/form`, `/products/form/:id`)

**[P6] `products/Form.vue:314-315` | POST | `products` (create) or `products/${route.params.id}` (update, with `_method=PUT` in FormData) → /api/v2/dashboard/products[/{id}] | apiV2**
- FormData fields, in append order:
  - `_method` = `PUT` (edit only)
  - `verification_status` = `verified` (**always**; `isAdmin` is hard-coded to `true`)
  - `products_image[${i}][image]` = File, for each of `values.images`. These are the new files from base-file-multi (`returnFile`).
  - `category_ids[${index}]` = Number(key) for each key in `values.categories` (a PrimeVue tree-select object `{id: {checked, partialChecked}}`) where `.checked === true`. Parents and children are both included.
  - Per `initialValues.details[index]`:
    - `product_details[${index}][value_id]` = item.id || ""
    - `product_details[${index}][color_id]` = item.color || ""
    - `product_details[${index}][size_id]` = item.size || ""
    - These are always sent, at least one row, possibly all empty strings.
  - `provider_id` = values.providers
  - `ar[desc]`, `en[desc]`, `ar[name]`, `en[name]` (locale nested keys)
  - `code` (random 8-char base36 by default)
  - `ordering`, only if `initialValues.ordering` is truthy (so 0 is never sent)
  - `is_active` = `+initialValues.is_active` (sent as "1"/"0")
- COMMENTED fields: `quantity`, `limit_num`, `price`, `offer_price`.
- Success: `toast.success(res.data.message)`, then redirect to `/products`.
- Error: `e.response.data.message`.

**[P7] `products/Form.vue:335` | GET | `products/${route.params.id}` → /api/v2/dashboard/products/{id} | apiV2**
- Response read from `res.data.data`:
  - `.ordering`, `.code`, `.is_active`, `.provider?.id`
  - `.product_details[0]?.quantity`
  - `.categories[].id`
  - `.values[]` → `{id, size, color}` (only `.id`, `.size`, `.color` are used). This is stored in `initialValues.values`, which the template never reads (see E).
  - `.ar.name`, `.en.name`, `.ar.desc`, `.en.desc` (nested locale objects are required)
  - `.media[].image` (preview URLs)
  - `.id`
- No catch: on error the FormSkelton spins forever.

**[P8] `products/Form.vue:394-395` | DELETE | `feature/${route.params.id}/details/${value.id}` → /api/dashboard/feature/{productId}/details/{detailId} | apiV1**
- Edit mode only, and only when a detail row has an id. In practice this never happens, because details are never prefilled.
- Success shows the i18n `LABELS.Value deleted successfully`.
- Error: `e.response.data.message`.

**[P9] `products/Form.vue:448-449` | GET | `get_categories_features` → /api/dashboard/get_categories_features | apiV1**
- Query: `category_ids[0]=..&category_ids[1]=..` (indexed, only checked keys).
- Called on tree-select `@change`.
- Response: `res.data.data.sizes[]` → `{id, name, tag}` and `res.data.data.colors[]` → `{id, name, image, hex}`. The `features` destructure is commented.
- Error: console only.

**Indirect calls:**
- `Form.vue:17` `<base-file-multi :returnFile="true" :deleteUrl="products/images" name="images">`. That component calls `products/images` for deletions; the components agent documents the exact verb and suffix. Its preview is `initialValues.preview` (URL strings).
- `Form.vue:47` `<base-tree-select url="category_tree" selectionMode="checkbox">` → GET category_tree.
- `Form.vue:50` `<base-select url="providers_without_pagination" :multiple="false">`.
- `Form.vue:70,75` `<base-select :options="initialValues.colors|sizes">` (static options, no HTTP).

### B3. products/Show.vue  (`/products/show/:id`)

**[P10] `products/Show.vue:198-201` | `Promise.all` of two calls:**
- **[P10a] GET `verification/products/${route.params.id}` | apiV2** → reads only `verificationRes.data.data.verification_status`.
- **[P10b] GET `products/${route.params.id}` | global axios (v1)** → `productRes.data.data` is spread into `product`. Fields read:
  - `product[locale]?.name` and `product[locale]?.desc`. These need `en`/`ar` sub-objects keyed by the i18n locale.
  - `product.id`, `product.is_active`
  - `product.created_at`, parsed with `new Date(...)` and shown with `toLocaleDateString()`
  - `product.categories[].id|image|label`
  - `product.number_of_orders`, `product.rate_avg`
  - `productData.name` (breadcrumb)
  - `ImagesSwiper` reads `product.images[].media` + `product.main_image`, or else `product.media[].image`, plus `product.name`.
- Error: `error.value = err.response`. The template compares `error.status == 404` (NotFound) or `== 500` (BackError).

**[P11] `products/Show.vue:163` | POST | `verification/products/${id}/verify` (no leading slash, unlike P2) | apiV2**
- No body.
- Sets `verification_status = 'verified'` optimistically, toasts `res.data.message`, re-fetches by calling `fetchData()`.
- **`fetchData` is undefined** in this file, so a ReferenceError is thrown and swallowed by the empty catch.

**[P12] `products/Show.vue:178` | POST | `/verification/products/${id}/reject` | apiV2**
- JSON body `{ rejection_reason: values.reject_reason }`.
- Optimistically sets `verification_status = "rejected"`; toast `res?.data?.message || t("MESSAGES.rejectedSuccessfully")`.
- Then calls `fetchData()`, which is also undefined.

### B4. products/accepted|pending|rejected.vue
No calls here; they render `components/products/ProductsList.vue` with `status` = `accepted`/`pending`/`rejected` and a pageTitle. That component is out of scope.

### B5. products/show/**, products/show1/**, stories/show/** (identical, DEAD)
None of these make HTTP calls. They take an `order` / `item` / `provider` prop. Expected shapes are listed for reference only, because nothing routed renders them:
- `OrderDetails`: `item.created_at`, `item.location`, `item.status`, `item.status_trans`
- `ProviderDetails`: `provider.full_name`, `provider.country.image|name|phone_code`, `provider.phone`, `provider.store`
- `history`: `order.item[].order_date + order_time`, `.user.full_name`, `.status`
- `modifications`: `order.modifications[]` (same keys as history)
- `payment`: `order.pay_type[]` (array of `{method: amount}` objects), `order.price_detail.tax_rate_value|currency|tips_amount`
- `receipt`:
  - `order.item[]`: `.image`, `.name`, `.combo[].qty|name|id`, `.sub_modifiers[].item_modifiers[].qty|name`, `.note`, `.sub_total`, `.item_price.toFixed`, `.qty`, `.total_price.toFixed`
  - `order.open_items[].name|price.toFixed`, `order.note`, `order.employee.full_name`
  - `order.price_detail.total_item_price_after_discount|tax_rate_value|reservation_deposit|surcharge_value|tips_amount|total_price` (all `.toFixed`), `.currency`
  - This is POS-restaurant legacy; it uses `usePosStore().getPosStore` (getter only, no action).

### B6. providers/index.vue  (`/providers`)

**[PR1] `providers/index.vue:305-306` | GET | `provider` → /api/dashboard/provider | global axios**
- Query params, all always sent:
  - `status` = `route.query.order_status` || "" (nothing ever sets `order_status`, so this is effectively always "")
  - `city_id` = route.query.city || ""
  - `country_id` = route.query.country || ""
  - `keyword`
  - `page`
- Response: `res.data.data[]`, `res.data.meta`.
- Row fields rendered:
  - `item.avatar`, `item.full_name`
  - `item.email` (mailto)
  - `item.phone_code` + `item.phone` (rendered `+${phone_code}${phone}`)
  - `country.name` (via the header key)
  - `item.number_of_orders` (raw)
  - `item.is_active`
  - `item.id`
- Unreachable slots: `item.company?.name`; `item.status` (`== 'pending'`, rendered as `STATUS.${status}`); `item.account_verification` (truthy).

**[PR2] `providers/index.vue:329-330` | POST | `change-provider-status/${id}` | global axios | UNREACHABLE UI**
- The `action` header is commented.
- FormData `status=refused`, `notes=<reject_reason>`.
- Reads `res.data.data.status`; error `err.response.data.message`.

**[PR3] `providers/index.vue:351-352` | POST | `change-provider-status/${id}` | UNREACHABLE UI**
- JSON `{status:"accepted"}`.
- Reads `res.data.data.status`; error `err.response.data.message` (fail modal).

**Indirect calls:**
- `:8` `<base-filter name="Providers">` with inputs `country` → `url: "countries_without_pagination"` and `city` → `url: "cities_without_pagination"`.
- `:134` `<Deleter :url="provider/${item.id}" method="DELETE">` → DELETE /api/dashboard/provider/{id}. Singular, and inconsistent with requests.vue.
- `:139` base-pagination.
- `:58-62` COMMENTED: `global-switcher :url="users/${item.id}/toggle-active-user"`.

### B7. providers/requests.vue  (`/providers/requests`)

**[PR4] `providers/requests.vue:240-241` | GET | `provider` | global axios**
- Query params:
  - `status` = `"pending"` (hard-coded: `"pending" || ""`)
  - `keyword`
  - `page`
- Response: `res.data.data[]`, `res.data.meta`.
- Row fields:
  - `item.image` (note: **image**, not avatar)
  - `item.full_name`, `item.company?.name`
  - `item.phone_code + ' ' + item.phone`
  - `item.account_verification` (truthy)
  - `item.is_admin_active_user` (switch model)
  - `item.status` (`== 'pending'`; otherwise `STATUS.${status}`)
  - `item.id`

**[PR5] `providers/requests.vue:293-294` | POST | `change-provider-status/${id}` | global axios**
- FormData `status=refused`, `notes=<reject_reason>`.
- Reads `res.data.data.status`; error toast `err.response.data.message`.

**[PR6] `providers/requests.vue:315-316` | POST | `change-provider-status/${id}`**
- JSON `{ status: "accepted" }`.
- Reads `res.data.data.status`; error `err.response.data.message` (fail modal).
- No success toast.

**Indirect calls:**
- `:8` `<base-filter name="wholesaler" :inputs="[]" :keyword="true">`.
- `:49` `<global-switcher :id :url="providers/${item.id}/toggle-active-user" v-model:modalValue="item.is_admin_active_user">`.
- `:114` `<Deleter :url="providers/${item.id}" method="DELETE">` → DELETE /api/dashboard/providers/{id}. **Plural here, singular in index.vue.**
- `:119` base-pagination.

### B8. providers/Form.vue  (`/providers/form[/:id]`)

**[PR7] `providers/Form.vue:361-362` | POST | `provider` (create) or `provider/${values.id}` with `_method=PUT` (update) | global axios**
- FormData fields:
  - `_method`=`PUT` (edit only)
  - `avatar` = File (if `initialValues.image`; this is the provider person image)
  - `image` = File (if `initialValues.warehouseImage`; this is the store/warehouse image)
  - `lng`, `lat` (only if truthy, so 0 is never sent)
  - `location_description`, `location_instruction` (only if non-empty)
  - `provider_id` = initialValues.id (edit only)
  - `password` (only if provided)
  - `full_name` = values.name
  - `store_name` = values.providerName
  - `country_id` = values.country (person country)
  - `provider_country_id` = values.warehouseCountry (store country)
  - `city_id`, `district_id`
  - `phone` = values.phoneNumber
  - `email`
  - `provider_phone` = values.warehousePhoneNumber
  - `provider_email` = values.warehouseEmail
  - `is_active` = `1`/`0`
  - `is_open` = `1`/`0`
  - `category_ids[${index}]`: checked tree keys, **filtered to child ids only**. An id is kept only if it appears in some `categories.value[].children[].id` from [PR9]. Parent-only selections are dropped silently.
- No `phone_code` / `provider_phone_code` is sent.
- Success: `toast.success(res.data.message)`, then redirect to `/providers`.
- Error: `e.response.data.message`.

**[PR8] `providers/Form.vue:397` | GET | `provider/${route.params.id}?provider_id=${route.params.id}` (id in both path and query) | global axios**
- Response from `res.data.data`:
  - Person: `.full_name`, `.email`, `.is_active`, `.country?.id`, `.categories[].id`, `.phone`, `.avatar` (preview URL), `.id`
  - Store: `.store_data?.store_name`, `.store_data?.email`, `.store_data?.is_open`, `.store_data?.country?.id`, `.store_data?.district?.id`, `.store_data?.city?.id`
  - Store location: `+.store_data?.lat`, `+.store_data?.lng` (numeric strings OK, coerced with unary +), `.store_data?.location_description`, `.store_data?.location_instruction`
  - Store contact/image: `.store_data?.phone`, `.store_data?.image` (preview URL)
- No catch.

**[PR9] `providers/Form.vue:451` | GET | `category_tree` | global axios**
- Response: `res.data.data[]` → `{id, label, children[]: {id, label}}`, mapped to `{id, name, children:[{id,name}]}` and fed as `:options` to base-tree-select.

**Indirect calls:**
- `:17` `<base-file name="image" :returnFile="true">` and `:55` `<base-file name="warehouseImage">`. Both are local File pickers (`returnFile`); whether they upload depends on the BaseFile implementation (components agent).
- `:35` and `:85` `<base-select url="countries_without_pagination">`.
- `:88` `<base-select :url="country/${initialValues.warehouseCountry}/cities">` → GET /api/dashboard/country/{id}/cities.
- `:93` `<base-select :url="city/${initialValues.city}/districts">` → GET /api/dashboard/city/{id}/districts.
- `:33` and `:70` `<base-phone :regular-phone="true">` (no url / phoneCode binding here).
- `:109` `<Map>` from `@/components/Map1.vue` (`@set-location` → {lat,lng}).

### B9. providers/Show.vue  (`/providers/show/:id`): a sequential promise chain

**[PR10] `providers/Show.vue:450-451` | GET | `provider/${route.params.id}` | global axios**
- `res.data.data` → `provider`. Fields read:
  - `.full_name`, `.id`, `.status` (`== 'pending'` shows accept/reject)
  - `.store_data` (→ WarehouseDetails)
  - `.company.lat|lng` (Map, only if `.company`)
- ProviderDetails reads:
  - `provider.avatar`, `.full_name`, `.phone_code`, `.phone`, `.email`
  - `.country?.name`, `.country?.currency`
  - `.is_active`, `.lat`, `.lng`
  - `.company.email|whats`, `.commercial_registration_number`, `.commercial_registration_date` (raw string)
- WarehouseDetails reads, from `provider.store_data`:
  - `.is_open`, `.image`, `.store_name`
  - `.category?.name_ar`, `.category?.name_en`
  - `.phone_code`, `.phone`, `.email`
  - `.country.name`, `.country.currency` (non-optional, so it crashes if `country` is null)
  - `.city?.name`, `.district?.name`, `.lat`, `.lng`

**[PR11] `providers/Show.vue:466` | GET | `transactions/${provider.value.id}` | global axios**
- `res.data.data` → TransactionsDetails:
  - `transactions.balance.toFixed(2)` (**must be a number**)
  - `transactions.transactions[]`: `.id`, `.type` (`=== 'charge'` means deposit, anything else withdrawal), `.amount`, `.create_at` (**sic**, parsed with `new Date`), `.balance_before`, `.balance_after`

**[PR12] `providers/Show.vue:475` | GET | `provider_orders/${provider.value.id}` | global axios**
- Query: `page` = +route.query.page || 1.
- `res.data.data` → orders; `res.data.meta` → pagination.
- OrdersDetails row fields (headers id, items, pay_type, status, distance, price_details.total_price):
  - `item.id`, `item.items[].id`, `item.items[].product_detail?.name`
  - `item.pay_type` (string), `item.status` (`STATUS.${status}`), `item.distance`
  - `item.price_details.total_price`, `item.price_details.currency`
- Unreachable slots: `order_type`, `shipping_company.name`, `client`, `retailer`, `total.toFixed`.

**[PR13] `providers/Show.vue:485` | GET | `provider_products/${provider.value.id}` | global axios**
- Query: `page` = +route.query.page || 1. This is the **same `page` query key as orders**; both paginators drive it.
- `res.data.data` → products; `res.data.meta` → pagination.
- ProductsDetails row fields:
  - `item.media[0]?.image`, `item.name`, `item.id`
  - `product_details[0].quantity`, `product_details[0].price`, `product_details[0].offer_price` (Vuetify key paths)
- Unreachable slots: `main_category`, `sub_category`, `status`, `quantity`, `minimum_stock_notification`, `provider`, `add_by.full_name`, `add_by.facility_type.name`, `price.toFixed`, `price_after.toFixed`, `percentage`, `is_active`.
- Chain-wide catch: `errResponse = err.response`. A 404 shows NotFound and a 500 shows GlobalError. Because the calls are chained, **any** failing call (for example transactions 404) hides the whole page.

**[PR14] `providers/Show.vue:522-523` | POST | `change-provider-status/${provider.value.id}`**
- FormData `status=refused`, `notes`.
- **Replaces `provider` with `res.data.data`**, so the response must be the full provider resource, including store_data and country.
- Error: `err.response.data.message`.

**[PR15] `providers/Show.vue:538-539` | POST | `change-provider-status/${provider.value.id}`**
- JSON `{status:"accepted"}`.
- Sets `provider = res.data.data`; `toast.success(res.data.message)`.
- Error path references undefined `failmodal`/`failmessage` (ReferenceError).

**[PR16] `providers/show/TransactionsDetails.vue:366-367` | POST | `charge/${route.params.id}` → /api/dashboard/charge/{providerId} | global axios**
- FormData `amount` (free text, yup number), `type` (`charge` | `withdrawal`).
- Success: `toast.success(res.data.message)`, then emits `fetchData`, which reloads the whole chain.
- Error: `e.response.data.message`.

**Indirect calls:**
- `ProductsDetails.vue:357` `<Deleter :url="products/${item.id}" method="DELETE">`. On `@remove` it calls `items.splice(index,1)`, but `items` and `index` are undefined in that component (runtime error after a successful delete).
- `ProductsDetails.vue:345` `<global-switcher :url="products/${item.id}/toggle-active-product">` (UNREACHABLE: no is_active header).
- OrdersDetails/ProductsDetails `<base-pagination :item="pagination">`.
- `ProviderDetails.vue:107-111`, `:122-126` COMMENTED: global-switcher `providers/${id}/toggle-active-provider` and `providers/${id}/toggle-ban-provider`.

### B10. providers/show/SellerDetails.vue (DEAD, never imported)
- `:519` (file-relative L70) `<global-switcher :url="providers/${item.id}/toggle-active-user" v-model:modalValue="item.is_admin_active_user">`.
- Reads `item.created_at`, `item.company.lat|lng`, `item.categories[].name`, `item.status`, `item.notes`, `item.account_verification`.

### B11. stories/index.vue  (`/stories`)

**[S1] `stories/index.vue:345-346` | GET | `stories` | global axios**
- Query params:
  - `keyword`
  - `provider_id` = route.query.provider || ""
  - `status` = route.query.status || "" (the stat cards set `pending`, `active`, or `refused`)
  - `page`
- Response: `res.data.data[]`, `res.data.meta`, plus top-level `res.data.pending_stories`, `res.data.canceled_stories`, `res.data.active_stories` (counts shown on the cards).
- Row fields:
  - `item.product?.main_image`, `item.product?.name`
  - `item.product?.main_category?.name`, `item.product?.sub_category?.name`
  - `item.provider?.id`, `item.provider?.full_name`, `item.provider?.facility_type?.name`
  - `item.quantity`, `item.price`, `item.price_before_discount`, `item.discount` (shown as `%`)
  - `item.status` (`== 'pending'`; otherwise `STATUS.${status}`), `item.id`

**[S2] `stories/index.vue:371-372` | POST | `stories/${id}/update-status`**
- FormData `status=refused`, `notes=<reject_reason>`.
- Reads `res.data.data.status` and `res.data.message || res.data.messages`; error `err.response.data.message`.

**[S3] `stories/index.vue:394-395` | POST | `stories/${id}/update-status`**
- JSON `{status:"accepted"}`.
- Same response reads; error goes to the fail modal with `err.response.data.message`.

**Indirect calls:**
- `:50` `<base-filter name="Traders Stories">`, input `provider` → `url: "providers-without-paginated"` (**hyphenated, different from `providers_without_pagination` used elsewhere**).
- `:151` `<global-switcher :url="products/${item.id}/toggle-active-product">` (UNREACHABLE: no is_active header; also a story id passed to a products URL).
- `:162` base-pagination.
- COMMENTED: status select filter at L276-304.

### B12. stories/Show.vue  (`/stories/show/:id`)

**[S4] `stories/Show.vue:238-239` | GET | `stories/${route.params.id}` | global axios**
- `res.data.data` → story. Fields read:
  - `.id`, `.status`, `.notes` (shown when `status == 'refused'`)
  - `.product.name`, `.product.desc`, `.product.features[].id|name|value`
  - `.price`, `.discount`, `.price_before_discount`
  - `.enquiries_count`, `.views_count`, `.likes_count`, `.orders_count`
  - ImagesSwiper(`story.product`): `.images[].media` + `.main_image`, or `.media[].image`
- Error: `err.response`, then `.status == 404` (NotFound) or `500` (BackError).

**[S5] `stories/Show.vue:296-297` | POST | `stories/${id}/update-status`**
- FormData `status=refused`, `notes`.
- Sets `story.status = res.data.data.status`; toast `res.data.message || res.data.messages`.

**[S6] `stories/Show.vue:314-315` | POST | `stories/${id}/update-status`**
- JSON `{status:"accepted"}`.
- Same response handling; error `err.response.data.message` in the fail modal.

### B13. users/index.vue  (`/users`)

**[U1] `users/index.vue:298-299` | GET | `client` → /api/dashboard/client | global axios**
- Query params: `keyword`, `page`. `user_type` is COMMENTED at L293.
- Response: `res.data.data[]`, `res.data.meta`.
- Row fields:
  - `item.avatar`, `item.full_name`, `item.email`
  - `item.phone_code`, `item.phone`
  - `country.name`
  - `item.number_of_orders`, `item.is_active`, `item.id`
- Unreachable slots: `company.name`, `is_ban`, `status`, `account_verification`.

**[U2] `users/index.vue:322-323` | POST | `change-user-status/${id}` | UNREACHABLE UI (no action header)**
- FormData `status=refused`, `notes`.
- Reads `res.data.data.status`.

**[U3] `users/index.vue:344-345` | POST | `change-user-status/${id}` | UNREACHABLE**
- JSON `{status:"accepted"}`.

**Indirect calls:**
- `:6` `<base-filter name="Users" :inputs="false" :keyword="true" search-placeholder="LABELS.name_or_phone_search">`. The `inputs` const (type: user/trader/admin) is defined but not passed.
- `:140` `<Deleter :url="client/${item.id}" method="DELETE">` → DELETE /api/dashboard/client/{id}. Slot exposes `index`, so this one is correct.
- `:76` `<global-switcher :url="users/${item.id}/toggle-ban-user" v-model:modalValue="item.is_ban">` (UNREACHABLE: is_ban header commented).
- `:145` base-pagination.

### B14. users/Form.vue  (`/users/form[/:id]`)

**[U4] `users/Form.vue:593-594` | POST | `client` (create) or `client/${values.id}` with `_method=PUT` (update) | global axios**
- FormData fields:
  - `_method`
  - `avatar` = File (if `initialValues.image`)
  - `lng`, `lat` (only if truthy)
  - `location_description` (only if `values.location_description`; the value comes from `initialValues.location_description`)
  - `full_name`
  - `country_id`
  - `phone`
  - `phone_code` = `values.phoneCode.phone_code`. `phoneCode` is the country object picked in base-phone; the code reads `.phone_code`, and the phone-length rule reads `.phone_number_limit`.
  - `email`
  - `is_active` = `"1"`/`"0"`
  - `password` (if provided)
- Success: `toast.success(res.data.message)`, then redirect to `/users`.
- Error: `e.response.data.message`.

**[U5] `users/Form.vue:629` | GET | `client/${route.params.id}` | global axios**
- `res.data.data` fields:
  - `.full_name`, `.email`, `.is_active`
  - `.country?.id`, plus `.country`, which is assigned whole to `phoneCode` and `phone_code`. It must therefore carry `phone_code` and `phone_number_limit`; otherwise the submit sends `phone_code=undefined`.
  - `+.lat`, `+.lng`, `.location_description`, `.phone`
  - `.image ?? .avatar` (preview URL)
  - `.id`
- No catch.

**Indirect calls:**
- `:422` `<base-phone url="countries" phoneCode="phoneCode" v-model:phone_code>` → GET /api/dashboard/countries, done by the component.
- `:425` `<base-select url="countries_without_pagination">`.
- `:406` `<base-file name="image" :returnFile="true">`.
- `<Map>` from `@/components/Map.vue`.
- COMMENTED: `<base-select url="type-names">` (user type).

### B15. users/Show.vue + users/show/UserDetails.vue  (`/users/show/:id`): sequential chain

**[U6] `users/Show.vue:85-86` | GET | `client/${route.params.id}`**
- `res.data.data` → user:
  - `.full_name`, `.id`, `.status` (`== 'pending'`)
  - `.company.lat|lng` (Map)
- UserDetails reads:
  - `user.avatar`, `.full_name`, `.phone_code`, `.phone`, `.email`
  - `.country.name`, `.country.currency` (non-optional `country`)
  - `.lat`, `.lng` (Google Maps directions link + Map), `.is_active`

**[U7] `users/Show.vue:102` | GET | `transactions/${user.value.id}`**
- Same shape as PR11: `balance` (number), `transactions[].id|type|amount|create_at|balance_before|balance_after`.

**[U8] `users/Show.vue:111` | GET | `client_orders/${user.value.id}`**
- Query: `page`.
- `res.data.data`, `res.data.meta`.
- Row fields are the same as PR12: `id`, `items[].product_detail.name`, `pay_type`, `status`, `distance`, `price_details.total_price|currency`.

**[U9] `users/Show.vue:147-148` | POST | `change-user-status/${user.value.id}`**
- FormData `status=refused`, `notes`.
- Sets `user = res.data.data`.
- Error: `err.response.data.message`.

**[U10] `users/Show.vue:163-164` | POST | `change-user-status/${user.value.id}`**
- JSON `{status:"accepted"}`.
- Sets `user = res.data.data`; `toast.success(res.data.message)`.
- Error path references undefined `failmodal`/`failmessage`.

**[U11] `users/show/UserDetails.vue:709-710` | POST | `charge/${route.params.id}` → /api/dashboard/charge/{clientId}**
- FormData `amount`, `type` (`charge`|`withdrawal`).
- Success: `toast.success(res.data.message)`, then emits `fetchData`.
- Error: `e.response.data.message`.
- This is the **same endpoint as PR16**; the backend must accept both provider ids and client ids.

**Indirect:** `UserDetails.vue:521` base-pagination. COMMENTED: global-switcher `users/${id}/toggle-active-user` (L320-324) and `users/${id}/toggle-ban-user` (L335-339).

### Direct call-site count
46 live code sites:
- products: P1-P12 (P10 counts as 2) = 13
- providers: PR1-PR16 = 16
- stories: S1-S6 = 6
- users: U1-U11 = 11

Of these, P4 is dead code and P5, PR2, PR3, U2, U3 are unreachable UI. Separately, there are about 22 indirect component-driven endpoint props (Deleter ×6, global-switcher ×5, base-select/filter/tree/phone/file-multi urls ×11).

### Unique endpoint list (consumer contract)

| Client | Method | Endpoints |
|---|---|---|
| v1 axios | GET | `products`, `products/{id}`, `provider`, `provider/{id}` (+`?provider_id=`), `transactions/{id}`, `provider_orders/{id}`, `provider_products/{id}`, `category_tree`, `stories`, `stories/{id}`, `client`, `client/{id}`, `client_orders/{id}` |
| v1 axios | POST | `products/{id}/update-status`, `provider`, `provider/{id}` (_method PUT), `change-provider-status/{id}`, `charge/{id}`, `stories/{id}/update-status`, `client`, `client/{id}` (_method PUT), `change-user-status/{id}` |
| v1 via components | GET (select/filter sources) | `get_all_category`, `providers_without_pagination`, `providers-without-paginated`, `countries_without_pagination`, `cities_without_pagination`, `country/{id}/cities`, `city/{id}/districts`, `countries`, `category_tree` |
| v1 via components | DELETE | `products/{id}`, `provider/{id}`, `providers/{id}`, `client/{id}`, `products/images…` (base-file-multi) |
| v1 via components | toggle | `providers/{id}/toggle-active-user` (live in requests.vue); `products/{id}/toggle-active-product` and `users/{id}/toggle-ban-user` (unreachable) |
| apiV1 | GET | `get_categories_features` |
| apiV1 | DELETE | `feature/{productId}/details/{detailId}` |
| apiV2 | GET | `products/{id}`, `verification/products/{id}` |
| apiV2 | POST | `products`, `products/{id}` (_method PUT), `verification/products/{id}/verify`, `verification/products/{id}/reject`, `verification/products/{id}/update-status` (dead) |

---

#### C. Per screen

| Screen | Business function | Calls | Permission checks | Route params/query read | Events |
|---|---|---|---|---|---|
| products/index | Admin lists all products, filters by verification status/category/provider, verifies/rejects (apiV2), deletes, links to edit/show | P1-P5, Deleter, base-filter | none in file (router meta products.index) | query: keyword, status, category, provider, page | — |
| products/accepted,pending,rejected | Thin wrappers to ProductsList | (component) | router meta products.index | — | — |
| products/Form | Create/edit product (bilingual name/desc, images, categories tree, provider, code, ordering, active, color/size detail rows) | P6-P9, base-file-multi, tree-select, base-select | none (meta store/update) | params.id | `@change` on tree-select triggers P9 |
| products/Show | Product details + verify/reject | P10a/b, P11, P12 | none (meta show) | params.id | — |
| providers/index | List providers (wholesalers), filter by country/city, delete | PR1 (PR2/3 unreachable), Deleter | none | query: keyword, order_status(!), city, country, status, order_type, page | — |
| providers/requests | Pending joining requests: accept/reject, toggle activation, delete | PR4-PR6, global-switcher, Deleter | none | query: keyword, page, status, order_type | — |
| providers/Form | Create/edit provider + warehouse (store) data | PR7-PR9, base-select cascades | none | params.id | `@set-location` from Map1 |
| providers/Show | Provider profile, wallet transactions + manual charge/withdraw, orders, products, accept/reject if pending | PR10-PR16 | none | params.id (watch immediate), query.page (watch on all query) | TransactionsDetails emits `fetchData` |
| stories/index | Traders' stories (discount promos) moderation: list, stat cards, accept/reject | S1-S3 | none | query: keyword, status, provider, page | — |
| stories/Show | Story details + statistics modal + accept/reject | S4-S6 | none | params.id | — |
| users/index | Clients list, delete | U1 (U2/U3 unreachable), Deleter | none (router meta commented) | query: keyword, page, status, order_type | — |
| users/Form | Create/edit client | U4, U5 | none | params.id | Map `@set-location` |
| users/Show | Client profile, wallet transactions + charge, orders, accept/reject if pending | U6-U11 | none | params.id, query.page | UserDetails emits `fetchData` |

---

#### D. Realtime / push / i18n / storage
- No pusher, socket, Echo, firebase, or `setInterval` polling in scope. The only timers are `setTimeout`s: a 3s fail-modal auto-close and a 300ms delayed success toast. All grep-verified.
- No `localStorage`, `sessionStorage`, or cookie access in scope.
- Store usage: `usePosStore().getPosStore` getter only, in the dead `*/show/ItemsDetails/{history,modifications,receipt}.vue`. No store actions are called.
- i18n:
  - `products/Show` and `products/Form` rely on the backend returning locale-keyed objects `product.en` / `product.ar`; Show indexes them by the current locale (`product[locale]`).
  - Status labels are built dynamically as `$t(\`STATUS.${item.status}\`)`, so every backend status string needs an i18n key: pending, accepted, refused, active, plus order statuses.
  - `$t('SAR')` is hard-coded as the currency in stories.
  - Fallback Arabic literals are embedded in products/index (`"تم قبول المنتج بنجاح."`, `"حدث خطأ أثناء التحقق"`).

---

#### E. Oddities / breakage risks

1. **Mixed API versions on one resource.**
   - Product create/update/get-for-edit goes to apiV2 `products`.
   - The product list (`products`) and show (`products/{id}`) go to v1.
   - Verification goes to apiV2 `verification/products/...`.
   - Show merges a v1 product with the v2 verification_status.
   - The .NET backend must serve both `/api/dashboard/products*` and `/api/v2/dashboard/products*` and `/api/v2/dashboard/verification/products/*`.
2. **Errors are masked as success** in `products/index.vue:379-380`: the verify catch block calls `toast.success`.
3. **Undefined `fetchData`** in products/Show.vue (L165, L182). After verify/reject a ReferenceError is swallowed, and the UI relies only on the optimistic status update.
4. **Undefined refs:**
   - `failmodal`/`failmessage` in providers/Show.vue (L552-556) and users/Show.vue (L177-181), so the accept-failure path throws.
   - `dataFilterd` in both Show watchers (L563-565 / L188-190), so a query change that includes `keyword` throws before fetchData runs.
5. **Deleter `@remove="items.splice(index, 1)"` with `index` not in slot scope:**
   - providers/index.vue:134 and requests.vue:114 destructure only `{ item }`. `splice(undefined,1)` removes the **first** row visually, not the deleted one.
   - ProductsDetails.vue:357 has neither `items` nor `index` (error).
   - users/index and products/index are correct.
6. **Inconsistent singular vs plural:**
   - DELETE `provider/{id}` (index) vs `providers/{id}` (requests).
   - Filter source `providers_without_pagination` vs `providers-without-paginated` (stories).
   - The router link `/provider/show/{id}` (stories/index.vue:118, ProductsDetails.vue:329) has no route; the real one is `/providers/show/`.
7. **providers/index filter param bug:** sends `status` from `route.query.order_status`, which no UI sets, so `status` is always "".
8. **products/Form edit bugs:**
   - `result.values` is mapped into `initialValues.values`, but the template and submit use `initialValues.details`. Existing color/size details are never shown, and an edit always sends one empty detail row (`product_details[0][value_id]=""` etc.).
   - Sizes/colors (P9) are not loaded on edit until the category tree changes.
   - The detail-delete endpoint `feature/{productId}/details/{id}` (apiV1) is effectively unreachable.
   - `verification_status=verified` is always sent.
   - `ordering` is omitted when it is 0 or empty.
9. **products/index:** the row-level reject modal (L136, inside the unreachable status slot) calls `rejectProduct(openRejectModal, …)` instead of `openCancelModel`. This is wrong but dead. `cancelOrder` (P4) is never invoked.
10. **Numeric assumptions** (`.toFixed()` throws on strings or null):
    - `transactions.balance`
    - `item.price`, `item.price_after` (unreachable)
    - dead receipt fields
    - The backend must return JSON numbers, not decimal strings, for `balance`.
11. **Typo-like field:** `transaction.create_at` (not `created_at`), in TransactionsDetails.vue:278 and UserDetails.vue:396.
12. **Status vocabularies:**
    - Stories filter values are `pending` | `active` | `refused`, while updates send `accepted` | `refused`. The counts come back as `pending_stories` / `active_stories` / `canceled_stories`.
    - Products verification uses `pending` | `verified` | `rejected`.
    - The router props `statusFilter: verified` disagree with the wrapper's `status="accepted"`.
13. **The accept/reject responses replace the entire resource** (`provider.value = res.data.data`, `user.value = res.data.data`). `change-provider-status` / `change-user-status` must therefore return the full show resource (with store_data, country, etc.), or the page breaks: WarehouseDetails reads `warehouse.country.name` without optional chaining.
14. **Sequential fetch chains** in providers/Show and users/Show: if any of provider/transactions/orders/products fails, the whole page shows NotFound/GlobalError based on that call's status. The orders and products paginators share `?page`.
15. **providers/Form:**
    - Category submit keeps only ids found as `children[].id` of `category_tree`, so top-level selections are silently dropped.
    - The GET duplicates the id (`provider/{id}?provider_id={id}`).
    - The cancel link goes to `/admins`.
    - The phone-length validation reads `context.parent.phoneCode?.phone_number_limit`, but no `phoneCode` field exists in this form, so the check is effectively disabled.
    - No phone_code is sent.
16. **users/Form:** `phone_code` is taken from `values.phoneCode.phone_code`. On edit, `phoneCode` is set to `result.country`, so the client resource's `country` object must include `phone_code` and `phone_number_limit`.
17. **Users routes have no permission meta** (all commented). The users list `inputs` (type filter) is defined but `:inputs="false"` is passed.
18. **Legacy duplicates:** `products/show1/**` duplicates `products/show/**`, and both are byte-identical to `stories/show/**`. All 21 files (2,508 lines) are restaurant-POS receipt components, never imported by any routed view (grep-verified), and contain no HTTP. `providers/show/SellerDetails.vue` is also unused.
19. **Response message fallback:** `res.data.message || res.data.messages` (products/index, stories). Errors are always read as `err.response.data.message` and never as per-field `errors`.
20. **`console.log`** of verification and the full API payloads in products/Form (L252, L269) and products/Show (L195-241).
21. **Image shape assumptions:**
    - `item.media[0]?.image` (products list, provider products)
    - `product.images[].media` + `main_image` or `product.media[].image` (ImagesSwiper)
    - `item.image` (requests list) vs `item.avatar` (providers/users lists)
    - `result.image ?? result.avatar` (user edit)
    - All are used directly as `<img src>`, so full URLs are expected.

## Appendix E — source: `E-orders-finance.md`

### E — Orders / Returned orders / Rates / Coupons / Transactions / Withdrawals (Vue-Admin consumer contract)

Repo root: `D:\Ewan-Vue-Admin\Ewan-Vue-Admin`. All paths below are relative to `src/views/company/` unless stated otherwise.
All HTTP in scope goes through the **global axios** (`import axios from "axios"`, base `{host}/api/dashboard`). **No `apiV1`/`apiV2`, no store actions, no `checkPermission`/`checkGroup`/etc. calls, no env vars, no localStorage, no polling/realtime** in any file of this scope (verified with grep).

---

#### A. Files read (43 files, 8,153 lines, every line read)

| File | Lines | Routed? (src/router/index.ts) |
|---|---|---|
| orders/Home.vue | 9 | `/orders` parent (router-view) |
| orders/index.vue | 852 | `/orders` name `orders`, meta.permission `["order","index"]` |
| orders/Show.vue | 168 | `/orders/show/:id` name `show-order`, permission `["order","show"]` |
| orders/show/ChangeStatus.vue | 92 | NOT imported anywhere (orphan) |
| orders/show/CustomerDetails.vue | 19 | imported by Show.vue |
| orders/show/Items.vue | 37 | NOT imported (orphan; imports non-existent `./ItemsDetails/*`) |
| orders/show/OrderDetails.vue | 202 | imported by Show.vue |
| orders/show/OrderStatus.vue | 73 | imported by Show.vue |
| orders/show/OrderSummary.vue | 149 | imported by Show.vue |
| returned-orders/Home.vue | 9 | `/returned-orders` parent |
| returned-orders/index.vue | 670 | `/returned-orders` name `returned-orders`, permission `["order","index"]` |
| returned-orders/Show.vue | 168 | `/returned-orders/show/:id` name `show-returned-order`, permission `["order","show"]` |
| returned-orders/show/ChangeStatus.vue | 92 | orphan (byte-identical to orders copy) |
| returned-orders/show/CustomerDetails.vue | 19 | identical to orders copy |
| returned-orders/show/Items.vue | 37 | orphan, identical to orders copy |
| returned-orders/show/OrderDetails.vue | 202 | differs (see E) |
| returned-orders/show/OrderStatus.vue | 73 | identical to orders copy |
| returned-orders/show/OrderSummary.vue | 149 | differs only by `?.` null-safety |
| rates/Home.vue | 9 | `/rates` parent |
| rates/index.vue | 645 | `/rates` name `rates`, permission `["order","index"]` |
| rates/Show.vue | 168 | NOT routed (orphan; byte-identical logic to orders/Show.vue, GET `orders/:id`) |
| rates/show/ChangeStatus.vue | 92 | orphan, identical |
| rates/show/CustomerDetails.vue | 19 | identical |
| rates/show/Items.vue | 37 | orphan, identical |
| rates/show/OrderDetails.vue | 202 | differs only in `?.` usage |
| rates/show/OrderStatus.vue | 73 | identical |
| rates/show/OrderSummary.vue | 149 | differs only in `?.` |
| coupons/Form.vue | 289 | `/coupons/form` name `add-coupons` perm `["coupons","store"]`; `/coupons/form/:id` name `edit-coupons` perm `["coupons","update"]` |
| coupons/Home.vue | 9 | `/coupons` parent |
| coupons/index.vue | 337 | `/coupons` name `coupons` perm `["coupons","index"]` |
| coupons/Show.vue | 50 | NOT routed; imports non-existent `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue` (dead copy of a categories page) |
| coupons/Trashes.vue | 226 | NOT routed (copy of menu-setup order-discounts trash page) |
| coupons/steps/Availability.vue | 91 | NOT imported anywhere (copy of menu-setup/order-discounts/steps) |
| coupons/steps/DiscountDetails.vue | 417 | NOT imported anywhere |
| coupons/steps/OrderTypes.vue | 268 | NOT imported anywhere |
| coupons/steps/ScheduleDiscount.vue | 88 | NOT imported anywhere |
| transactions/Home.vue | 9 | `/wallet` parent (router-view) |
| transactions/index.vue | 413 | `/wallet/transactions` name `transactions` (permission commented out → none) |
| transactions/Form.vue | 291 | NOT routed (copy of users/Form.vue) |
| transactions/charge/Form.vue | 159 | `/wallet/charge-form` name `charge-form` (no permission) |
| transactions/withdrawals/Form.vue | 193 | `/wallet/withdrawals-form` name `withdrawals-form` (no permission) |
| withdrawals/Home.vue | 9 | `/withdrawals` parent |
| withdrawals/index.vue | 722 | `/withdrawals` name `withdrawals` perm `["withdrawals","index"]` |
| withdrawals/Show.vue | 168 | NOT routed; imports non-existent `./show/*.vue` (withdrawals has no `show/` folder); copy of returned-orders/Show.vue (GET `return_orders/:id`) |

All `Home.vue` files are identical: `<router-view />` only.

---

#### B. API call inventory

Legend: **LIVE** = reachable from a routed screen; **DEAD-UI** = code exists in a routed screen but the triggering UI is never rendered; **ORPHAN** = file not routed/imported. Backend cross-ref (Laravel `routes/api/dashboard.php`) added where it matters for the .NET rewrite.

### B1. Orders

**[B1.1] LIVE** `orders/index.vue:681` | GET | `"orders"` → `GET /api/dashboard/orders` | global axios
- Query (URLSearchParams, ALL always appended, empty string when unset, in this order): `from_date` (route.query.from_date), `pay_type` (route.query.pay_type), `user_id` (← route.query.**user**), `provider_id` (← route.query.**provider**), `to_date`, `status`, `match_order_code`, `page` (`+route.query.page || 1`). `keyword` COMMENTED.
- Filter UI (`base-filter name="Order" :keyword="false"`), inputs:
  - `user` select, url `clients_without_pagination` (base-filter → GET `clients_without_pagination`)
  - `provider` select, url `providers_without_pagination`
  - `status` static options ids: `""`(All), `pending`, `preparing` (label STATUS.accepted), `in_the_way`, `delivered`, `finished`, `provider_reject`, `provider_cancel`, `client_cancel`
  - `match_order_code` text
  - `pay_type` static: `cash`, `wallet`, `card`
  - `from_date`, `to_date` type date (filters/BaseDate emits `yyyy-MM-dd`)
- Response read: `res.data.data` (array → items), `res.data.meta` (→ base-pagination). Also reads `res.data.data.canceled_orders`, `.delivered_orders`, `.match_order_code`, `.shipping_orders`, `.pending_orders` (on the array → always undefined; stats cards are commented out anyway).
- Per-row fields read (table headers keys: `match_order_code`, `client.full_name`, `provider`, `price_details.total_price`, `address.location_description`, `pay_type`, `status`, `actions`):
  - `item.id`, `item.match_order_code`
  - `item.client.id`, `item.client.avatar` (image URL), `item.client.full_name`
  - `item.provider` (nullable → shows "notFound"), `item.provider.id`, `.avatar`, `.full_name`
  - `item.price_details.total_price`, `item.price_details.currency` (rendered `${total_price} ${currency}`, raw — no toFixed)
  - `item.address.location_description` (→ Google Maps search link `https://www.google.com/maps/search/?api=1&query=` + encodeURIComponent)
  - `item.pay_type` (displayed raw)
  - `item.status` (→ getStatusColor), `item.status_trans` (displayed text)
  - slots for non-header keys (never render): `item.items[].product_detail.name`, `item.shipping_company.name`, `item.user_cancel_reason`, `item.desc_status_trans`, `item.total` (`.toFixed(2)` + `$t('SAR')`), `item.created_at` (`new Date(..).toLocaleDateString(ar-eg|en-us, {day:numeric, month:2-digit, year:numeric})`).
- Errors: swallowed (`.catch(() => loading=false)`).

**[B1.2] LIVE** `orders/index.vue:390` | DELETE (via `<Deleter :url="`orders/${item.id}`" :id="item.id" method="DELETE" @remove="items.splice(index, 1)">`) → `DELETE /api/dashboard/orders/{id}`. Backend: `apiResource('orders')->only(index,show,destroy)` ✔.

**[B1.3] DEAD-UI** `orders/index.vue:737` `cancelOrder(values, id, status)` | POST | `` `change_status/${id}` `` → `POST /api/dashboard/change_status/{id}`
- Body **FormData**: `status` = `provider_reject` (from pending row) | `provider_cancel` (from in_the_way row) | **`undefined` string** (from preparing row: `cancelOrder(values, item.id)` passes no status); `rejected_reason` = form field `reject_reason` (yup required). `_method=PUT` COMMENTED.
- Response: `res.data.message` (toast.success), `res.data.data.status` (patched into row via `el.id == id`).
- Error: `err.response.data.message` → toast.error.
**[B1.4] DEAD-UI** `orders/index.vue:761` `acceptOrder(id, status)` | POST | `` `change_status/${id}` `` FormData `status` ∈ `preparing` (from pending), `in_the_way` (from preparing), `delivered` (from in_the_way), `finished` (from a duplicate unreachable `in_the_way` branch).
- Response: `res.data.data.status`, `res.data.message || res.data.messages` (toast.success).
- Error: `err.response.data.message` → fail modal for 3 s.
- WHY DEAD: the buttons live in slot `item.status_trans`, but no header has key `status_trans` (commented out) → never rendered.
- BACKEND NOTE: in Laravel `change_status/{Withdrawal_request_id}` is **WithdrawalController@changeStatus** (accepts only `status in:accepted,rejected` + `rejected_reason`). So this order-status UI, if ever re-enabled, would hit the withdrawal endpoint. There is no admin order status-change endpoint in the current backend.

**[B1.5] LIVE** `orders/Show.vue:74-75` | GET | `` `orders/${route.params.id}` `` → `GET /api/dashboard/orders/{id}`; re-fetched whenever `route.params.id` changes (watch immediate).
- Response: `res.data.data` → `order`. Errors swallowed.
- Fields consumed by the Show page and children (exact paths):
  - Show.vue: `order.id` (breadcrumb/title); whole `order` passed to `<recept :invoice="order" :print :hide-details="true">` (`@/components/order/Recept.vue` — components agent scope) for printing.
  - OrderStatus.vue: `order.status` (getStatusColor), `order.desc_status_trans` (text), `order.is_payment` (compared `=== 'not_paid'` → red; any other → green; also `$t('LABELS.${order.is_payment}')`), `order.pay_type` (`$t('LABELS.${order.pay_type}')` → expects i18n keys like `cash`/`wallet`/`card`), `order.order_status[]` (timeline): `.key` (v-for key + `$t('STATUS.${key}')`), `.icon` (img src, full URL expected), `.status` compared `== 'done'` / `== 'waiting'` / else (in-progress yellow).
  - OrderDetails.vue: `item.status` (`$t('STATUS.${status}')` + color), `item.id`, `item.distance` (raw), `item.price_details.total_price`, `item.price_details.currency`, `item.provider_reject_reason` (shown if truthy); provider block: `item.provider.avatar`, `.full_name`, `.email`, `.phone`, `.phone_code` (rendered `+{phone_code}{phone}`, so phone_code WITHOUT leading `+`), `.country.name`; client block: `item.client.avatar`, `.full_name` (accessed WITHOUT `?.` → `client` must be non-null), `.email`, `.phone`, `.phone_code`, `.country.name`; address: `item.address.country.name`, `.city.name`, `.location_description`, `.postal_code`, `.lat`, `.lng` (Google Maps directions link `https://www.google.com/maps/dir/?api=1&origin=...&destination=${lat},${lng}`; uses `navigator.geolocation`).
  - CustomerDetails.vue: only `item.client` truthiness (renders empty div).
  - OrderSummary.vue: `order.items[]`: `.id`, `.price` (**`.toFixed(2)` without `?.` → must be a JSON number, a numeric string throws**), `.total_price?.toFixed(2)` (number), `.product_detail.media[0].image`, `.product_detail.name`, `.product_detail.quantity`, `.product_detail.currency`; `order.price_details.`: `app_price` (toFixed → number), `app_percentage` (raw + "%"), `total_item_price_before_discount` (toFixed), `total_item_price_after_discount` (toFixed), `shipping_price` (toFixed), `vat_price` (raw), `vat_percentage` (raw + "%"), `discount_value` (toFixed), `total_price` (`order.price_details.total_price?.toFixed(2)` — **no `?.` on price_details** in orders copy), `currency`; `order.note` (optional).
  - Commented-out paths (COMMENTED): `item.created_at`, `item.order_type`, `item.provider.facility_type.name`, `item.provider.created_at`, `item.client.created_at`, `order.shipping_company.name`.

**[B1.6] ORPHAN** `orders/show/ChangeStatus.vue:248-249` (also identical in returned-orders/show and rates/show) | PUT | `` `order/${route.params.id}/change_status` `` JSON `{ status }` with status ∈ `admin_processing`, `admin_shipping`, `admin_delivered`. Response `res.data.message` (toast), `res.data.data` (emit `update-status`). Error `err.response.data.message`. Prop `current_status` (String). Never mounted. No backend route.

### B2. Returned orders

**[B2.1] LIVE** `returned-orders/index.vue:509-510` | GET | `"return_orders"` → `GET /api/dashboard/return_orders`
- Query (URLSearchParams, always appended): `page` (`+route.query.page || 1`), `from_date`, `user_id` (← route.query.user), `provider_id` (← route.query.provider), `to_date`. (keyword COMMENTED; status/pay_type filters COMMENTED.)
- Filter inputs: `user` (url `clients_without_pagination`), `provider` (url `providers_without_pagination`), `from_date`, `to_date` (date).
- Response: `res.data.data` (array), `res.data.meta`.
- Headers keys: `index` (row number), `order.id`, `client.full_name`, `provider`, `return_order_items`, `total_returned_price`, `created_at`, `actions`.
- Row fields read: `item.id`, `item.order.id` (link `/orders/show/{order.id}`), `item.client.id/.avatar/.full_name`, `item.provider.id/.avatar/.full_name`, `item.return_order_items[]` (truthy check) → `[].id`, `[].item.id` (link `/products/show/{id}`), `[].item.product_detail.name`; `item.total_returned_price?.toFixed(2)` (**must be number**, no currency shown); `item.created_at` (`new Date()` → toLocaleDateString day numeric/month 2-digit/year numeric, `ar-eg`/`en-us`).
- Non-header slots (never render): `shipping_company.name`, `pay_type`, `price_details.total_price/currency`, `status`, `status_trans`, `distance`, `total`; slots `item.client` / `item.retailer` hard-code "Hassan Tarek" / "Abdallah provider" (not rendered because `client`/`retailer` aren't header keys).

**[B2.2] LIVE** `returned-orders/index.vue:225` Deleter `` url=`delete_return_order/${item.id}` `` method `DELETE` → `DELETE /api/dashboard/delete_return_order/{id}`. BACKEND: route does NOT exist in dashboard (only provider API has `POST delete_return_order/{id}`); dashboard `apiResource('return_orders')->only('index','show')` → no delete. Currently 404/405.

**[B2.3] DEAD** `returned-orders/index.vue:555` and `:579` — same `cancelOrder`/`acceptOrder` POST `change_status/${id}` FormData (`status`, `rejected_reason`) as B1.3/B1.4; there is no template slot calling them at all (pure dead code).

**[B2.4] LIVE** `returned-orders/Show.vue:66` | GET | `` `return_orders/${route.params.id}` `` → `res.data.data` → `order`, then rendered with the SAME child components as orders Show (OrderStatus, OrderDetails, CustomerDetails, OrderSummary, Recept). So the return-order show response is expected to carry the ORDER shape: `id`, `status`, `desc_status_trans`, `is_payment`, `pay_type`, `order_status[] {key,icon,status}`, `distance`, `price_details{...}`, `provider_reject_reason`, `provider{...}`, `client`, `address{...}`, `items[] {id, price, total_price, product_detail{media[0].image,name,quantity,currency}}`, `note`. Breadcrumb `name: t("returnedOrders")` (top-level key, not LABELS.).
- returned-orders/show/OrderDetails.vue difference: the "Client Details" block reads **`item.provider.*`** (avatar, full_name, email, phone, phone_code, country.name) instead of `item.client.*` → shows provider twice (bug). Uses `?.` everywhere; provider country `<li>` without v-if.
- returned-orders/show/OrderSummary.vue: `item.product_detail.media[0]?.image`, `.name`, `.quantity`, `.currency` WITHOUT `?.` (product_detail required); `order.price_details?.total_price?.toFixed(2)`.

### B3. Rates

**[B3.1] LIVE** `rates/index.vue:485-486` | GET | `"rates"` → `GET /api/dashboard/rates`
- Query (URLSearchParams): `from_date`, `to_date`, `page` (`+route.query.page || 1`). (pay_type/user_id/provider_id/status/keyword COMMENTED.)
- Filter inputs: `user` (url `clients_without_pagination`) — rendered but its value (route.query.user) is NOT sent (user_id commented) → filter has no effect; `from_date`, `to_date`.
- Response: `res.data.data`, `res.data.meta`.
- Headers keys: `user.full_name`, `provider`, `provider_product`, `order.id`, `rate`, `review` (actions header COMMENTED).
- Row fields: `item.user.id/.avatar/.full_name` (NOTE: `user`, not `client`), `item.provider.id/.avatar/.full_name`, `item.provider_product.id`, `.name`, `.media[0].image` (**`media[0].image` without `?.` on [0]** → empty media array throws), `item.order.id` (link `/orders/show/{id}`), `item.rate` (displayed `⭐ ${rate}`), `item.review` (comment text).
- Non-header slots (never render): `id`, `items[].product_detail.name`, `shipping_company.name`, `pay_type`, `price_details.*`, `status`, `status_trans`, `distance`, `total`.

**[B3.2] DEAD-UI** `rates/index.vue:216` Deleter `` `rates/${item.id}` `` DELETE — `actions` header commented → never rendered. (Backend `apiResource('rates')->only(index,show,destroy)` exists.)
**[B3.3] DEAD** `rates/index.vue:530`, `:554` POST `change_status/${id}` (copy-paste, never called).
**[B3.4] ORPHAN** `rates/Show.vue:66` GET `` `orders/${route.params.id}` `` (not routed).

### B4. Coupons

**[B4.1] LIVE** `coupons/index.vue:293-294` | GET | `"coupon"` → `GET /api/dashboard/coupon` (singular)
- Query (axios params object): `page` (`route.query.page || 1`, NOT coerced to number), `code` (route.query.code), `start_at` (← route.query.**from_date**, `yyyy-MM-dd`), `end_at` (← route.query.**to_date**). Empty → `""`.
- Filter (`base-filter name="coupon" :keyword="false"`, button "new" → push `/coupons/form`): inputs `code` (text), `from_date` (date), `to_date` (date).
- Response: `res.data.data` (array), `res.data.meta`.
- Headers keys: `index`, `image`, `code`, `discount_type`, `discount_amount`, `max_discount`, `max_used_num`, `max_used_for_user`, `created_at`, `start_at`, `end_at`, `is_active`, `actions`.
- Row fields: `item.id`, `item.image` (img URL), `item.code`, `item.discount_type` (raw text, expected `value`|`percentage`), `item.discount_amount` (raw), `item.max_discount` (raw), `item.max_used_num`, `item.max_used_for_user`, `item.created_at`, `item.start_at`, `item.end_at` (all three via `new Date(x).toLocaleDateString(ar-eg|en-us, {day numeric, month 2-digit, year numeric})` → must be JS-parseable), `item.is_active` (truthy → "Active"/finished color, falsy → "Inactive"/refused color).
- Unrendered slot `item.amount_value` reads `amount_value`, `amount_type == 'value'`, `currency`.
- Watch handler calls `selectedRows.value = []` before `selectedRows` is declared (TDZ-safe at runtime since callback runs later).

**[B4.2] LIVE** `coupons/index.vue:133` Deleter `` `coupon/${item.id}` `` method `DELETE`, `@remove="items.splice(index, 1)"` (index correctly destructured here) → `DELETE /api/dashboard/coupon/{id}` (backend `apiResource('coupon')` ✔).

**[B4.3] LIVE** `coupons/Form.vue:257` (edit only, when `route.params.id`) | GET | `` `coupon/${route.params.id}` ``
- Response `res.data.data` mapped: `code`→code, `start_at`→from (date part, used as BaseDate value), `start_time`→fromTime (time `HH:mm`), `end_at`→to, `end_time`→toTime, `max_used_for_user`→limitPerUser, `max_used_num`→num, `is_active`→is_active, `max_discount`→maxValue, `discount_type`→type, `discount_amount`→value, `image`→preview (URL).
- So the show response must expose **separate** `start_at` (date) + `start_time` and `end_at` + `end_time`. No error handler (loader stays forever on failure).

**[B4.4] LIVE** `coupons/Form.vue:222-223` | POST | create: `` `coupon` `` → `POST /api/dashboard/coupon`; edit: `` `coupon/${route.params.id}` `` with FormData `_method=PUT` (method spoofing) → `POST /api/dashboard/coupon/{id}`.
- Body **FormData** (append order): `_method`=`PUT` (edit only), `image` (File, only if a new file chosen; base-file `:returnFile="true"`), `start_at` = `` `${from} ${fromTime}` `` → **`yyyy-MM-dd HH:mm`** (BaseDate date → `yyyy-MM-dd`; time picker `is24` → `HH:mm`), `end_at` = `` `${to} ${toTime}` `` same format, `code`, `max_used_for_user` (← limitPerUser), `max_used_num` (← num), `is_active` = `+initialValues.is_active` → **"1"/"0"**, `discount_type` ∈ `value` | `percentage`, `discount_amount` (← value), `max_discount` (← maxValue). Numbers sent as strings (FormData).
- Response: `res.data.message` (toast after 300 ms) → push `/coupons`. Error: `e.response.data.message` → toast.error (no per-field `errors` read).
- Validation (client): code, num, limitPerUser, type, value, maxValue, from, to, fromTime, toTime required; image required unless preview.
- Auto code: `Math.random().toString(36).substring(2,6).toUpperCase()` (4 chars).

**[B4.5] ORPHAN** `coupons/Trashes.vue:508-509` GET `"order_discount/trashed"` params `keyword`, `is_active` (← route.query.status), `amount_type` (← route.query.type: ``/`value`/`percentage`), `page` (+). Response `res.data.data`, `res.data.meta`; row fields `name`, `code`, `amount_value`, `currency`, `amount_type`, `deleted_at`, `added_by.full_name`.
  - Indirect (ORPHAN): `<multi-archive url="restore_ids" model="order_discounts" :items="selectedRows">`; `<action-menu :restore="true" name="order_discount">`; `<Restore :url="`order_discount/restore/${item.id}`">`.
**[B4.6] ORPHAN** `coupons/steps/Availability.vue:76` GET `availabilities` → `res.data.data` (options for AvailabilitySelect `modal-name="order_availability"`); emits form values `{availabilities}`.
**[B4.7] ORPHAN** `coupons/steps/OrderTypes.vue:137` GET `pos_order_type` params `{ id: route.params.id || "", type: "order_discounts" }` → `res.data.data` object `{name: bool}`; emits `pos_order_type` = JSON.stringify({name: status}).
**[B4.8] ORPHAN** `coupons/steps/OrderTypes.vue:162` GET `online_order_type` same params → `res.data.data` object keys prefixed `web_` / `app_` → boolean; emits `online_order_type` = JSON.stringify(...), `has_pos`, `has_online`.
- `coupons/steps/DiscountDetails.vue` and `ScheduleDiscount.vue`: no HTTP (emit only). DiscountDetails `handleSubmit` references undefined `nameAr`, `nameEn`, `couponCode`, `maxNum`, `limitPerUser`, `minCost` refs (would throw) — dead anyway.

### B5. Transactions / Wallet

**[B5.1] LIVE** `transactions/index.vue:323-324` | GET | `"all_transations"` (sic — "transations") → `GET /api/dashboard/all_transations`
- Query (URLSearchParams): `user_type` (← route.query.**type**; filter UI with options `user`/`trader`/`admin` is COMMENTED so only via URL), `keyword` (route.query.keyword), `page` (`+route.query.page || 1`).
- Response: `res.data.data`, `res.data.meta`.
- Headers keys: `object.key_data.full_name`, `object.key_data.phone`, `type`, `amount`, `balance_before`, `balance_after`, `currency`, `create_at` (sic, not created_at), `create_time`.
- Row fields: `item.object.key_data.avatar`, `item.object.key_data.full_name` (both WITHOUT `?.` → `object.key_data` mandatory on every row), `item.object.key_data.phone` (link `tel${phone}` — missing colon), `item.type`, `item.amount`, `item.balance_before`, `item.balance_after`, `item.currency`, `item.create_at`, `item.create_time` — all displayed raw (backend decides formatting).
- BACKEND NOTE: `all_transations` exists only in client/provider API files; dashboard has `transactions/{user_id}` (WalletController@transactions) instead. The dashboard page as written calls a non-existent dashboard route.
**[B5.2] DEAD-UI** `transactions/index.vue:348` POST `` `change-user-status/${id}` `` FormData `status`=`refused`, `notes`=reject_reason → response `res.data.data.status`; error `err.response.data.message`. Slot `item.action` not in headers.
**[B5.3] DEAD-UI** `transactions/index.vue:370` POST `` `change-user-status/${id}` `` **JSON** `{ status: "accepted" }` → `res.data.data.status`; error `err.response.data.message`.
**[B5.4] DEAD-UI** indirect: `<global-switcher :url="`Transactions/${item.id}/toggle-active-user`" v-model:modalValue="item.is_admin_active_user">`, `<global-switcher :url="`Transactions/${item.id}/toggle-ban-user`" v-model:modalValue="item.is_ban">`, `<Deleter :url="`Transactions/${item.id}`" method="DELETE">` (capital-T URLs; none rendered — headers commented).

**[B5.5] LIVE** `transactions/charge/Form.vue:386-387` | POST | `"charge"` → `POST /api/dashboard/charge`
- Body **FormData**: `amount` (number input → string), `transaction_id` (text). Both required (yup).
- Response: `res.data.message` (toast after 300 ms); no redirect. Error: `e.response.data.message`.
- BACKEND NOTE: Laravel dashboard route is `POST charge/{user_id}` → frontend sends no user id → 404/405 today. Semantics look like "admin charges own wallet with a payment transaction_id".
- COMMENTED: `GET charge` getData.

**[B5.6] LIVE** `transactions/withdrawals/Form.vue:579-580` | POST | `"withdrawals"` → `POST /api/dashboard/withdrawals` (backend `apiResource('withdrawals')` store ✔)
- Body **FormData**: `amount`, `bank_name`, `city`, `branch`, `account_number` (number input → string, may lose leading zeros), `iban`. All required.
- Response: `res.data.message` toast; no redirect. Error `e.response.data.message`.
- COMMENTED: `GET Withdrawals`.

**[B5.7] ORPHAN** `transactions/Form.vue` (users form copy): GET `` `users/${route.params.id}` `` (reads `full_name`, `email`, `phone`, `country`, `image ?? logo`, `id`); POST `users` or `` `users/${values.id}` `` + `_method=PUT`, FormData `image`, `full_name`, `phone`, `phone_code` (← phoneCode.phone_code), `email`, `user_type`=`"user"`, `password` (if set). Indirect: `<base-phone url="countries">`, `<base-file modalName="users" modalType="image">`. Not routed.

### B6. Withdrawals (admin approval)

**[B6.1] LIVE** `withdrawals/index.vue:559-560` | GET | `"withdrawals"` → `GET /api/dashboard/withdrawals`
- Query: only `page` (`+route.query.page || 1`). (base-filter COMMENTED; inputs array with client/provider/order statuses/pay_type/dates is defined but unused.) Backend supports `status` filter, frontend never sends it.
- Response: `res.data.data`, `res.data.meta`.
- Headers keys: `index`, `client.full_name`, `account_number`, `bank_name`, `amount`, `status_trans` (column titled "Actions"), `created_at`.
- Row fields: `item.id`, `item.client.id/.avatar/.full_name` (link `/users/show/{client.id}`), `item.account_number`, `item.bank_name`, `item.amount` (raw), `item.status` (`$t('STATUS.${status}')` + getStatusColor; `== 'pending'` shows accept/reject buttons), `item.created_at` (`new Date()` → toLocaleDateString; backend currently sends `Y-m-d`).
- Backend WithdrawalResource (for reference) returns: `id`(int), `bank_name`, `branch`, `account_number`, `iban`, `city`, `status`, `amount`(float), `currency`, `rejected_reason`, `client` (SimpleClientResource), `created_at` (`Y-m-d`). Matches consumer.

**[B6.2] LIVE** `withdrawals/index.vue:604-605` reject (`cancelOrder(values, item.id, 'rejected')`) | POST | `` `change_status/${id}` `` → `POST /api/dashboard/change_status/{id}`
- Body **FormData**: `status`=`rejected`, `rejected_reason` (← reject_reason textarea, required). `_method` COMMENTED.
- Response: `res.data.message` (toast.success) then refetch list. Error: `err.response.data.message` toast.error.
**[B6.3] LIVE** `withdrawals/index.vue:629-630` accept (`acceptOrder(item.id, 'accepted')`) | POST | `` `change_status/${id}` `` FormData `status`=`accepted`.
- Response: `res.data.message || res.data.messages` toast, refetch. Error: `err.response.data.message` shown in fail modal 3 s (backend returns 422 `{status:'fail', data:null, message}` when wallet balance < amount).
- Backend validation: `status required|in:accepted,rejected`, `rejected_reason nullable|string|min:3|max:255|required_if:status,rejected`.

**[B6.4] COMMENTED** `withdrawals/index.vue:268` Deleter `` `withdrawals/${item.id}` `` DELETE.
**[B6.5] ORPHAN** `withdrawals/Show.vue:66` GET `` `return_orders/${route.params.id}` `` (copy; broken imports). The live list's "show" link (actions slot) points to `/returned-orders/show/{withdrawal.id}` but `actions` isn't a header → not rendered.

### B7. Shared-component calls triggered from this scope (endpoint props only)
| Component | Where | Props → HTTP |
|---|---|---|
| base-filter select `url` | orders, returned-orders (user+provider), rates (user only) | `clients_without_pagination`, `providers_without_pagination` (GET; backend ✔ both) |
| Deleter | orders `orders/${id}`; returned-orders `delete_return_order/${id}`; coupons `coupon/${id}`; rates `rates/${id}` (not rendered); transactions `Transactions/${id}` (not rendered) | all `method="DELETE"` |
| base-pagination | all list pages | `:item="res.data.meta"` (expects Laravel paginator meta: current_page/last_page/total etc. — see components agent) |
| base-file | coupons/Form `:returnFile="true"` id `image` (no upload call; File object kept) ; transactions/Form (orphan) `modalName="users" modalType="image"` | |
| base-select | coupons/Form `types` local options (`value`,`percentage`) | no HTTP |
| Recept (`@/components/order/Recept.vue`) | orders/Show, returned-orders/Show | `:invoice="order"` — consumes the order show payload |
| multi-archive / action-menu / Restore | coupons/Trashes (ORPHAN) | `restore_ids` model `order_discounts`; name `order_discount`; `order_discount/restore/${id}` |
| global-switcher | transactions/index (not rendered) | `Transactions/${id}/toggle-active-user`, `Transactions/${id}/toggle-ban-user` |
| AvailabilitySelect | coupons/steps/Availability (ORPHAN) | modal-name `order_availability` |
| base-phone | transactions/Form (ORPHAN) | `url="countries"` |

---

#### C. Per screen

- **Orders list** (`/orders`, router perm `order.index`): admin browses orders with filters client/provider/status/match_order_code/pay_type/date range; view → `/orders/show/:id`; delete via Deleter. Calls B1.1, B1.2 (+ base-filter selects). Status-change buttons exist in code but are not rendered (B1.3/B1.4). Reads route.query: from_date, pay_type, status, to_date, provider, user, match_order_code, page, keyword.
- **Order show** (`/orders/show/:id`, perm `order.show`): read-only details + timeline + price summary + print invoice (Recept). Calls B1.5. Route param `id`.
- **Returned orders list** (`/returned-orders`): filters client/provider/date; link to parent order; view; delete (broken route). B2.1, B2.2.
- **Returned order show** (`/returned-orders/show/:id`): same order-shaped view of `return_orders/{id}`. B2.4.
- **Rates list** (`/rates`, perm `order.index`): list of product ratings (user, provider, product, order, stars, comment) with date filter. B3.1.
- **Coupons list** (`/coupons`): filter by code/start/end; edit; delete. B4.1, B4.2.
- **Coupon form** (`/coupons/form[/:id]`): create/edit coupon (image, code, usage limits, type value/percentage, amount, max discount, start/end date+time, active). B4.3, B4.4. Emits nothing.
- **Wallet transactions** (`/wallet/transactions`, no permission): read-only ledger list. B5.1.
- **Charge wallet** (`/wallet/charge-form`): amount + transaction_id. B5.5.
- **Withdrawal request form** (`/wallet/withdrawals-form`): admin submits a withdrawal (amount + bank details). B5.6.
- **Withdrawals approval** (`/withdrawals`, perm `withdrawals.index`): list of withdrawal requests; pending rows get accept / reject(with reason). B6.1–B6.3.
- No in-component permission helper calls anywhere in scope; permissions only via router meta.

#### D. Realtime / storage / i18n
- No pusher/socket/Echo/firebase/setInterval; no localStorage/sessionStorage/cookies.
- `setTimeout` only for toast delay (300 ms) and auto-closing fail modal (3000 ms).
- `navigator.geolocation.getCurrentPosition` in OrderDetails.vue (for Google Maps directions origin).
- Backend-driven i18n keys: `$t('STATUS.${item.status}')` (orders show, withdrawals), `$t('STATUS.${status.key}')` (order_status timeline keys), `$t('LABELS.${order.pay_type}')`, `$t('LABELS.${order.is_payment}')` (needs keys such as `not_paid`, `paid`, `cash`, `wallet`, `card`), coupon list unrendered `$t(item.amount_type)`. Any new status/pay_type value from .NET must already exist in the i18n files. Backend-translated strings displayed directly: `status_trans` (orders list), `desc_status_trans` (order show).
- Status values seen (for getStatusColor/i18n): orders filter `pending, preparing, in_the_way, delivered, finished, provider_reject, provider_cancel, client_cancel`; order dead-UI transitions `preparing, in_the_way, delivered, finished, provider_reject, provider_cancel`; orphan ChangeStatus `admin_processing, admin_shipping, admin_delivered`; commented stats `pending, admin_shipping, admin_delivered, admin_rejected`; timeline step `status` `done | waiting | (other = current)`; `is_payment` `not_paid | other`; withdrawals `pending | accepted | rejected`; transactions dead `refused | accepted`.

#### E. Oddities
1. **`change_status/{id}` is a withdrawal endpoint in Laravel** but copies of order "accept/cancel" code POST to it from orders, returned-orders and rates (dead UI/dead code). Only withdrawals/index.vue legitimately uses it. .NET must keep `POST change_status/{id}` = withdrawal status change (FormData `status`, `rejected_reason`).
2. Orders list status action buttons are in slot `item.status_trans` while headers use key `status` → buttons never render. A preparing-row cancel passes no status → would send literal `"undefined"`. Duplicate unreachable `v-else-if="item.status == 'in_the_way'"` branch (finished).
3. `items.splice(index, 1)` in orders, returned-orders, rates Deleter `@remove` — `index` is not destructured from the slot (`{ item }` only) → `splice(undefined,1)` removes the FIRST row visually. Coupons/transactions destructure correctly.
4. `delete_return_order/{id}` (DELETE) — not a dashboard route (provider API has it as POST). Will 404/405.
5. `all_transations` (typo) — not a dashboard route (exists in client/provider APIs). Dashboard has `transactions/{user_id}`.
6. `POST charge` — Laravel expects `charge/{user_id}`.
7. Transactions column keys `create_at` (typo) and `create_time`; `tel${phone}` link missing colon; breadcrumb path `/Transactions` (route is `/wallet/transactions`); all Transactions/* URLs capitalized.
8. `rates` filter shows client select but `user_id` is never sent. Rates `actions` header commented → Deleter never shown.
9. Orders list reads stats (`canceled_orders` etc.) off `res.data.data` array → always undefined (stats UI commented).
10. returned-orders OrderDetails "Client Details" section shows `item.provider.*` (copy bug).
11. Return-order show reuses the order view → `return_orders/{id}` must return order-shaped payload (`items`, `price_details`, `order_status`, `address`, ...); returned list instead expects `order.id`, `return_order_items[].item.product_detail.name`, `total_returned_price` (number).
12. Number-type assumptions (`.toFixed` crashes on strings/null when no `?.`): `items[].price` (orders/returned/rates OrderSummary), `items[].total_price`, `price_details.app_price/total_item_price_before_discount/total_item_price_after_discount/shipping_price/discount_value/total_price`, `total_returned_price`. In orders copy `order.price_details.total_price` lacks `?.` on `price_details` → `price_details` required. `vat_price`, `app_percentage`, `vat_percentage`, `distance`, `amount`, `balance_*`, coupon `discount_amount`/`max_discount` displayed raw.
13. Non-null assumptions: `item.client.avatar/full_name/...` in orders OrderDetails (no `?.`); `item.object.key_data.*` in transactions; `provider_product.media[0].image` in rates; `product_detail.*` in returned/rates OrderSummary.
14. Loose comparisons: `el.id == id`, `status.status == 'done'`, `item.status == 'pending'`; strict: `order.is_payment === 'not_paid'`, `initialValues.type === 'percentage'`.
15. Dates: filters send `from_date`/`to_date` as `yyyy-MM-dd` (coupons remap to `start_at`/`end_at` query names!). Coupon form sends `start_at`/`end_at` as `"yyyy-MM-dd HH:mm"` but reads back separate `start_at`(date) + `start_time` and `end_at` + `end_time`. List dates parsed with `new Date()` → must be ISO-ish/`Y-m-d` parseable.
16. Coupon Form `getData` reassigns `initialValues = {...}` (plain object replacing the reactive) — works only because the form isn't rendered until loading=false; `is_active` sent as `"1"`/`"0"`. No error handler on getData.
17. Coupon API uses singular `coupon` for list/show/store/update/delete.
18. Orphans/broken imports: `coupons/Show.vue` (missing ./show/*), `withdrawals/Show.vue` (missing ./show/*), `*/show/Items.vue` (missing ./ItemsDetails/*), `*/show/ChangeStatus.vue` (PUT `order/{id}/change_status`, no backend route), `rates/Show.vue`, `coupons/Trashes.vue`, `coupons/steps/*` (copies of menu-setup/order-discounts; DiscountDetails handleSubmit references undefined refs), `transactions/Form.vue` (users form copy).
19. Hard-coded placeholder titles in returned-orders slots `item.client` = "Hassan Tarek", `item.retailer` = "Abdallah provider" (not rendered); orders/returned/rates `item.order_type` slot hard-codes "Cash".
20. Hard-coded external hosts: `https://www.google.com/maps/search/?api=1&query=` (orders list), `https://www.google.com/maps/dir/?api=1&origin=...` with fallback origin text `'Cuurent Location'` (typo) in OrderDetails. No secrets.
21. Withdrawals list defines `item.status` slot twice; filter inputs (order statuses) unused; actions link would go to `/returned-orders/show/{withdrawal.id}` (wrong, unrendered).
22. COMMENTED calls (list): orders/returned/rates/withdrawals `PUT order/${id}/change_status {status:"admin_accept"}`; withdrawals Deleter `withdrawals/${id}`; charge `GET charge`; withdrawals form `GET Withdrawals`; coupons `MultiArchive url="delete_ids" model="order_coupons"`, `global-switcher model="order_coupons"`, archive link `//order-coupons/archived`; orders/returned/rates `params keyword`; returned/rates status/pay_type/user/provider filters.

---
Call-site count: 47 call sites (direct axios calls + endpoint-bearing component usages) — 17 LIVE (+2 base-filter select endpoints `clients_without_pagination` / `providers_without_pagination`), 12 DEAD-UI/DEAD-code in routed files, 16 in ORPHAN files.

## Appendix F — source: `F-company-a-to-f.md`

### F — src/views/company/{contacts, tickets, about, admins, banks, blogs, blogsPage, brands, cancel-reasons, categories, categories1, colors, deals, events, eventsPage, facility, features}

All calls use the global axios (base `{host}/api/dashboard`) unless stated. Paths below relative to `src/views/company/`.

#### A. Files read
(see table at end of file)

#### B/C. contacts

### contacts/Home.vue (9) — `<router-view/>` wrapper. No calls.

### contacts/index.vue (237) — Contact-us messages list
- **B-C1** `contacts/index.vue:182-185` | GET | `"contacts"` -> `/api/dashboard/contacts` | global axios
  - Query (URLSearchParams): `page` = `+route.query.page || 1`; `keyword` = `route.query.keyword || ""` (always sent, empty string when absent).
  - Response read: `res.data.data` (array -> items), `res.data.meta` (paginator object passed to `<base-pagination :item>`).
  - Per item: `item.image` (avatar URL), `item.full_name`, `item.email`, `item.content`, `item.created_at` (parsed with `new Date()` -> must be JS-parseable ISO string; displayed `toLocaleDateString(ar-eg|en-us,{day numeric, month 2-digit, year numeric})` + `toLocaleTimeString({hour, minute, hour12})`), `item.read_at` (nullable; falsy => "Unread" label + red badge "1"), `item.id` (router link `/contacts/show/${item.id}`).
  - Error: swallowed (`loading=false`).
- `<base-filter name="Contacts" :inputs="[]" :keyword="true" icon="">` — shown if `items.length || dataFilterd`; `@action` opens Reasons modal (ticket types modal — see contacts/reasons).
- Re-fetches on any `route.query` change. Imports `useAppAuth` but unused. No permission checks.
- Header `status` column COMMENTED (lines 157-162).

### contacts/Show.vue (112) — single contact message
- **B-C2** `contacts/Show.vue:50-55` | GET | `` `contacts/${route.params.id}` `` | global axios
  - Query: `keyword` = `route.params.keyword || ""` (note: reads route.**params**.keyword, always "" in practice).
  - Response: `res.data.data` -> `contact` (ContactType: `id, status, email, full_name, created_at, read_at, content, replies[]`).
  - Error swallowed. Refetch on `route.params.id` change (immediate).
  - NOTE: backend presumably marks message read on show (read_at is shown) — consumer does not call a separate mark-read endpoint.

### contacts/show/ContactDetails.vue (128)
- Reads `contact.created_at`, `contact.read_at` (new Date -> toLocaleDateString with hour/min, then `.replace("at","-").replace("pm","PM").replace("am","AM")`), `contact.full_name`, `contact.email`, `contact.content`.
- **B-C3** `ContactDetails.vue:116-117` | GET | `` `close-contact/${props.contact.id}` `` | global axios — DEAD in practice: the button that opens confirmModal is COMMENTED (lines 7-15); ConfirmModal still in template but unreachable.
  - Response: `res.data.message` (toast.success), `res.data.data.status` -> `contact.status`.
  - Error: `toast.error(e.message)` (axios message, not backend message).

### contacts/show/ContactReplies.vue (183) — admin reply thread
- Initial messages from `contact.replies` (array) — per message reads `message.id`, `message.content`, `message.created_at` (displayed RAW string, no parsing -> backend should send pre-formatted human string). Also `contact.full_name`, `contact.email`. COMMENTED: `contact.image`, `contact.phone_code + contact.phone`, `message.image`, `message.full_name`.
- **B-C4** `ContactReplies.vue:158-159` | POST | `` `contacts/${route.params.id}/reply` `` | global axios
  - Body: FormData `reply` = trimmed text.
  - Response: `res.data.data.replies` -> REPLACES whole messages list (so reply endpoint must return the full contact resource incl. `replies[]`). `console.log` left in.
  - Error: `toast.error(e.message)`; restores input text.

### contacts/types.ts (11) — ContactType `{id:number,status:string,email,full_name,created_at,read_at,content,replies:any[]}`.

### contacts/reasons/index.vue (170) — "Ticket types" modal (byte-identical to tickets/reasons/index.vue)
- **B-C5** `contacts/reasons/index.vue:101-104` | GET | `"ticket-types"` | global axios
  - Query: `page` = `+route.query.page_num || 1` (uses `page_num` query key, since nested inside a page that already uses `page`). `<base-pagination :item="paginator" :page_num="true">`.
  - Response: `res.data.data` (items), `res.data.meta` (paginator). Columns: `item.title` (header key `title`); slot for `item.send_type` exists (`$t(item.send_type)`) but no header uses it (dead).
  - BUG: line 93-95 references `dataFilterd` which is NOT declared in this component -> ReferenceError if `route.query.keyword || order_type || status` is set (e.g. when user searched contacts by keyword then opens modal; fetch would throw before request).
- **B-C6** `contacts/reasons/index.vue:117-131` | POST | create `"ticket-types"` / update `` `ticket-types/${values.value.id}` `` with `_method=PUT` | global axios
  - Body FormData: `_method`="PUT" (update only), `type`="about" (hardcoded, looks copy-pasted), `ar[title]`=nameAr, `en[title]`=nameEn, `urd[title]`=**nameEn** (BUG: Urdu field sends English value; nameUr from form ignored).
  - Response: `res.data.message` (toast.success). Then refetch.
  - Error: `toast.error(e.response.data.message)`.
- Edit prefill (`openEdit`): reads `item.id`, `item.en.title`, `item.ar.title`, `item.urd.title` -> list endpoint must return per-locale objects `ar`, `en`, `urd` each with `title` (in addition to top-level `title`).
- **Indirect** `<action-menu :edit="true" :remove="true" :show="false" :item="item" name="ticket-types">` -> delete via action-menu on `ticket-types/${item.id}` (see components agent). `@remove` -> `items.splice(index,1)`, `@reload` -> fetchData.
- Unused `remove()` fn (would decrement `paginator.total`).

### contacts/reasons/Form.vue (89) — VeeForm fields `nameAr` (required), `nameEn` (required), `nameUr` (optional). Emits `returned-data` with values. Cancel link goes to `/scope-settings/terms` (copy-paste oddity). `setData` references undeclared `arrangedArray` (only hit if key `additionalData` present — never). No HTTP.

#### B/C. tickets (support tickets)

### tickets/Home.vue (9) — router-view wrapper.

### tickets/index.vue (232) — support tickets list
- **B-T1** `tickets/index.vue:172-175` | GET | `"tickets"` | global axios
  - Query: `page` = `+route.query.page || 1`; `keyword` = `route.query.keyword || ""`.
  - Response: `res.data.data` (items), `res.data.meta` (paginator).
  - Per item: `item.ticket_number` (shown `#{{ticket_number}}` in column key `id`), `item.user?.image`, `item.user?.full_name`, `item.user?.facility_type?.name`, `item.ticket_type?.title`, `item.status` (strict `=== 'opened'` => "Opened", anything else => "Closed"), `item.created_at` (new Date -> date+time locale strings), `item.unread_messages` (number badge, truthy check), `item.id` (link `/support-tickets/show/${item.id}`).
- base-filter `name="supportTickets" :keyword="true" :btn-name="t('LABELS.ticketTypes')"` -> `@action` opens ticket-types modal (tickets/reasons).
- Store: `useAppAuth()` -> reads `appAuth.userData.id` (for socket channel).
- REALTIME see section D.

### tickets/Show.vue (151) — ticket detail
- **B-T2** `tickets/Show.vue:36-41` | GET | `` `tickets/${route.params.id}` `` | global axios
  - Query: `keyword` = `route.params.keyword || ""` (always "").
  - Response: `res.data.data` -> ticket (TicketType). Error swallowed.
  - Breadcrumb title `'#' + ticket?.id` (uses `id`, not ticket_number).
- REALTIME see section D.

### tickets/show/TicketDetails.vue (131)
- Reads `ticket.status` (`!= 'closed'` shows close button; `=== 'opened'` label), `ticket.ticket_number`, `ticket.created_at` (Date-parsed, same replace chain as contacts), `ticket.ticket_type?.title ?? "-"`, `ticket.user.full_name`, `ticket.user?.email`, `ticket.phone` (top-level ticket phone, not user.phone), `ticket.content`.
- **B-T3** `TicketDetails.vue:119-120` | GET (state-changing via GET!) | `` `close-ticket/${props.ticket.id}` `` | global axios
  - Response: `res.data.message` (toast), `res.data.data.status` -> ticket.status (should become `'closed'`).
  - Error: `toast.error(e.message)`.

### tickets/show/TicketReplies.vue (175)
- Reads `ticket.user.image`, `ticket.user.full_name`, `ticket.user.phone_code + ticket.user.phone` (tel: link, string concat), `ticket.user.email`, `ticket.user.id`, `ticket.status` (`!= 'closed'` shows input), `ticket.replies[]`.
- Per reply: `message.id`, `message.sender.id` (compared `!==` to `ticket.user.id` — types must match, both numbers), `message.sender.image`, `message.sender.full_name`, `message.content`, `message.created_at` (RAW string displayed).
- **B-T4** `TicketReplies.vue:153-154` | POST | `` `tickets/${route.params.id}/reply` `` | global axios
  - Body FormData: `reply`.
  - Response: `res.data.data` = the SINGLE new reply object (pushed onto list) — must contain `id, sender{id,image,full_name}, content, created_at`. NOTE contrast with contacts reply which expects the full contact with `replies`.
  - Error: `toast.error(e.message)`.
- `imgError` referenced in template but not defined (Vue warning on broken image).

### tickets/types.ts (13) — TicketType `{id, ticket_number:number, status, phone, created_at, content, user:UserType, replies:any[], ticket_type:{title}}`.

### tickets/reasons/index.vue (170) and tickets/reasons/Form.vue (89)
- Byte-identical copies of contacts/reasons/* (verified with `diff`). Same calls:
  - **B-T5** `tickets/reasons/index.vue:101-104` GET `ticket-types` (`page` from `route.query.page_num`), same `dataFilterd` ReferenceError bug.
  - **B-T6** `tickets/reasons/index.vue:117-131` POST `ticket-types` | `ticket-types/${id}` + `_method=PUT`; FormData `type=about`, `ar[title]`, `en[title]`, `urd[title]`(=nameEn bug).
  - Indirect action-menu `name="ticket-types"` (delete).
  - Edit prefill reads `item.en.title`, `item.ar.title`, `item.urd.title`.

#### Shared-component behaviour referenced below (verified quickly, details belong to components agent)
- `<base-file>` (components/inputs/BaseFile.vue): unless `:return-file="true"`, on drop it POSTs FormData `{file, model: modalName.trim(), attachment_type: modalType}` to `{VITE_GENERAL_URL}/general` + `attachments` (prop `attachment` default `"attachments"`, `baseUrl` prop overrides) => **POST {host}/api/general/attachments**; emits `update:image` = `res.data.data` (the stored file identifier, sent later as the `image` field) and `update:itemValue` = local blob preview. Error toast `err.response?.data.message`. With `:return-file="true"` no HTTP: `image` = raw File object (multipart upload in the parent request).
- `<DetailsCard>` (components/cards/DetailsCard.vue): reads `item.image`, `item.name`, `item.desc || item.tag`, `item.parent?.name`, `item.ordering`, `item.categories[].label`/`.id`, `item.is_active` (switcher, only if `showAcivate` true), `item.created_at` (raw string). Embeds `<action-menu :name="url" :edit="checkPermission(permissionKey,'update')" :remove="checkPermission(permissionKey,'destroy')">` and `<global-switcher :url="activate" :disabled="!checkPermission(permissionKey,'update')">`.

#### B/C. about (CMS "About us" page content)

### about/Home.vue (9) — router-view.

### about/content/Form.vue (197) — vision / goals / strategies (ar/en)
- **B-AB1** `about/content/Form.vue:148` | GET | `` `about-content` `` | global axios
  - Response: `res.data.data` is an ARRAY indexed positionally: `[0]` = visions, `[1]` = goals, `[2]` = strategies; reads `result[i]?.ar.desc`, `result[i]?.en.desc` (ar/en objects must exist when item exists). `result?.id` (array.id -> undefined; harmless). ORDER MATTERS — backend must return visions, goals, strategies in that order.
  - No error handler (spinner forever on error).
- **B-AB2** `about/content/Form.vue:120-133` | POST | `"about-content"` | global axios (no _method)
  - Body FormData: `data[visions][ar][desc]`, `data[visions][en][desc]`, `data[goals][ar][desc]`, `data[goals][en][desc]`, `data[strategies][ar][desc]`, `data[strategies][en][desc]`. (keys: `visions` plural, `goals`, `strategies`).
  - Response: `res.data.message` (toast after 300ms) then re-GET. Error: `toast.error(e.response.data.message)`.
- No permission checks.

### about/hero/Form.vue (152) — About hero description
- **B-AB3** `about/hero/Form.vue:109` | GET | `about-hero-content` — Response `res.data.data[0]` (array; first element) -> `.ar.desc`, `.en.desc`, `.id`.
- **B-AB4** `about/hero/Form.vue:88-94` | POST | `about-hero-content` — FormData `ar[desc]`, `en[desc]`. Response `res.data.message`; error `e.response.data.message`.

### about/values/Form.vue (342) — 4 fixed "values" cards (image + title ar/en)
- 4x `<base-file modalName="contents" modalType="image">` -> uploads via POST {host}/api/general/attachments (model=`contents`, attachment_type=`image`), value stored in `initialValues.imageN`.
- **B-AB5** `about/values/Form.vue:280` | GET | `about-values`
  - Response: `res.data.data[0..3]` positional; per item `.ar.title`, `.en.title`, `.image?.media` (preview URL — full URL expected, used as `<img src>`), `[0].id`.
- **B-AB6** `about/values/Form.vue:247-265` | POST | `about-values`
  - Body FormData: `data[0][image]`..`data[3][image]` = uploaded-attachment identifier from base-file, or `""` (EMPTY STRING) when the admin did not change the image (always appended!) — backend must treat empty `data[i][image]` as "keep existing". `data[i][ar][title]`, `data[i][en][title]` for i=0..3.
  - Form also declares `descAr1..4/descEn1..4` in initialValues but they are never shown or sent (dead).
  - Response `res.data.message`; error `e.response.data.message`.

#### B/C. admins (dashboard managers)

### admins/Home.vue (9) — router-view.

### admins/index.vue (185) — managers list
- **B-AD1** `admins/index.vue:162-167` | GET | `"managers"` | global axios
  - Query: `keyword` = `route.query.keyword || ""` only. **No `page` param sent** although `<base-pagination :item="paginator">` is rendered -> pagination links change route.query.page, refetch fires but backend never receives page (bug — page 2+ shows page 1). .NET: either return all or accept page; consumer never sends it.
  - Response: `res.data.data`, `res.data.meta`. Per item: `item.full_name`, `item.avatar` (image), `item.email`, `item.role?.name`, `item.phone_code`, `item.phone` (shown `+${phone_code}${phone}` -> phone_code WITHOUT leading "+"), `item.created_at` (column key with no slot -> rendered raw by v-data-table), `item.id`. Slots for `item.is_active`, `item.is_ban`, `item.is_admin_active_user` exist but their headers are COMMENTED/absent (dead).
- Indirect: `<global-switcher :id="item.id" :url="`admins/${item.id}/toggle-active-user`" v-model:modalValue="item.is_admin_active_user">` — DEAD (no header with key `is_admin_active_user`).
- Indirect: `<Deleter :url="`managers/${item.id}`" :id="item.id" method="DELETE">` -> DELETE `managers/{id}`; `@remove` splices row.
- base-filter `name="Admins" :inputs="[]"` (keyword default).
- Edit link `/admins/form/${item.id}`. No permission checks in this file.

### admins/Form.vue (331) — create / edit manager
- `<base-phone url="countries" phoneCode="phoneCode" v-model:phone_code="initialValues.phone_code" :regular-phone="true">` -> fetches `countries` (GET via component). Selected phoneCode is a country object; validation reads `phoneCode.phone_number_limit` (exact length check), submit reads `values.phoneCode.phone_code`.
- `<base-select url="role_not_paginated" name="role">` -> GET `role_not_paginated` (via component); value = role id.
- gender local options `male` / `female`.
- `<base-file :return-file="true" name="image">` -> raw File.
- **B-AD2** `admins/Form.vue:243` | GET | `` `managers/${route.params.id}` `` (edit only)
  - Response `res.data.data`: `full_name`, `email`, `is_active` (bound to v-switch; boolean or 0/1), `phone`, `country` (object used as phoneCode — must contain `phone_code`, `phone_number_limit` and whatever BasePhone displays), `gender` ("male"/"female"), `role?.id`, `image ?? avatar` (preview URL), `id`.
  - No error handler.
- **B-AD3** `admins/Form.vue:176-208` | POST | create `"managers"` / update `` `managers/${values.id}` `` + `_method=PUT`
  - Body FormData: `_method`(update), `image` (File; only if a new one chosen), `full_name`, `phone`, `phone_code` (= `values.phoneCode.phone_code`), `email`, `gender`, `is_active` (`+bool` -> "1"/"0"), `role_id` (only if set), `password` (only if non-empty), `password_confirmation` (only if non-empty). lat/lng COMMENTED.
  - Note: update URL uses `values.id` — `id` is not a form field but was put in initialValues (`initialValues.id = result.id`) so VeeForm values carry it.
  - Response `res.data.message`; then push `/admins`. Error `toast.error(e.response.data.message)` (no field errors).

#### B/C. banks

### banks/Home.vue (9) — router-view.

### banks/index.vue (110) — banks grid (DetailsCard)
- **B-BK1** `banks/index.vue:73-78` | GET | `"banks"` — Query: `page` = `route.query.page || 1` (string). Response: `res.data.data`, `res.data.meta`. Error: `err.response` stored -> `errResponse.status === 404` shows NotFound, `=== 500` GlobalError.
- Permissions: `checkPermission('banks', 'store')` (x2: base-filter `:canStore`, empty-state add button); DetailsCard `permission-key="banks"` -> `checkPermission('banks','update')`, `checkPermission('banks','destroy')`.
- Indirect: `<DetailsCard url="banks" :show-acivate="false" :activate="`banks/${item.id}/toggle-active-item`">` -> action-menu delete on `banks/{id}`; toggle URL `banks/{id}/toggle-active-item` passed but switcher hidden (showAcivate false). Reads `item.name`, `item.image` etc. per DetailsCard.
- Edit -> `/banks/form/${item.id}`.

### banks/Form.vue (154)
- **B-BK2** `banks/Form.vue:133` | GET | `` `banks/${route.params.id}` `` — Response `res.data.data.ar.name`, `.en.name`, `.urd.name`, `.id`. No error handler.
- **B-BK3** `banks/Form.vue:86-98` | POST | `"banks"` / `` `banks/${values.id}` `` + `_method=PUT` — FormData `ar[name]`, `en[name]`, `urd[name]` (all required). Response `res.data.message` -> push `/banks`. Error `e.response.data.message`.

#### B/C. blogs

### blogs/Home.vue (9) — router-view.

### blogs/index.vue (110) — blogs grid (BlogCard)
- **B-BL1** `blogs/index.vue:72-78` | GET | `"blogs"` — Query: `page` = `route.query.page || 1`, `keyword` = `route.query.keyword || ""`. Response `res.data.data`, `res.data.meta`. Error -> `err.response.status` 404 => NotFound, 500 => GlobalError.
- base-filter `name="Blogs" :keyword="true"`.
- Indirect `<blog-card url="blogs" :activate="`blogs/${item.id}/toggle-active-item`">` (components/cards/BlogCard.vue): action-menu `:name="url"` => delete `blogs/{id}` (edit/remove always true, no permission check); the switcher using `activate` is COMMENTED in BlogCard -> toggle URL unused. BlogCard reads `item.image?.media` (image is an OBJECT with `media` URL), `item.name` (alt), `item[$i18n.locale]?.title`, `item[$i18n.locale]?.desc` -> list items must contain `ar`/`en` objects keyed by locale code with `title`, `desc`. COMMENTED in BlogCard: `item.author`, `item.date`, `item.views`, `item.is_active`.
- No permission checks. Unused `inputs` const.

### blogs/Form.vue (274) — create / edit blog
- `<base-file modalName="blogs" modalType="image" name="blogImage">` -> POST {host}/api/general/attachments (model=`blogs`, attachment_type=`image`); value -> `blogImage`.
- **B-BL2** `blogs/Form.vue:232` | GET | `` `blogs/${route.params.id}` `` — Response `res.data.data`: `ar.title`, `en.title`, `ar.sub_title`, `en.sub_title`, `ar.desc`, `en.desc`, `image` (assigned directly as preview `blogPrivew` -> used as img src; NOTE list endpoint returns `image` as object `{media}` while form treats `image` as URL string — inconsistency: either show resource returns string, or preview breaks), `id`. COMMENTED: `author`, `date`, `sections[]` (`ar.title,en.title,urd.title,ar.desc,en.desc,urd.desc,image,id`).
- **B-BL3** `blogs/Form.vue:194-216` | POST | `"blogs"` / `` `blogs/${route.params.id}` `` + `_method=PUT`
  - FormData: `ar[title]`, `en[title]`, `ar[sub_title]`, `en[sub_title]`, `ar[desc]`, `en[desc]`, `image` (attachment id from base-file, only if truthy — on edit without re-upload `values.blogImage` is "" so not sent). COMMENTED: `author`, `date`.
  - Response `res.data.message` -> push `/blogs`. Error `e.response.data.message`.

#### B/C. blogsPage / eventsPage (hero CMS)

### blogsPage/Home.vue (9), eventsPage/Home.vue (9) — router-view.

### blogsPage/hero/Form.vue (152)
- **B-BP1** `blogsPage/hero/Form.vue:109` | GET | `blog-hero-content` — Response `res.data.data[0]?.ar.desc`, `.en.desc`, `.id`. No error handler.
- **B-BP2** `blogsPage/hero/Form.vue:88-94` | POST | `blog-hero-content` — FormData `ar[desc]`, `en[desc]`. Response `res.data.message`. Error `e.response.data.message`.
- Breadcrumb path `/blogs/hero-form`.

### eventsPage/hero/Form.vue (152) — identical to blogsPage/hero/Form.vue except labels (verified with diff; only lines 3,48,51-52,88,109 differ)
- **B-EP1** `eventsPage/hero/Form.vue:109` | GET | `event-hero-content` — `res.data.data[0]?.ar.desc`, `.en.desc`, `.id`.
- **B-EP2** `eventsPage/hero/Form.vue:88-94` | POST | `event-hero-content` — FormData `ar[desc]`, `en[desc]`.
- Breadcrumb path `/events/hero-form`.

#### B/C. brands

### brands/Home.vue (9) — router-view.

### brands/index.vue (233) — brands grid (BrandCard)
- **B-BR1** `brands/index.vue:151-158` | GET | `"brands"` — Query: `category_id` = `route.query.category ?? null` (axios drops null -> omitted unless `?category=` set; note query key `category` maps to param `category_id`), `keyword` = `route.query.keyword || ""`, `page` = `+route.query.page || 1`. Response `res.data.data`, `res.data.meta` (`meta.total` decremented locally on remove). Error -> `err.response.status` 404/500 pages.
- Indirect `<brand-card url="brands" :activate="`brands/${item.id}/toggle-active-item`">` (components/cards/brands/BrandCard.vue): global-switcher on `brands/{id}/toggle-active-item` bound to `item.is_active` (ACTIVE, no permission gating); action-menu `:name="url"` -> delete `brands/{id}` (edit/remove always true). BrandCard reads `item.image` (string URL), `item.name`, `item.is_active`, `item.created_at` (raw), `item.categories[]` (`.length` WITHOUT optional chaining -> `categories` MUST be an array, never null) with `.id`, `.name`.
- Edit routes by name `add-brand` with `params.id`.
- **B-BR2 (reachable only via COMMENTED button)** `brands/index.vue:200-207` | POST | `"import_sub_category"` — FormData `subCategory_file` (raw File from base-file return-file). Response `res.data.message`; error `e.response.data.message`. The modal opener (`openModal = true` in commented `<template v-slot:button>`) is COMMENTED and `exportItme()` is never called => DEAD. Copy-paste from sub-categories.
- COMMENTED links: `axios.defaults.baseURL + 'export_sub_category?lang=' + locale`, `'export_sample_sub_category_data?lang=' + locale`, `/menu-setup/sub-categories/archived`.
- No permission checks.

### brands/Form.vue (77) — loads brand for edit, renders steps/CategoryDetails
- **B-BR3** `brands/Form.vue:52` | GET | `` `brands/${route.params.id}` `` (edit only)
  - Response `res.data.data`: `ar.name`, `en.name`, `urd.name`, `image` (preview URL string), `categories[0].parent.id` (=> main category; REQUIRES categories non-empty and each sub-category having `parent` object, else TypeError and form stays loading), `categories[].id` (sub-category ids), `is_active`.
  - No error handler.

### brands/steps/CategoryDetails.vue (209) — brand form
- `<base-select name="main_category" url="categories-without-paginated">` (GET via BaseSelect; single, value=id).
- `<base-select name="sub_category" :url="`categories-without-paginated?category_id=${values.main_category}`" :multiple="true">` (GET with query string embedded in URL; when main_category null the URL is `...?category_id=null`). BaseSelect multiple yields array of option OBJECTS.
- `<base-file modalName="brands" modalType="image" name="brandImage">` -> POST {host}/api/general/attachments (model=`brands`).
- **B-BR4** `brands/steps/CategoryDetails.vue:142-162` | POST | `brands` / `` `brands/${route.params.id}` `` + `_method=PUT`
  - FormData: `_method`, `is_active` (`+bool` -> "1"/"0"), `ar[name]`, `en[name]`, `urd[name]`, `categories[${index}][category_id]` = sub-category `el.id` (one per selected sub-category; main category itself NOT sent), `image` (attachment id; only if a new one uploaded).
  - Response `res.data.message`; push route name `brands`. Error `e.response.data.message`.
- **B-BR5 (DEAD)** `brands/steps/CategoryDetails.vue:184-189` GET `categories-without-paginated` params `category_id` — inside `getSubCategory()` which is never called. Response would read `res.data.data`.
- `categoryIcon` referenced but never set (dead).

### brands/Show.vue (50) — UNROUTED / BROKEN: imports `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue` which do NOT exist in brands/ (no `show` folder). No HTTP. Dead copy-paste.

### brands/Trashes.vue (123) — UNROUTED (not referenced in router). Copy of sub-categories trash.
- **B-BR6 (DEAD/unrouted)** `brands/Trashes.vue:99-105` GET `"sub_category/trashed"` — params `keyword`, `page` (`+route.query.page || 1`). Response `res.data.data`, `res.data.meta` (`.total`).
- Indirect: `<Category url="sub_category" activate="sub_categories" :trashed="true" :sub="true">` (components/cards/Categories/Category.vue) -> action-menu delete `sub_category/{id}`; gated by `checkPermission('categories','update')`, `checkPermission('categories','destroy')`. `openEdit` referenced but undefined.

#### B/C. cancel-reasons (reject reasons)

### cancel-reasons/Home.vue (9) — router-view.

### cancel-reasons/index.vue (139)
- **B-CR1** `cancel-reasons/index.vue:101-108` | GET | `"reject_reason"` — Query: `keyword` = `route.query.keyword || ""`, `type` = `route.query.type || ""`, `page` = `+route.query.page || 1`. Response `res.data.data`, `res.data.meta` (`.total`). Error swallowed.
- `inputs` filter definition (type: ""/deal/story/order) is declared but NOT passed to base-filter (`:inputs="[]"`) -> dead; `type` param always "" unless URL edited. base-filter `name="Cancel Reasons" :keyword="false"`.
- Indirect `<cancel-details-card url="reject_reason" :activate="`reject_reason/${item.id}/toggle-active-item`" :showAcivate="true">` (components/cards/CancelDetailsCard.vue): action-menu delete `reject_reason/{id}`; permission `checkPermission(permissionKey,'update'|'destroy')` with **permissionKey NOT passed (undefined)**; switcher COMMENTED in the card -> toggle URL unused. Card reads `item.image`, `item.name`, `item.desc || item.tag`, `item.parent?.name`, `item.type` (raw), `item.category?.label`, `item.created_at` (raw).
- Edit -> `/cancel-reasons/form/${item.id}`.

### cancel-reasons/Form.vue (79)
- **B-CR2** `cancel-reasons/Form.vue:54-56` | GET | `` `reject_reason/${route.params.id}` `` — Response `res.data.data`: `ar.name`, `en.name`, `ar.desc`, `en.desc`, `type`, `caegory?.id` (TYPO: reads `result.caegory` and stores into key `caegory`, but the form field is `category` -> category never pre-filled on edit; user must re-select). Error: `err.response` -> 404/500 pages.

### cancel-reasons/steps/FacilityDetails.vue (185) — reject-reason form
- `<base-select name="type" :options="types">` local options `provider` / `client` (NOTE: list filter used deal/story/order — different domains for `type`).
- `<base-select name="category" url="get_all_category">` -> GET `get_all_category` via BaseSelect.
- **B-CR3** `cancel-reasons/steps/FacilityDetails.vue:146-160` | POST | `reject_reason` / `` `reject_reason/${route.params.id}` `` + `_method=PUT` — FormData: `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, `type` ("provider"|"client"), `category_id`. Response `res.data.message` -> push `/cancel-reasons`. Error `e.response.data.message`. `is_active` switch and `nameUr` COMMENTED (not sent).

### cancel-reasons/Show.vue (50) — UNROUTED/BROKEN copy (imports non-existent `./show/*`). No HTTP.

#### B/C. categories (LIVE route `/categories`; router meta permission categories.index/update/store)

### categories/Home.vue (9) — router-view.

### categories/index.vue (321) — category grid (CategoryCard)
- **B-CA1** `categories/index.vue:219-229` | GET | `"category"` (singular!) — Query (URLSearchParams): `user_type` = `route.query.type || ""` (copy-paste from users list), `keyword` = `route.query.keyword || ""`, `page` = `+route.query.page || 1`. Response `res.data.data`, `res.data.meta` (`.total`). Error swallowed — NOTE `errResponse` is used in template (`errResponse?.status`) but NEVER declared in script (Vue warns; renders as undefined -> fine).
- Indirect `<CategoryCard url="category">` (components/cards/CategoryCard.vue): action-menu delete `category/{id}` (edit/remove always true); switcher COMMENTED (no `activate` passed anyway). Card reads `item.desc` (as heading AND paragraph), `item.tag`, `item.image` (string URL), `item.label` (alt), `item.parent?.label`, `item.ordering`, `item.count_of_products`, `item.count_of_children` (+ router link name `sub-categories` params id), `item.is_active`.
- Permissions: `checkPermission('categories', 'store')` (base-filter `:canStore`).
- **B-CA2 (DEAD)** `categories/index.vue:250-251` POST `` `change-user-status/${id}` `` FormData `status=refused`, `notes`=reject_reason; response `res.data.data.status`; error `err.response.data.message` — function `cancelOrder` never invoked (no template reference).
- **B-CA3 (DEAD)** `categories/index.vue:272-275` POST `` `change-user-status/${id}` `` JSON `{status:"accepted"}`; response `res.data.data.status`; error `err.response.data.message` shown in notify modal — `acceptOrder` never invoked.
- Dead: `headers`, `inputs` (user/trader/admin), reject form schema. COMMENTED link `/scope-settings/cities/all-trashes`.

### categories/Form.vue (82)
- **B-CA4** `categories/Form.vue:51` | GET | `` `category/${route.params.id}` `` — Response `res.data.data`: `ar.label`, `en.label` (names come back as `label`, but are SENT as `name`), `en.desc`, `ar.desc`, `en.slug`, `ar.slug`, `image` (preview URL), `ordering`, `is_active`, `have_color`, `have_size`, `provider_add_product`, `parent` (object or null; truthy => type `as_sub`). No error handler.

### categories/steps/CategoryDetails.vue (270) — category form
- `<base-file :returnFile="true" name="categoryImage">` -> raw File (multipart, NOT the attachments endpoint).
- `<base-tree-select name="category" url="category_tree" selectionMode="single">` -> GET `category_tree` (via BaseTreeSelect; expects `res.data.data[]` with `id`, `name`/`label`, `children[]` recursive). Emits PrimeVue TreeSelect value `{ "<id>": true }`.
- **B-CA5** `categories/steps/CategoryDetails.vue:210-244` | POST | `category` / `` `category/${route.params.id}` `` + `_method=PUT`
  - FormData: `_method`, `is_active` ("1"/"0"), `ar[name]`, `en[name]`, `ar[slug]`, `en[slug]`, `ar[desc]`, `en[desc]`, `ordering` (only if truthy), then
    - if `type !== "as_sub"`: `parent_id` = `''` (EMPTY STRING => means "no parent"), `have_color` ("1"/"0"), `have_size` ("1"/"0"), `provider_add_product` ("1"/"0");
    - else if category chosen: `parent_id` = `Object.keys(values.category)` (array -> FormData stringifies to e.g. `"12"`).
  - `image` = File (only if a new file chosen).
  - Response `res.data.message` -> push `/categories`. Error `e.response.data.message`.
  - BUG on edit of a sub-category without re-picking the parent: `category` initial value is the `parent` OBJECT from GET, so `Object.keys(parent)` stringifies to its property names (e.g. `"id,label,desc,..."`) -> garbage `parent_id`. Backend currently must reject/ignore; .NET must mirror Laravel behavior (likely validation error `parent_id` exists).

### categories/Show.vue (50) — UNROUTED/BROKEN copy (identical to cancel-reasons/Show.vue; imports non-existent `./show/*`).

#### B/C. categories1 (LEGACY, entirely UNROUTED — the router block that used `main-categories` is commented and pointed at categories/, not categories1/)

### categories1/Home.vue (9), categories1/Show.vue (50, identical broken copy).
### categories1/index.vue (123)
- **B-C1a (unrouted)** `categories1/index.vue:83-89` GET `"categories"` (plural) — params `keyword`, `page` (`+route.query.page || 1`). Response `res.data.data`, `res.data.meta`. Error -> 404/500 pages.
- Indirect `<DetailsCard>` here is actually `@/components/cards/Categories/Category.vue` with `url="categories" :activate="`categories/${item.id}/toggle-active-item`"` -> action-menu delete `categories/{id}`; permissions `checkPermission('categories','update'|'destroy')`. Card reads `item.label`, `item.image`, `item.desc`, `item.facility_type?.name`, `item.parent?.label`, `item.count_of_children`, `item.ordering`, `item.count_of_products`, `item.is_active`, `item.created_at`.
- Permissions: `checkPermission('categories', 'store')` x2.
### categories1/Form.vue (75)
- **B-C1b (unrouted)** `categories1/Form.vue:51` GET `` `categories/${route.params.id}` `` — reads `ar.name`, `en.name`, `urd.name`, `facility_type?.id`, `image`, `ordering`, `is_active`.
### categories1/steps/CategoryDetails.vue (167)
- base-select `url="facility-types-without-paginated"`; base-file `modalName="categories" modalType="image"` (attachments upload).
- **B-C1c (unrouted)** `categories1/steps/CategoryDetails.vue:124-142` POST `categories` / `categories/${id}` + `_method=PUT` — FormData `is_active`, `ar[name]`, `en[name]`, `urd[name]`, `facility_type_id`, `image` (attachment id, if set).
- => Not needed for .NET parity unless the backend `categories` resource is used elsewhere.

#### B/C. colors

### colors/Home.vue (9) — router-view.

### colors/index.vue (111) — color grid (ColorsCard)
- **B-CO1** `colors/index.vue:73-79` | GET | `"color"` (singular) — Query: `page` = `route.query.page || 1`, `keyword` = `route.query.keyword || ""`. Response `res.data.data`, `res.data.meta`. Error -> 404/500 pages.
- Indirect `<ColorsCard url="color" permission-key="colors" :show-acivate="false" :activate="`colors/${item.id}/toggle-active-item`">` (components/cards/ColorsCard.vue): action-menu delete `color/{id}` gated by `checkPermission('colors','update')` / `checkPermission('colors','destroy')`; switcher hidden (showAcivate false) — note toggle URL uses plural `colors/` while CRUD uses singular `color/`. Card reads `item.image`, `item.name`, `item.desc || item.tag`, `item.parent?.name`, `item.ordering`, `item.hex` (CSS backgroundColor -> must be valid CSS color e.g. `#RRGGBB`), `item.created_at` (raw).
- No `store` permission check on add button.

### colors/Form.vue (168)
- `<base-input-color name="color">` (hex string; default `'#000'`). Imports `Quill` but unused.
- **B-CO2** `colors/Form.vue:144` | GET | `` `color/${route.params.id}` `` — Response `res.data.data`: `ar.name`, `en.name`, `ordering`, `hex`, `id`. No error handler.
- **B-CO3** `colors/Form.vue:92-109` | POST | `color` / `` `color/${values.id}` `` + `_method=PUT` — FormData: `ar[name]`, `en[name]`, `hex`, `ordering` (only if truthy). Response `res.data.message` -> push `/colors`. Error `e.response.data.message`.

#### B/C. deals (group-buy deals; ROUTED: /deals, /deals/:id, /deals/:id/products, /deals/:id/offers)

### deals/Home.vue (9) — router-view.

### deals/index.vue (139) — deals grid (DealsCard)
- **B-DE1** `deals/index.vue:105-116` | GET | `"deals"` — Query (URLSearchParams): `keyword` = `route.query.keyword || ""`, `status` = `route.query.status || ""` (values "", pending, accepted, refused), `category_id` = `route.query.category || ""`, `page` = `route.query.type || +route.query.page || 1` (BUG: `type` query overrides page). Response `res.data.data`, `res.data.meta`. Error -> `err.response.status` 404 / 500.
- base-filter `name="Products" :inputs="inputs" hideLabel :keyword="true"` with inputs: `{name:"category", url:"categories-without-paginated", type:"select"}` (GET via base-filter's select) and `{name:"status", options:[""|pending|accepted|refused]}`.
- `<deals-card :deal="deal">` (components/deals/DealsCard.vue — components agent): reads `deal.id`, `deal.products_count`, `deal.created_at`, `deal.first_product.main_image/.name`, `deal.sub_total`, `deal.sub_categories[]`, `deal.offers_count`, `deal.status`; also performs its own accept/reject calls (`res.data.data.status`).
- No permission checks.

### deals/Show.vue (272) — deal detail shell with tabs + accept/reject
- **B-DE2** `deals/Show.vue:191-192` | GET | `` `deals/${route.params.id}` `` — Response `res.data.data` -> `deal` (passed as prop to child routes); reads `deal.id`, `deal.status` (`== 'pending'` shows buttons; `$t(`STATUS.${deal.status}`)` -> status must be one of i18n STATUS keys: pending/refused/accepted...). Error `err.response` -> `error.status == 404` NotFound, `== 500` BackError.
- **B-DE3** `deals/Show.vue:145-150` | POST | `` `deals/${id}/update-status` `` — FormData `status`="refused", `notes`=reject_reason text. Response `res.data.data.status`. Error: `toast.error(err.response.data.message)` — BUG: `toast` is NOT imported in this file -> ReferenceError in catch (user sees nothing).
- **B-DE4** `deals/Show.vue:166-169` | POST | `` `deals/${id}/update-status` `` — JSON body `{ "status": "accepted" }` (application/json, unlike reject which is multipart). Response `res.data.data.status`. Error `err.response.data.message` shown in notify modal for 3s.
- No permission checks.

### deals/show/index.vue (15) — renders `<deals-details :deal>` (components/deals/DealsDetails.vue).
### deals/show/Products.vue (13) — renders `<deals-products :deal>` (components/deals/DealsProducts.vue).
### deals/show/offers/index.vue (15) — renders `<deals-offers :deal>` (components/deals/DealsOffers.vue).
  (Those components are outside this scope; any HTTP they make is for the components agent.)

### deals/show/Form.vue (200) — UNROUTED, no HTTP (submit only `console.log(values)`). Reads `props.data.products[]` with `id`, `name`, `main_category?.name`, `sub_category?.name`, `price`, `quantity` + `<cart-images-swiper :product>`. Shipping options `:options="[]"`. Dead prototype (merchant offer form). Imports `@/components/icons/Check1` and `@/components/CartImagesSwiper` without extension.

#### B/C. events (ROUTED: /events, /events/form[/:id], /events/hero-form -> eventsPage/hero/Form.vue)

### events/Home.vue (9) — router-view.

### events/index.vue (111) — events grid (EventCard)
- **B-EV1** `events/index.vue:73-79` | GET | `"events"` — Query: `page` = `route.query.page || 1`, `keyword` = `route.query.keyword || ""`. Response `res.data.data`, `res.data.meta`. Error -> 404/500 pages.
- Indirect `<event-card url="events" :activate="`events/${item.id}/toggle-active-item`">` (components/cards/EventCard.vue): action-menu delete `events/{id}` (always enabled); switcher COMMENTED. Card reads `item?.main_image?.media` (image object), `item[$i18n.locale]?.title`, `item[$i18n.locale]?.desc` -> list items need `ar`/`en` objects + `main_image{media}`.
- No permission checks. Empty-state button label uses `LABELS.Blog` (copy-paste).

### events/Form.vue (294) — create/edit event
- `<base-file modalName="events" modalType="image" name="eventImage">` -> POST {host}/api/general/attachments (model `events`).
- `<base-file-multi modalName="events" modalType="image" name="images" deleteUrl="/general/attachments">` and `<base-file-multi modalName="events" modalType="file" name="videos" deleteUrl="/general/attachments">` (components/inputs/BaseFileMulti.vue): uploads POST `{VITE_GENERAL_URL}/general/multi-attachments` with FormData `data[i][attachment_type]`, `data[i][file]`, `data[i][model]`; value = `res.data.data` (array of attachment identifiers). Existing previews with `image.id` show a `<Deleter :url="'/general/attachments/' + image.id" method="delete">` -> **global axios => DELETE {host}/api/dashboard/general/attachments/{id}** (leading slash does NOT escape axios baseURL; body FormData `id`). Preview items read `image.media || image`.
- **B-EV2** `events/Form.vue:254` | GET | `` `events/${route.params.id}` `` — Response `res.data.data`: `ar.title`, `en.title`, `ar.desc`, `en.desc`, `images[]` (each `{id, media}` — used as previews & for delete), `videos[]` (same shape), `main_image?.media`, `id`. COMMENTED: `author`, `sections[]`. No error handler.
- **B-EV3** `events/Form.vue:208-238` | POST | `events` / `` `events/${route.params.id}` `` + `_method=PUT`
  - FormData: `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`, `main_image` (attachment id, only if newly uploaded), `images[${i}]` (each newly uploaded attachment id; on edit without new uploads `images` stays `[]` -> nothing sent; existing images are kept server-side and removed only via the attachments DELETE), `videos[${i}]` (same).
  - Response `res.data.message` -> push `/events`. Error `e.response.data.message`.
  - Validation requires images & videos (new or existing previews).

### events/sections/Home.vue (9), events/sections/index.vue (190), events/sections/SectionCard.vue (82) — UNROUTED, not imported anywhere except each other (blog-sections editor copy-pasted; `sections-list` usage in Form is COMMENTED).
- sections/index.vue: no HTTP itself; base-file `modalName="blog_sections" modalType="image"` (attachments upload); local list editing, emits `returnedData`.
- **B-EV4 (DEAD/unrouted)** `events/sections/SectionCard.vue:4` `<Deleter :url="`delete_blog_section/${item.id}`" method="DELETE" modal-type="">` -> DELETE `delete_blog_section/{id}`.
- SectionCard reads local fields `blogPrivew`, `nameEn`, `nameAr`, `nameUr`, `descEn`, `descAr`, `descUr`, `id`, `uuid`.

#### B/C. facility (facility types; ROUTED /facility)

### facility/Home.vue (9) — router-view.

### facility/index.vue (142)
- **B-FA1** `facility/index.vue:98-105` | GET | `"facility-types"` — Query: `keyword` = `route.query.keyword || ""`, `type` = `route.query.type || ""` ("" | "provider" | "wholesale"), `page` = `+route.query.page || 1`. Response `res.data.data` — each item's `type` is REPLACED client-side: `item.type === "provider"` -> "Wholesaler" label, ANYTHING ELSE -> "Retailer" (note: option id `provider` is labelled Wholesaler and `wholesale` labelled Retailer — inverted naming, preserve values). `res.data.meta` (`.total`). Error swallowed.
- base-filter `name="facilities" :inputs="inputs"` (type select, local options) `:canStore="checkPermission('facility-types', 'store')"`; empty-state add also `checkPermission('facility-types', 'store')`.
- Indirect `<details-card permission-key="facility-types" url="facility-types" :showAcivate="true" :activate="`facility-types/${item.id}/toggle-active-item`">` -> action-menu delete `facility-types/{id}` gated by `checkPermission('facility-types','update'|'destroy')`; ACTIVE GlobalSwitcher hitting `facility-types/{id}/toggle-active-item` bound to `item.is_active`, disabled unless `checkPermission('facility-types','update')`. Card reads `item.image`, `item.name`, `item.desc || item.tag`, `item.parent?.name`, `item.ordering`, `item.categories[]`, `item.created_at`.

### facility/Form.vue (81)
- **B-FA2** `facility/Form.vue:54-56` | GET | `` `facility-types/${route.params.id}` `` — Response `res.data.data`: `ar.name`, `en.name`, `urd.name`, `type`, `image` (preview URL string), `ordering` (not used in form), `is_active`. Error `err.response` -> 404/500.

### facility/steps/FacilityDetails.vue (182)
- base-select `name="type"` local options `provider` / `wholesale`.
- base-file `modalName="facility_types" modalType="image" name="facilityImage"` -> attachments upload.
- **B-FA3** `facility/steps/FacilityDetails.vue:140-157` | POST | `facility-types` / `` `facility-types/${route.params.id}` `` + `_method=PUT` — FormData: `_method`, `is_active` ("1"/"0"), `ar[name]`, `en[name]`, `urd[name]`, `type`, `image` (attachment id, only if newly uploaded). Response `res.data.message` -> push `/facility`. Error `e.response.data.message`.

### facility/Show.vue (50) — UNROUTED/BROKEN copy.

#### B/C. features (product features; ROUTED /features)

### features/Home.vue (9) — router-view.

### features/index.vue (151)
- **B-FE1** `features/index.vue:113-119` | GET | `"feature"` (singular) — Query: `page` = `route.query.page || 1`, `country_id` = `route.query.country_id ?? ""` (always sent, "" normally; leftover). No keyword (`:keyword="false"`). Response `res.data.data`, `res.data.meta`. Error -> 404/500.
- Indirect `<FeaturesCard url="feature" permission-key="features" :activate="`features/${item.id}/toggle-active-item`">` (components/cards/FeaturesCard.vue): action-menu delete `feature/{id}`, BUT the card hard-codes `checkPermission('categories','update')` / `checkPermission('categories','destroy')` (ignores permission-key); switchers COMMENTED. Card reads `item.name`, `item.image`, `item.label`, `item.desc`, `item.facility_type?.name`, `item.categories[]` (`.id`, `.label`), `item.ordering`, `item.count_of_products`, `item.is_active`, `item.created_at`.
- Dead: `headers`, `inputs` (COMMENTED country filter `url: "countries"`).

### features/Form.vue (332)
- `<base-tree-select name="category" url="category_tree" selectionMode="checkbox">` -> GET `category_tree`; value is PrimeVue checkbox map `{ "<id>": { checked: bool, partialChecked: bool } }`.
- **B-FE2** `features/Form.vue:240` | GET | `` `feature/${route.params.id}` `` — Response `res.data.data`: `ar.name`, `en.name`, `ordering`, `is_active`, `categories[].id` (-> `{id:{checked:true,partialChecked:false}}`), `values[]` with `id`, `ar.value`, `en.value`, `id`. No error handler.
- **B-FE3** `features/Form.vue:175-205` | POST | `feature` / `` `feature/${values.id}` `` + `_method=PUT`
  - FormData: `_method`, `ar[name]`, `en[name]`, `ordering` (ALWAYS appended — when empty sends the string `"null"`), `is_active` (1/0), `category_ids[${index}]` = numeric ids of nodes with `checked === true` (fully checked nodes only, parents included if fully checked), `values[${index}][value_id]` (existing value id or `""` for new), `values[${index}][ar][value]`, `values[${index}][en][value]` (`""` if empty).
  - Response `res.data.message` -> push `/features`. Error `e.response.data.message`.
- **B-FE4** `features/Form.vue:290-291` | DELETE | `` `feature/${route.params.id}/values/${value.id}` `` (edit mode, existing value) — no body. Response ignored (hardcoded toast "Value deleted successfully"). Error `toast.error(e.response.data.message)`.

#### B-summary. Indirect HTTP via shared components (props passed from this scope)
| file:line | component | prop(s) | resulting HTTP (per component code) |
|---|---|---|---|
| contacts/reasons/index.vue:33, tickets/reasons/index.vue:33 | action-menu | `name="ticket-types"` remove=true | DELETE `ticket-types/{id}` |
| admins/index.vue:64 | global-switcher | `url="admins/${id}/toggle-active-user"` | DEAD (column not shown) |
| admins/index.vue:72 | Deleter | `url="managers/${id}" method="DELETE"` | DELETE `managers/{id}` (FormData body `id`) |
| admins/Form.vue:34 | base-phone | `url="countries"` | GET `countries` |
| admins/Form.vue:39 | base-select | `url="role_not_paginated"` | GET `role_not_paginated` |
| banks/index.vue:20 | DetailsCard | `url="banks" activate="banks/${id}/toggle-active-item" :show-acivate=false permission-key=banks` | DELETE `banks/{id}` (switcher hidden) |
| blogs/index.vue:19 | BlogCard | `url="blogs" activate=blogs/${id}/toggle-active-item` | DELETE `blogs/{id}` (switcher commented) |
| brands/index.vue:64 | BrandCard | `url="brands" activate="brands/${id}/toggle-active-item"` | DELETE `brands/{id}`; toggle `brands/{id}/toggle-active-item` (active) |
| brands/steps/CategoryDetails.vue:23,26 | base-select | `categories-without-paginated`, `categories-without-paginated?category_id=${main}` | GET |
| brands/Trashes.vue:33 (unrouted) | Category card | `url="sub_category"` | DELETE `sub_category/{id}` |
| cancel-reasons/index.vue:13 | CancelDetailsCard | `url="reject_reason"` (activate unused) | DELETE `reject_reason/{id}` |
| cancel-reasons/steps/FacilityDetails.vue:49 | base-select | `url="get_all_category"` | GET `get_all_category` |
| categories/index.vue:25 | CategoryCard | `url="category"` | DELETE `category/{id}` |
| categories/steps/CategoryDetails.vue:66 | base-tree-select | `url="category_tree"` single | GET `category_tree` |
| categories1/index.vue:17 (unrouted) | Categories/Category | `url="categories"` | DELETE `categories/{id}` |
| categories1/steps/CategoryDetails.vue:18 (unrouted) | base-select | `facility-types-without-paginated` | GET |
| colors/index.vue:20 | ColorsCard | `url="color" activate="colors/${id}/toggle-active-item"` (hidden) | DELETE `color/{id}` |
| deals/index.vue:8 | base-filter inputs | select `url: "categories-without-paginated"` | GET |
| deals/index.vue:15 | DealsCard | `:deal` | (own accept/reject calls; components agent) |
| deals/show/* | DealsDetails / DealsProducts / DealsOffers | `:deal` | components agent |
| events/index.vue:19 | EventCard | `url="events"` | DELETE `events/{id}` |
| events/Form.vue:18,24 | base-file-multi | `deleteUrl="/general/attachments"` | POST `{host}/api/general/multi-attachments`; DELETE `{host}/api/dashboard/general/attachments/{id}` |
| events/sections/SectionCard.vue:4 (unrouted) | Deleter | `delete_blog_section/${id}` | DELETE |
| facility/index.vue:13 | DetailsCard | `url="facility-types" activate="facility-types/${id}/toggle-active-item" showAcivate` | DELETE `facility-types/{id}`; toggle (active) |
| features/index.vue:28 | FeaturesCard | `url="feature"` | DELETE `feature/{id}` |
| features/Form.vue:30 | base-tree-select | `category_tree` checkbox | GET |
| about/values, blogs, brands, categories1, events, facility, events/sections | base-file (no return-file) | modalName: `contents`, `blogs`, `brands`, `categories`, `events`, `facility_types`, `blog_sections`; modalType `image` | POST `{host}/api/general/attachments` (`file`, `model`, `attachment_type`) |
| admins/Form, categories/steps, brands/index (dead) | base-file `return-file` | — | no HTTP; raw File in parent multipart |

#### C-summary. Permission checks (exact calls in scope)
- `checkPermission('banks', 'store')` — banks/index.vue:6, :35
- `checkPermission('categories', 'store')` — categories/index.vue:7; categories1/index.vue:8, :32
- `checkPermission('facility-types', 'store')` — facility/index.vue:8, :28
- Via cards (permission-key): banks -> `('banks','update'|'destroy')`; colors -> `('colors','update'|'destroy')`; facility -> `('facility-types','update'|'destroy')`; cancel-reasons -> `(undefined,'update'|'destroy')` (key not passed); features -> FeaturesCard hard-codes `('categories','update'|'destroy')`; Categories/Category card hard-codes `('categories', ...)`.
- No checkGroup / checkSinglePermission / checkRootPermission calls in scope. No apiV1 / apiV2 usage in scope. No store actions called (only `useAppAuth().userData.id` read in tickets/index.vue; contacts/index.vue imports useAppAuth unused).

#### D. Realtime / push / i18n / storage
### socket.io (only realtime in scope)
- Library: `socket.io-client` ^4.7.5 (`import { io } from "socket.io-client"`).
- **Connection URL**: `import.meta.env.VITE_BASE_SOCKET_URL` — **NOT defined in the repo's `.env`** (only VITE_BASE_URL, VITE_BASE_URL_V2, VITE_GENERAL_URL present). With undefined URL socket.io connects to the page's own origin (`window.location`), path `/socket.io/`. So in practice realtime is either broken or provided by a deploy-time env var. This is a separate Node socket server, not Laravel Echo/Pusher.
- Options (both files): `{ transports: ["websocket"], reconnection: true, reconnectionAttempts: Infinity, reconnectionDelay: 1000, reconnectionDelayMax: 5000, timeout: 1000 }`. No auth token / query sent on handshake. No `emit` (client only listens). No explicit `join`/room subscription — events are global names with ids embedded.
- `tickets/index.vue:186-199`: socket created at module setup; after each list fetch `setConnection()` does `socket.off/on(`ticket-list:${appAuth.userData.id}`)` — event name `ticket-list:{adminUserId}`; handler only `console.log(value)` (payload unused => no field contract). `onBeforeUnmount` -> `socket.off(...)`. Socket is never `disconnect()`ed (connection leak per page visit).
- `tickets/Show.vue:50-66`: event `ticket-details:{ticketId}` (ticketId = `+route.params.id`); payload fields read: **`value.replies`** (array, same shape as GET ticket replies: `id, sender{id,image,full_name}, content, created_at`) and **`value.status`** ("opened"/"closed") -> overwrite `ticket.replies`, `ticket.status`. `onBeforeMount` calls `socket.off` (before on; effectively no-op) and there is no unmount cleanup/disconnect.
- Who emits: backend (or socket bridge) must emit `ticket-details:{id}` with `{replies, status}` on new reply/close, and `ticket-list:{adminId}` on list changes (payload free-form).
- contacts/* has NO realtime (copy without socket).
### Polling / storage / other
- No setInterval polling, no pusher, no Echo, no firebase in scope. Only `setTimeout` for toasts / failure modals.
- No localStorage / sessionStorage / cookie access in scope.
### i18n oddities
- `$t(item.send_type)` in ticket-types modal (backend value used as i18n key; slot unused).
- `$t(`STATUS.${deal.status}`)` (deals/Show.vue) — deal.status must be a key of STATUS (pending/accepted/refused...).
- Date rendering uses `new Date(x).toLocaleDateString(locale=='ar'?'ar-eg':'en-us', ...)` for contacts/tickets `created_at`, `read_at` -> backend must send ISO-8601 parseable strings there. Elsewhere (`created_at` in cards, reply `created_at`) values are rendered RAW -> backend currently sends pre-formatted human strings; keep same format.
- Request locale is via axios `Accept-language` header; translatable resources are returned BOTH as flattened `name`/`title`/`label` (current-locale) AND as `ar`/`en`/`urd` sub-objects (edit forms read `result.ar.name` etc.).

#### E. Oddities (consolidated)
1. **Locale key `urd`** (not `ur`) for Urdu in requests (`urd[name]`, `urd[title]`) and responses (`result.urd.name`, `item.urd.title`). Several newer forms dropped urd (about, blogs, events, colors, cancel-reasons, features, categories): backend must accept missing urd.
2. **ticket-types form** (contacts & tickets copies): sends `urd[title]` = English value; sends a meaningless `type=about`; references undeclared `dataFilterd` (ReferenceError when `keyword`/`order_type`/`status` query present). Two byte-identical copies.
3. **close-ticket / close-contact via GET** (state change on GET). close-contact button COMMENTED (dead).
4. **Reply response shape differs**: `POST contacts/{id}/reply` must return the whole contact (`data.replies`), `POST tickets/{id}/reply` must return the single reply object (`data`).
5. **admins list never sends `page`** although paginated UI exists; admins list `created_at` rendered raw.
6. **Singular vs plural endpoint names**: `category` (live) vs `categories` (legacy categories1 + DetailsCard toggles `categories/{id}/toggle-active-item`), `color` vs toggle `colors/{id}/...`, `feature` vs toggle `features/{id}/...`, `reject_reason` (snake) vs `facility-types`, `ticket-types` (kebab), `sub_category/trashed`, `role_not_paginated`, `categories-without-paginated`, `facility-types-without-paginated`, `get_all_category`, `category_tree`, `about-content`, `about-hero-content`, `about-values`, `blog-hero-content`, `event-hero-content`, `import_sub_category`, `change-user-status/{id}`, `deals/{id}/update-status`. All must be preserved verbatim.
7. **Toggle URLs passed but unused** (switcher hidden/commented): banks, blogs, colors, events, features, cancel-reasons. Only brands and facility toggles are live.
8. **categories edit of a sub-category** sends `parent_id = Object.keys(parentObject)` garbage unless parent re-selected; main category sends `parent_id=''`.
9. **categories GET returns `ar.label`/`en.label`** but POST sends `ar[name]`/`en[name]`.
10. **cancel-reasons**: reads `result.caegory` (typo) — category never prefilled; `type` domain conflict (form: provider/client; unused list filter: deal/story/order). permissionKey not passed to card.
11. **brands edit** crashes if `categories` empty or sub-category lacks `parent` (`result.categories[0].parent.id`). BrandCard requires `categories` array (no `?.`).
12. **blogs**: list `image` is object (`image.media`) while form uses `result.image` directly as preview src.
13. **deals/Show.vue** uses `toast` without import (reject error path throws). `deals/index.vue` sends `page = route.query.type || page`. Accept sends JSON, reject sends multipart to the same endpoint.
14. **features**: `ordering` sent as string `"null"` when empty; FeaturesCard hard-codes `categories` permissions; list sends leftover `country_id=""`.
15. **about/values**: always sends `data[i][image]` even when empty string -> backend must keep existing image on `""`. about-content GET relies on positional order [visions, goals, strategies].
16. **Unrouted / broken legacy files**: `brands/Show.vue`, `cancel-reasons/Show.vue`, `categories/Show.vue`, `categories1/Show.vue`, `facility/Show.vue` (all identical; import non-existent `./show/Details.vue|Owner.vue|Subscription.vue`); `brands/Trashes.vue`; entire `categories1/`; `events/sections/*`; `deals/show/Form.vue`. COMMENTED calls: `export_sub_category?lang=`, `export_sample_sub_category_data?lang=` (brands/index.vue, absolute via `axios.defaults.baseURL`), `close-contact` button. DEAD functions with calls: `import_sub_category` (brands), `categories-without-paginated` in `getSubCategory` (brands), `change-user-status/{id}` x2 (categories/index.vue).
17. **Error handling patterns**: most forms `toast.error(e.response.data.message)` (only top-level `message`; no field-level `errors[field]` read anywhere in scope); lists use `err.response.status` 404/500 to show NotFound/GlobalError; tickets/contacts use `e.message` (axios message, not backend). Success toasts read `res.data.message` (Deleter also falls back to `res.data.messages`).
18. **Booleans** sent as `"1"`/`"0"` via `+bool` (`is_active`, `have_color`, `have_size`, `provider_add_product`) or `1/0` (features). Responses: `is_active`, `read_at`, `unread_messages`, `is_ban` used truthily; ticket `status` compared strictly `=== 'opened'` and `!= 'closed'`; deal `status == 'pending'`; reply `message.sender.id !== ticket.user.id` (strict — both must be numbers).
19. All create/update use `POST` + FormData; updates add `_method=PUT` (Laravel method spoofing) — .NET must honor `_method` override on multipart POST. Exception: `DELETE feature/{id}/values/{valueId}` and Deleter DELETEs (with FormData body).
20. Socket URL env var `VITE_BASE_SOCKET_URL` missing from `.env`.

#### A. Files read (all read in full; line counts via `wc -l`)
| file | lines |
|---|---|
| contacts/Home.vue | 9 |
| contacts/index.vue | 237 |
| contacts/reasons/Form.vue | 89 |
| contacts/reasons/index.vue | 170 |
| contacts/show/ContactDetails.vue | 128 |
| contacts/show/ContactReplies.vue | 183 |
| contacts/Show.vue | 112 |
| contacts/types.ts | 11 |
| tickets/Home.vue | 9 |
| tickets/index.vue | 232 |
| tickets/reasons/Form.vue | 89 |
| tickets/reasons/index.vue | 170 |
| tickets/show/TicketDetails.vue | 131 |
| tickets/show/TicketReplies.vue | 175 |
| tickets/Show.vue | 151 |
| tickets/types.ts | 13 |
| about/content/Form.vue | 197 |
| about/hero/Form.vue | 152 |
| about/Home.vue | 9 |
| about/values/Form.vue | 342 |
| admins/Form.vue | 331 |
| admins/Home.vue | 9 |
| admins/index.vue | 185 |
| banks/Form.vue | 154 |
| banks/Home.vue | 9 |
| banks/index.vue | 110 |
| blogs/Form.vue | 274 |
| blogs/Home.vue | 9 |
| blogs/index.vue | 110 |
| blogsPage/hero/Form.vue | 152 |
| blogsPage/Home.vue | 9 |
| brands/Form.vue | 77 |
| brands/Home.vue | 9 |
| brands/index.vue | 233 |
| brands/Show.vue | 50 |
| brands/steps/CategoryDetails.vue | 209 |
| brands/Trashes.vue | 123 |
| cancel-reasons/Form.vue | 79 |
| cancel-reasons/Home.vue | 9 |
| cancel-reasons/index.vue | 139 |
| cancel-reasons/Show.vue | 50 |
| cancel-reasons/steps/FacilityDetails.vue | 185 |
| categories/Form.vue | 82 |
| categories/Home.vue | 9 |
| categories/index.vue | 321 |
| categories/Show.vue | 50 |
| categories/steps/CategoryDetails.vue | 270 |
| categories1/Form.vue | 75 |
| categories1/Home.vue | 9 |
| categories1/index.vue | 123 |
| categories1/Show.vue | 50 (identical to cancel-reasons/Show.vue, verified by diff) |
| categories1/steps/CategoryDetails.vue | 167 |
| colors/Form.vue | 168 |
| colors/Home.vue | 9 |
| colors/index.vue | 111 |
| deals/Home.vue | 9 |
| deals/index.vue | 139 |
| deals/show/Form.vue | 200 |
| deals/show/index.vue | 15 |
| deals/show/offers/index.vue | 15 |
| deals/show/Products.vue | 13 |
| deals/Show.vue | 272 |
| events/Form.vue | 294 |
| events/Home.vue | 9 |
| events/index.vue | 111 |
| events/sections/Home.vue | 9 |
| events/sections/index.vue | 190 |
| events/sections/SectionCard.vue | 82 |
| eventsPage/hero/Form.vue | 152 (diff vs blogsPage/hero/Form.vue: only lines 3,48,51-52,88,109 differ) |
| eventsPage/Home.vue | 9 |
| facility/Form.vue | 81 |
| facility/Home.vue | 9 |
| facility/index.vue | 142 |
| facility/Show.vue | 50 (identical copy, verified by diff) |
| facility/steps/FacilityDetails.vue | 182 |
| features/Form.vue | 332 |
| features/Home.vue | 9 |
| features/index.vue | 151 |
| **TOTAL: 78 files** | **9043** |
No binary assets in these folders.

Also consulted (outside scope, read partially for behaviour of props passed from scope): components/inputs/BaseFile.vue, BaseFileMulti.vue, BaseSelect.vue, BaseTreeSelect.vue, components/global/Deleter.vue, components/cards/{DetailsCard,BlogCard,EventCard,CategoryCard,ColorsCard,CancelDetailsCard,FeaturesCard}.vue, components/cards/brands/BrandCard.vue, components/cards/Categories/Category.vue, router/index.ts (route/unrouted check), .env (keys only), package.json.

#### Counts
- Direct HTTP call sites in scope: 65 (axios get/post/delete statements) + 1 indirect Deleter in events/sections = 66 B-entries; of these ~12 are dead/unrouted/commented-path (B-C3, B-BR2, B-BR5, B-BR6, B-CA2, B-CA3, B-C1a-c, B-EV4).
- Indirect component-driven call sites listed in B-summary: 28 rows.
- Realtime: 2 socket.io subscriptions (`ticket-list:{adminId}`, `ticket-details:{ticketId}`).

## Appendix G — source: `G-company-g-to-z.md`

### G — src/views/company: governance … zones (21 folders)

Scope: 72 files, 9,661 lines, all `.vue`, no binary assets. Every file was read in full with `cat -n`.
All HTTP goes through the **global axios** (`import axios from "axios"`), so every URL below is relative to `{host}/api/dashboard/`. These files never use `apiV1`, `apiV2`, `import.meta.env`, absolute URLs, localStorage or sessionStorage. The one exception is a COMMENTED `axios.defaults.baseURL + 'export_…'` in sub-categories/index.vue.

Conventions used everywhere in this scope (unless noted):
- Create = `POST <res>` with **multipart FormData**. Update = `POST <res>/{id}` with FormData field `_method=PUT` (Laravel method spoofing). The .NET backend MUST honour `_method` on multipart POST.
- Localized fields are sent as `ar[x]`, `en[x]`, and sometimes `urd[x]` (Urdu; the locale key is literally `urd`). They are read back as nested objects `res.data.data.ar.x` / `.en.x` / `.urd.x`.
- Booleans are sent as `1`/`0` (unary `+bool` → FormData string "1"/"0").
- Success → `toast.success(res.data.message)` (in setTimeout 300ms). Error → `toast.error(e.response.data.message)`. **No screen in this scope reads `errors[field]`.**
- Lists read `res.data.data` (array) and `res.data.meta` (passed to `<base-pagination :item>`; some screens also do `meta.total--`).
- Single-record "page content" endpoints (governance/home/servicesPage) GET returns an ARRAY and the FE reads `res.data.data[0]`. POST has no id (an upsert/singleton).
- Image fields come in two shapes, so both must be preserved per entity: `image.media` (object with `media` URL) vs `image` (flat URL string). See the per-entity notes.

#### A. Files read (path relative to repo root `src/views/company/`, line count)

| File | Lines | Routed? |
|---|---|---|
| governance/Home.vue | 9 | yes |
| governance/disclosure/Form.vue | 153 | yes |
| governance/regulations/Form.vue | 198 | yes |
| home/Home.vue | 9 | yes |
| home/hero/Form.vue | 195 | yes |
| home/points/Form.vue | 342 | yes |
| home/un/Form.vue | 152 | yes |
| joins/Home.vue | 9 | yes |
| joins/Form.vue | 291 | **NO** (not in router) |
| joins/index.vue | 408 | yes |
| members/Home.vue | 9 | yes |
| members/Form.vue | 167 | yes |
| members/index.vue | 141 | yes |
| notifications/Home.vue | 9 | yes |
| notifications/Form.vue | 201 | yes |
| notifications/index.vue | 248 | yes |
| notifications/Show.vue | 176 | yes |
| permission-categories/Home.vue | 9 | yes |
| permission-categories/Form.vue | 218 | yes |
| permission-categories/index.vue | 125 | yes |
| permission-categories/Row.vue | 109 | not imported (dup of roles/Row.vue) |
| permission-labels/Home.vue | 9 | yes |
| permission-labels/Form.vue | 196 | yes |
| permission-labels/index.vue | 104 | yes |
| permission-labels/Row.vue | 109 | not imported (dup) |
| permissions/Home.vue | 9 | yes |
| permissions/Form.vue | 759 | yes |
| permissions/index.vue | 233 | yes |
| permissions/Row.vue | 109 | not imported (dup) |
| rating-questions/Home.vue | 9 | yes |
| rating-questions/Form.vue | 79 | yes |
| rating-questions/index.vue | 139 | yes |
| rating-questions/Show.vue | 50 | **NO** (and broken imports) |
| rating-questions/steps/FacilityDetails.vue | 161 | via Form |
| reports/Home.vue | 9 | yes |
| reports/index.vue | 155 | yes |
| roles/Home.vue | 9 | yes |
| roles/Form.vue | 232 | yes |
| roles/index.vue | 103 | yes |
| roles/Row.vue | 109 | imported by roles/Form |
| services/Home.vue | 9 | yes |
| services/Form.vue | 212 | yes |
| services/index.vue | 129 | yes |
| servicesPage/Home.vue | 9 | NO (hero Form routed directly) |
| servicesPage/hero/Form.vue | 152 | yes |
| shipping/Home.vue | 9 | yes |
| shipping/Form.vue | 203 | yes |
| shipping/index.vue | 110 | yes |
| sizes/Home.vue | 9 | yes |
| sizes/Form.vue | 231 | yes |
| sizes/index.vue | 110 | yes |
| sliders/Home.vue | 9 | yes |
| sliders/Form.vue | 331 | yes |
| sliders/index.vue | 121 | yes |
| structure/Home.vue | 9 | yes |
| structure/Form.vue | 217 | yes |
| structure/index.vue | 110 | yes |
| sub-categories/Home.vue | 9 | yes |
| sub-categories/Form.vue | 96 | yes |
| sub-categories/index.vue | 241 | yes |
| sub-categories/Show.vue | 50 | **NO** (and broken imports) |
| sub-categories/steps/CategoryDetails.vue | 271 | via Form |
| themes/Home.vue | 9 | yes |
| themes/Form.vue | 179 | yes |
| themes/index.vue | 119 | yes |
| un-goals/Home.vue | 9 | yes |
| un-goals/Form.vue | 220 | yes |
| un-goals/index.vue | 140 | yes |
| zones/Home.vue | 10 | yes |
| zones/Form.vue | 256 | yes |
| zones/index.vue | 151 | yes |
| zones/Trashes.vue | 160 | **NO** |

Total: 72 files, 9,661 lines. "Routed?" comes from grepping `src/router/index.ts` for each file path.

#### B. API call inventory (70 direct axios call sites; all global axios)

Format: `file:line` | METHOD | URL | body / params | response read. Full field detail is in section C.

| # | file:line | M | URL | Request | Response read |
|---|---|---|---|---|---|
| 1 | governance/disclosure/Form.vue:135 | GET | `governance-disclosure-and-orality` | – | `data[0].image?.media`, `data[0].file?.media`, `data[0].id` |
| 2 | governance/disclosure/Form.vue:120 | POST | `governance-disclosure-and-orality` | FD: `image`?, `file`? | `message` |
| 3 | governance/regulations/Form.vue:155 | GET | `governance-policies-and-regulations` | – | `data[0].ar.desc`, `.en.desc`, `.image?.media`, `.file?.media`, `.id` |
| 4 | governance/regulations/Form.vue:140 | POST | `governance-policies-and-regulations` | FD: `image`?, `file`?, `ar[desc]`, `en[desc]` | `message` |
| 5 | home/hero/Form.vue:148 | GET | `home-hero-section` | – | `data[0].ar.title/.en.title/.ar.desc/.en.desc/.image?.media/.id` |
| 6 | home/hero/Form.vue:133 | POST | `home-hero-section` | FD: `image`?, `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]` | `message` |
| 7 | home/points/Form.vue:283 | GET | `home-hero-point` | – | `data[0..2].ar.title/.en.title/.ar.desc/.en.desc/.image?.media`; `data[0].id` |
| 8 | home/points/Form.vue:268 | POST | `home-hero-point` | FD: `data[i][image]`, `data[i][ar][title]`, `data[i][en][title]`, `data[i][ar][desc]`, `data[i][en][desc]` for i=0,1,2 (image always appended, may be "") | `message` |
| 9 | home/un/Form.vue:109 | GET | `home-united-nations-goals-content` | – | `data[0].ar.desc/.en.desc/.id` |
| 10 | home/un/Form.vue:94 | POST | `home-united-nations-goals-content` | FD: `ar[desc]`, `en[desc]` | `message` |
| 11 | joins/Form.vue:207 (unrouted) | GET | `users/${route.params.id}` | – | `full_name`, `email`, `phone`, `country` (obj w/ `phone_code`, `phone_number_limit`), `image ?? logo`, `id` |
| 12 | joins/Form.vue:172 (unrouted) | POST | `users` / `users/${values.id}`+`_method=PUT` | FD: `image`?, `full_name`, `phone`, `phone_code`, `email`, `user_type`="user", `password`? | `message` |
| 13 | joins/index.vue:319 | GET | `join-request` | params: `user_type`, `keyword`, `page` | `data[]`, `meta` |
| 14 | joins/index.vue:343 (dead slot) | POST | `change-user-status/${id}` | FD: `status`="refused", `notes` | `data.status`; err `message` |
| 15 | joins/index.vue:365 (dead slot) | POST | `change-user-status/${id}` | JSON: `{status:"accepted"}` | `data.status`; err `message` |
| 16 | members/Form.vue:144 | GET | `members/${id}` | – | `ar.name`, `en.name`, `ar.job_title`, `en.job_title`, `id` |
| 17 | members/Form.vue:128 | POST | `members` / `members/${id}`+PUT | FD: `ar[name]`, `en[name]`, `ar[job_title]`, `en[job_title]` | `message` |
| 18 | members/index.vue:119 | GET | `members` | params: `keyword` (no page!) | `data[]` (`{locale}.name`, `{locale}.job_title`, `id`), `meta` |
| 19 | notifications/Form.vue:166 | POST | `notifications` (/`notifications/${values.id}`+PUT, unreachable) | FD: `title`, `body`, `type` (all/client/provider/user), `user_ids[i]` | `message` |
| 20 | notifications/index.vue:212 | GET | `notifications` | params: `page` | `data[]` (`sender_data.avatar/full_name`, `title`, `body`, `is_readed`, `created_at`, `id`), `meta` |
| 21 | notifications/Show.vue:110 | GET | `notifications/${id}` | – | `id, sender_data.{avatar,full_name,phone_code,phone}, created_time, created_at, title, body, notify_type, notify_id, is_readed, read_at` |
| 22 | permission-categories/Form.vue:161 | GET | `permission_category/${id}` | – | `ar.name`, `en.name`, `key`, `icon`, `permission_label?.id`, `id` |
| 23 | permission-categories/Form.vue:124 | POST | `permission_category` / `…/${id}`+PUT | FD: `ar[name]`, `en[name]`, `icon`, `permission_label_id`, `key` ("general"/"with_category") | `message` |
| 24 | permission-categories/index.vue:112 | GET | `permission_category` | none | `data[]` (`{locale}.name`, `permission_label.{locale}.name`, `key`, `created_at`, `id`), `meta` |
| 25 | permission-labels/Form.vue:140 | GET | `permission_label/${id}` | – | `ar.name`, `en.name`, `key`, `icon`, `id` |
| 26 | permission-labels/Form.vue:104 | POST | `permission_label` / `…/${id}`+PUT | FD: `ar[name]`, `en[name]`, `icon`, `key` | `message` |
| 27 | permission-labels/index.vue:91 | GET | `permission_label` | none | `data[]` (`{locale}.name`, `id`), `meta` |
| 28 | permissions/Form.vue:699 | GET | `permission_category_not_paginated` | – | `data[].id`, `data[].{locale}.name` |
| 29 | permissions/Form.vue:658 | GET | `permission/${id}` | – | `ar.title`, `en.title`, `icon`, `front_route_name`, `show_in_side_bar`, `is_control_permission`, `permission_category` (localized NAME string), `id` |
| 30 | permissions/Form.vue:623 | POST | `permission` (create, bulk) / `permission/${id}`+PUT (edit, single) | see C, permissions | `message` |
| 31 | permissions/index.vue:220 | GET | `permission` | none | `data[]` = categories: `{locale}.name`, `key`, `created_at`, `permissions[].{id, ar.title, en.title, show_in_side_bar, is_control_permission}`; `meta` |
| 32 | rating-questions/Form.vue:56 | GET | `review_questions/${id}` | – | `ar.name`, `en.name`, `urd.name`, `type`, `is_active`; err `response.status` 404/500 |
| 33 | rating-questions/steps/FacilityDetails.vue:136 | POST | `review_questions` / `…/${id}`+PUT | FD: `is_active`(1/0), `ar[title]`, `en[title]`, `urd[title]`, `type` (provider/website) | `message` |
| 34 | rating-questions/index.vue:98 | GET | `review_questions` | params: `keyword`, `type`, `page` | `data[]` (`title`, `type`, + DetailsCard fields), `meta.total` |
| 35 | reports/index.vue:122 | GET | `reports` | none | `data.{revenues,orders,wholesale_users,providers,stories,deals,joining_requests,contacts}.{past_week,this_week}`, `data.total_sales_count[]`, `data.total_sales_values[]` |
| 36 | roles/Form.vue:180 | GET | `permission_category_not_paginated` | – | `data[].id`, `.{locale}.name`, `.permissions[].id`, `.permissions[].title ?? .{locale}.title` |
| 37 | roles/Form.vue:164 | GET | `role/${id}` | – | `ar.name`, `en.name`, `permission[].id` (singular key), `id` |
| 38 | roles/Form.vue:128 | POST | `role` / `role/${id}`+PUT | FD: `ar[name]`, `en[name]`, `permission_ids[i]` | `message` |
| 39 | roles/index.vue:90 | GET | `role` | none | `data[].name` (flat), `data[].id`, `meta` |
| 40 | services/Form.vue:164 | GET | `goals-and-service/${id}` | – | `ar.title`, `en.title`, `ar.desc`, `en.desc`, `image?.media`, `id` |
| 41 | services/Form.vue:148 | POST | `goals-and-service` / `…/${id}`+PUT | FD: `image`?, `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]` | `message` |
| 42 | services/index.vue:107 | GET | `goals-and-service` | params: `keyword` | `data[]`, `meta` |
| 43 | servicesPage/hero/Form.vue:109 | GET | `our-service-hero-content` | – | `data[0].ar.desc/.en.desc/.id` |
| 44 | servicesPage/hero/Form.vue:94 | POST | `our-service-hero-content` | FD: `ar[desc]`, `en[desc]` | `message` |
| 45 | shipping/Form.vue:180 | GET | `shipping_companies/${id}` | – | `ar.name`, `en.name`, `urd.name`, `price`, `image` (flat URL), `id` |
| 46 | shipping/Form.vue:144 | POST | `shipping_companies` / `…/${id}`+PUT | FD: `ar[name]`, `en[name]`, `urd[name]`, `price`, `image[media]`? | `message` |
| 47 | shipping/index.vue:74 | GET | `shipping_companies` | params: `page` | `data[]` (`name`, `image`, `is_active`, `id`), `meta` |
| 48 | sizes/Form.vue:201 | GET | `size/${id}` | – | `ar/en.{name,tag,desc}`, `categories[].id`, `ordering`, `id` |
| 49 | sizes/Form.vue:166 | POST | `size` / `size/${id}`+PUT | FD: `ar[name]`, `en[name]`, `ar[tag]`, `en[tag]`, `ar[desc]`, `en[desc]`, `ordering`?, `category_ids[i]` | `message` |
| 50 | sizes/index.vue:73 | GET | `size` | params: `page`, `keyword` | `data[]`, `meta` |
| 51 | sliders/Form.vue:302 | GET | `slider/${id}` | – | `ar/en.{name,desc}`, `type`, `ordering`, `products[].id`, `category_id?.id`, `provider?.id`, `images.ar`, `images.en`, `id` |
| 52 | sliders/Form.vue:267 | POST | `slider` / `slider/${id}`+PUT | FD: `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, `type`, `ordering`, `category_id`?, `provider_id`?, `product_ids[i]`, `en[image]`? (File), `ar[image]`? (File) | `message` |
| 53 | sliders/index.vue:85 | GET | `slider` | params: `page` | `data[]`, `meta` |
| 54 | structure/Form.vue:169 | GET | `organizational-structure/${id}` | – | `ar?.name`, `en?.name`, `parent?.id`, `image?.media`, `id` |
| 55 | structure/Form.vue:153 | POST | `organizational-structure` / `…/${id}`+PUT | FD: `ar[name]`, `en[name]`, `parent_id`?, `image`? | `message` |
| 56 | structure/index.vue:73 | GET | `organizational-structure` | params: `page`, `keyword` | `data[]`, `meta` |
| 57 | sub-categories/Form.vue:65 | GET | `category/${route.params.sub_id}` | – | `ar/en.{label,desc,slug}`, `image` (flat), `ordering`, `is_active`, `have_color`, `have_size`, `provider_add_product`, `parent?.id` |
| 58 | sub-categories/steps/CategoryDetails.vue:242 | POST | `category` / `category/${sub_id}`+PUT | FD: `is_active`, `ar/en[name]`, `ar/en[slug]`, `ar/en[desc]`, (`have_color`,`have_size`,`provider_add_product`) or `parent_id`, `ordering`?, `image`? (File) | `message` |
| 59 | sub-categories/index.vue:160 | GET | `category` | params: `category_id` (=route.params.id), `keyword`, `page` | `data[]`, `meta.total` |
| 60 | sub-categories/index.vue:215 (dead) | POST | `import_sub_category` | FD: `subCategory_file` (File) | `message` |
| 61 | themes/Form.vue:157 | GET | `story_themes/${id}` | – | `ar.name`, `en.name`, `urd.name`, `image` (flat), `id` |
| 62 | themes/Form.vue:122 | POST | `story_themes` / `…/${id}`+PUT | FD: `ar[name]`, `en[name]`, `urd[name]`, `image`? | `message` |
| 63 | themes/index.vue:83 | GET | `story_themes` | params: `page` | `data[]`, `meta` |
| 64 | un-goals/Form.vue:171 | GET | `united-nations-goals/${id}` | – | `ar/en.{title,desc}`, `image?.media`, `background`, `id` |
| 65 | un-goals/Form.vue:155 | POST | `united-nations-goals` / `…/${id}`+PUT | FD: `image`?, `ar[title]`, `en[title]`, `background`, `ar[desc]`, `en[desc]` | `message` |
| 66 | un-goals/index.vue:117 | GET | `united-nations-goals` | params: `keyword`, `page` | `data[]` (`{locale}.title/.desc`, `image?.media`, `background`, `id`), `meta` |
| 67 | zones/Form.vue:236 | GET | `zones/${id}` | – | `is_active`, `ar/en/urd.name`, `city.id`, `district.id`, `location`, `lat`, `lng`, `area.coordinates[0][][lng,lat]` |
| 68 | zones/Form.vue:200 | POST | `zones` / `zones/${id}`+PUT | FD: `lng`, `lat`, `location`, `ar/en/urd[name]`, `postal_code`, `city_id`, `district_id`, `is_active`, `area[i][lat]`, `area[i][lng]` (+ closing vertex) | `message` |
| 69 | zones/index.vue:94 | GET | `zones` | params: `city_id`, `district_id`, `page` | `data[]`, `meta.total` |
| 70 | zones/Trashes.vue:94 (unrouted) | GET | `delivery_area/trashed` | params: `page`, `keyword` | `data[]`, `meta.total` |

### B2. Indirect calls via shared components (props passed)

Deleter (`:url`, `method="DELETE"`):
- `joins/${item.id}`: joins/index.vue:130. Dead, because the `actions` header is commented out.
- `members/${item.id}`: members/index.vue:58
- `notifications/${item.id}`: notifications/index.vue:125
- `permission_category/${item.id}`: permission-categories/index.vue:41
- `permission_label/${item.id}`: permission-labels/index.vue:38
- `permission/${item.id}`: permissions/index.vue:62 (inner expanded row, the live one) and permissions/index.vue:75 (outer row, dead slot)
- `role/${item.id}`: roles/index.vue:38
- `united-nations-goals/${item.id}`: un-goals/index.vue:50

global-switcher (`:url`, v-model item field):
- `joins/${item.id}/toggle-active-user` (`is_admin_active_user`, DEAD) and `joins/${item.id}/toggle-ban-user` (`is_ban`, DEAD): joins/index.vue:61,66
- `members/${item.id}/toggle-active-user` (`is_member_active_user`, DEAD slot): members/index.vue:50

Cards that wrap action-menu (DELETE `${url}/${item.id}`) and global-switcher (`activate`, `item.is_active`):
- DetailsCard: url=`review_questions`, activate=`review_questions/${id}/toggle-active-item` (rating-questions/index.vue:14-15). No permissionKey is passed.
- DetailsCard: url=`size`, activate=`sizes/${id}/toggle-active-item` (plural), show-acivate=false, permission-key="sizes" (sizes/index.vue:21-22).
- ServicesCard: url=`services`, activate=`services/${id}/toggle-active-item` (services/index.vue:20-21). **Mismatch with resource `goals-and-service`.**
- ShippingCard: url=`shipping_companies`, activate=`shipping_companies/${id}/toggle-active-item` (shipping/index.vue:20-21).
- SliderCard: url=`slider`, activate=`slider/${id}/toggle-active-item` (sliders/index.vue:30-31).
- StructureCard: url=`organizational-structure`, no activate (structure/index.vue:20).
- Categories/Category: url=`category`, activate=`categories/${id}/toggle-active-item` (plural). The card also hardcodes `categories/${id}/toggle-latest-category` (sub-categories/index.vue:63-64).
- ThemeCard: url=`story_themes`, activate=`story_themes/${id}/toggle-active-item` (themes/index.vue:29-30).
- ZonesCard: url=`zones`. The card HARDCODES switcher url `features/${item.id}/toggle-active-item` (bug) (zones/index.vue:13).
- DeliveryAreasCard: url=`delivery_area`, trashed=true (zones/Trashes.vue:17, unrouted).

Select / data-source URLs (the component does a GET):
- base-phone `url="countries"` (joins/Form)
- base-select `clients_without_pagination` (multiple; notifications/Form)
- base-select `permission_label_not_paginated` (permission-categories/Form)
- base-select `providers_without_pagination` (sliders/Form)
- base-select `get_all_main_category` (sliders/Form)
- base-select `` `category/${initialValues.category}/products` `` (multiple; when no category is chosen it receives `[]` as url) (sliders/Form)
- base-select `list/organizational_structure` (structure/Form)
- base-select `cities-without-paginated` (zones/Form) and `` `districts-without-paginated?city_id=${values.city}` `` (zones/Form; query string embedded in the url prop)
- base-filter inputs `city_id` → url `cities-without-paginated`, `district_id` → url `districts-without-paginated` (zones/index)
- base-tree-select `category_tree`, selectionMode=checkbox (sizes/Form) and selectionMode=single (sub-categories/steps/CategoryDetails)
- COMMENTED: base-select `type-names` (joins/Form)

BaseFile (upload) `modalName` / `modalType`:
- contents/image and contents/file: governance x2, home/hero, home/points x3
- users/image: joins/Form
- goals/image: services/Form, un-goals/Form
- shipping_companies/image: shipping/Form
- story_themes/image: themes/Form
- org_structures/image: structure/Form
- `:returnFile=true` (raw File in multipart, no modalName): sliders/Form (`en[image]`, `ar[image]`), sub-categories CategoryDetails (`image`), sub-categories import (`subCategory_file`, modalName="importFile")

#### B3. ROLES / PERMISSIONS — exact contract (requested focus)

There are four related resources, all `snake_case` singular:

`permission_label` (top section): `{id, ar:{name}, en:{name}, key, icon}`
 └─ `permission_category` (group): `{id, ar:{name}, en:{name}, key:"general"|"with_category", icon, permission_label:{id, ar:{name}, en:{name}}, created_at}`
     └─ `permission` (route-bound item): `{id, ar:{title}, en:{title}, title?, icon, front_route_name, back_route_name, show_in_side_bar, is_control_permission, permission_category}`
`role`: `{id, name (flat, localized), ar:{name}, en:{name}, permission:[{id,...}]}`

**permission_label**
- `GET permission_label`, no params → `data[]` `{id, <locale>.name}` plus `meta`.
- `GET permission_label/{id}` → `ar.name`, `en.name`, `key`, `icon`, `id`.
- `POST permission_label` [+ `/{id}` with `_method=PUT`] multipart: `ar[name]`, `en[name]`, `icon`, `key`.
- `DELETE permission_label/{id}`.
- `GET permission_label_not_paginated` (base-select source, items need `id` and `name`).

**permission_category**
- `GET permission_category`, no params → `data[]` `{id, <locale>.name, permission_label.<locale>.name, key, created_at}` plus `meta`.
- `GET permission_category/{id}` → `ar.name`, `en.name`, `key`, `icon`, `permission_label.id`, `id`.
- `POST permission_category` [+PUT] multipart: `ar[name]`, `en[name]`, `icon`, `permission_label_id`, `key` (the "type" select: `general` | `with_category`).
- `DELETE permission_category/{id}`.
- `GET permission_category_not_paginated` → `data[]` `{id, ar:{name}, en:{name}, permissions:[{id, title?, ar:{title}, en:{title}}]}`. This is used by roles/Form (needs nested `permissions`) and by permissions/Form (needs only `id` and `<locale>.name`).

**permission**
- `GET permission` (index), no params. It returns **categories with nested permissions**: `data[] {<locale>.name, key, created_at, permissions:[{id, ar.title, en.title, show_in_side_bar, is_control_permission}]}` plus `meta`.
- `GET permission/{id}` → `ar.title`, `en.title`, `icon`, `front_route_name`, `show_in_side_bar` (truthy), `is_control_permission` (truthy), `permission_category` (**the category's localized NAME string in the current Accept-language**; the FE matches it with `==` against `permission_category_not_paginated[].<locale>.name` to preselect), `id`.
- CREATE `POST permission` (bulk repeater, multipart), for each row i:
  ```
  titles[i][ar][title]
  titles[i][en][title]
  icons[i]                    ("" when empty)
  back_route_names[i]         (only if a route was picked; e.g. "slider/.GET", "slider/*/.PUT")
  front_route_names[i]        (e.g. "sliders/show-all", "sliders/edit/")
  is_control_permissions[i]   1|0
  show_in_side_bar[i]         1|0
  permission_category_id      (once)
  ```
- UPDATE `POST permission/{id}` (multipart):
  ```
  _method=PUT   (appended TWICE)
  ar[title]
  en[title]
  icon              (only if truthy)
  back_route_name
  front_route_name
  is_control_permission   1|0
  show_in_side_bar        1|0
  permission_category_id
  ```
- Route names come from a **hardcoded catalog in permissions/Form.vue:119-564**. Its format is `backend_url = "<resource>/[*/].<HTTPVERB>"` and `frontend_url = "<fe-path>"`. Duplicate catalog ids (12, 34, 53, 55) cause the same FormData key (`back_route_names[i]`/`front_route_names[i]`, or `back_route_name`/`front_route_name`) to be appended **twice** with different values. Laravel keeps the last value. .NET must replicate "last value wins" or reject predictably.
- `DELETE permission/{id}`.

**role**
- `GET role`, no params → `data[] {id, name}` (flat localized `name`) plus `meta`.
- `GET role/{id}` → `ar.name`, `en.name`, `permission` (**singular key**, array of permission objects; only `.id` is used), `id`.
- `POST role` [+ `/{id}` with `_method=PUT`] multipart:
  ```
  ar[name]
  en[name]
  permission_ids[0], permission_ids[1], ...   (numeric permission ids)
  ```
  Validation requires at least one permission.
- `DELETE role/{id}`.
- Type requirement: Row.vue toggles with `Set.has` / `Array.includes` (strict equality). So `role.permission[].id` and `permission_category_not_paginated[].permissions[].id` must have the same JSON type (number), or checkboxes and the "all/some" state break.

**Permission helper calls in scope** (all calls with exact args):
- sliders/index.vue:7 `checkPermission('sliders', 'store')` (base-filter `:canStore`)
- sliders/index.vue:44 `checkPermission('sliders', 'store')` (empty-state add button)
- notifications/index.vue:141 imports checkPermission but never calls it.
- Indirect: SliderCard uses `checkPermission('sliders','update')` and `('sliders','destroy')`. DetailsCard uses `checkPermission(permissionKey,'destroy')` and `checkPermission(permissionKey,'update')`, with permissionKey="sizes" (sizes) or undefined (rating-questions). Categories/Category uses `checkPermission('categories','update')` and `('categories','destroy')`.
- No checkGroup, checkSinglePermission or checkRootPermission calls in this scope.

#### C. Per screen / component (detailed notes, file by file)

#### governance
- governance/Home.vue: router-view only.
- governance/disclosure/Form.vue (153) — single-record CMS form "Governance > Disclosure & Orality".
  - L135 GET `governance-disclosure-and-orality` (global axios). Reads `res.data.data[0]` -> `.image?.media` (preview URL), `.file?.media` (pdf URL put into initialValues.file!), `.id`. Assumes data is ARRAY (index [0]); crashes if empty (result.image on undefined).
  - L120 POST `governance-disclosure-and-orality` FormData: `image` (only if truthy; value = BaseFile v-model:image output), `file` (only if truthy). NOTE: initialValues.file is set from GET to the existing media URL string, so on re-save `file` = existing URL string (not a File) unless user re-picks -> backend must accept a URL/string in `file`. Response `res.data.message` toast; error `e.response.data.message`.
  - base-file props: image: modalName="contents" modalType="image" name="image" accept png/webp/jpeg no_preview, emits uploading; file: modalName="contents" modalType="file" name="file" accept application/pdf, v-model:itemValue AND v-model:image both = initialValues.file.
  - No permission checks. Validation: file required, image required unless preview.
- governance/regulations/Form.vue (198) — "Policies & Regulations".
  - L155 GET `governance-policies-and-regulations` -> `res.data.data[0]`: `.ar.desc`, `.en.desc`, `.image?.media`, `.file?.media`, `.id`.
  - L140 POST `governance-policies-and-regulations` FormData: `image` (if truthy), `file` (if truthy; same URL-string issue), `ar[desc]`, `en[desc]`. Toast res.data.message / e.response.data.message.
  - Breadcrumb path typo "/regulations/disclosure".
#### home
- home/Home.vue: router-view.
- home/hero/Form.vue (195) — Home hero section.
  - L148 GET `home-hero-section` -> res.data.data[0]: `.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image?.media`, `.id`.
  - L133 POST `home-hero-section` FormData: `image` (if truthy), `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`. No id/_method sent (upsert singleton). Toast res.data.message; err e.response.data.message.
- home/points/Form.vue (342) — 3 fixed "hero points" cards.
  - L283 GET `home-hero-point` -> res.data.data[0..2] each: `.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image?.media`; `.id` of [0]. Expects array of exactly 3 ordered items.
  - L268 POST `home-hero-point` FormData: `data[0][image]`,`data[1][image]`,`data[2][image]` (ALWAYS appended, even when empty "" -> sends empty string if no new upload), `data[i][ar][title]`, `data[i][en][title]`, `data[i][ar][desc]`, `data[i][en][desc]` for i=0..2. No ids sent -> backend must replace/upsert by position. Toast res.data.message / err e.response.data.message.
  - base-file x3: modalName="contents" modalType="image" names image1/image2/image3.
  - Oddity: validation uses initialValues.preview (undefined) instead of preview1..3 -> image required on every save unless new upload... (yup test returns undefined when no value) — effectively image1..3 required each time? Actually value = form field image1 which VeeForm initial "" -> fails; unclear UX bug.
- home/un/Form.vue (152) — UN goals section text.
  - L109 GET `home-united-nations-goals-content` -> res.data.data[0]: `.ar.desc`, `.en.desc`, `.id`.
  - L94 POST `home-united-nations-goals-content` FormData: `ar[desc]`, `en[desc]`. Toast res.data.message / e.response.data.message.
#### joins
- joins/Home.vue: router-view.
- joins/Form.vue (291) — NOTE: despite folder "joins", it is a copy of a USERS form: posts to `users`, breadcrumbs /users, redirects to /users. (Possibly not routed for joins; check router.)
  - L207 GET `users/${route.params.id}` (only when route.params.id) -> res.data.data: `.full_name`, `.email`, `.phone`, `.country` (object assigned to phoneCode & phone_code; must contain `phone_code` and `phone_number_limit` used by validation), `.image ?? .logo` (preview URL), `.id`.
  - L172 POST `users` (create) or POST `users/${values.id}` with `_method=PUT` (edit; note uses values.id from initialValues.id). FormData: `image` (if truthy), `full_name`, `phone`, `phone_code` (= values.phoneCode.phone_code), `email`, `user_type`="user" (hardcoded), `password` (only if non-empty). No password_confirmation sent. Success: toast res.data.message, push /users. Error: toast e.response.data.message.
  - base-phone url="countries" (component fetches GET countries); base-file modalName="users" modalType="image".
  - COMMENTED: base-select url="type-names"; `user_type` from values.type.
- joins/index.vue (408) — Join requests list ("sidebar.Joins.title").
  - L319 GET `join-request` params (URLSearchParams): `user_type` (= route.query.type || ""), `keyword` (route.query.keyword || ""), `page` (+route.query.page || 1). Reads `res.data.data` (array items), `res.data.meta` (paginator -> base-pagination).
  - Displayed row fields (headers keys): `name`, `email`, `phone`, `work_place`, `id_card_number`, `id_card_resource`, `d_o_b`, `residence_place`, `annual_subscription_amount`, `created_at` (raw, no formatting). Slots defined for `full_name` (item.image, item.full_name), `company` (item.company?.name), `phone`, `email`, `is_admin_active_user`, `is_ban`, `action` (item.status=='pending'), `account_verification`, `actions` — but headers for is_admin_active_user/is_ban/actions are COMMENTED and there is no `action`/`full_name`/`company`/`account_verification` header => those slots are DEAD (never rendered). Dead-but-present indirect calls: global-switcher url `joins/${item.id}/toggle-active-user` (v-model item.is_admin_active_user), `joins/${item.id}/toggle-ban-user` (item.is_ban); Deleter url `joins/${item.id}` method DELETE; router-links /joins/show/:id, /joins/form/:id.
  - Dead (slot not rendered): L343 POST `change-user-status/${id}` FormData {status:"refused", notes: reject_reason} -> reads res.data.data.status; err toast err.response.data.message. L365 POST `change-user-status/${id}` JSON {status:"accepted"} -> res.data.data.status; err err.response.data.message shown in notify modal.
  - `inputs` filter def (type select options user/trader/admin) unused because base-filter COMMENTED.
  - watch route.query -> refetch. No permission checks.
#### members
- members/Home.vue: router-view.
- members/Form.vue (167) — Create/edit member (board/team member: name + job title, bilingual).
  - L144 GET `members/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.ar.job_title`, `.en.job_title`, `.id`.
  - L128 POST `members` or POST `members/${route.params.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `ar[job_title]`, `en[job_title]`. Success toast res.data.message, push /members. Err toast e.response.data.message.
- members/index.vue (141) — list.
  - L119 GET `members` params {keyword: route.query.keyword || ""} — NO `page` param sent (base-pagination changes route.query.page -> watch refetches, but page not forwarded => pagination broken / backend may return unpaginated). Reads res.data.data, res.data.meta.
  - Columns: keys `${locale}.name` and `${locale}.job_title` (Vuetify nested path => item.ar.name / item.en.name etc. — requires per-locale nested objects in list response), `actions`.
  - actions slot: router-link /members/form/:id; Deleter url `members/${item.id}` method="DELETE" (emits remove -> splice).
  - Dead slots (no header): `name` (item.full_name,item.image), `email`, `phone_complete_form`, `is_member_active_user` -> global-switcher url `members/${item.id}/toggle-active-user` (DEAD).
  - base-filter name="Members" inputs=[] keyword=true; @action push /members/form.
#### notifications
- notifications/Home.vue: router-view.
- notifications/Form.vue (201) — Send notification.
  - No GET (edit mode never loads data although it supports route.params.id).
  - L166 POST `notifications` (or POST `notifications/${values.id}` + `_method=PUT` if route.params.id; values.id = "" initial => would hit `notifications/` — effectively unused). FormData: `title`, `body`, `type` (one of "all" | "client" | "provider" | "user"), `user_ids[${index}]` = el.id for each selected user (only when type==='user' selection non-empty; actually appended whenever values.users non-empty). Success toast res.data.message, push /notifications. Err toast e.response.data.message.
  - base-select id/name="users" url="clients_without_pagination" :filter=true :multiple=true v-model:itemValue initialValues.users (shown only when type==='user'). Items need `.id`.
  - Breadcrumb back="/themes" (copy-paste oddity).
- notifications/index.vue (248) — list of admin-sent notifications.
  - L212 GET `notifications` params {page: route.query.page || 1}. NOTE collides conceptually with Pinia app.ts which also GETs `notifications` (admin's own notification bell) — same endpoint used for both purposes. Reads res.data.data, res.data.meta. Error stored err.response (unused).
  - Columns: index (#), `image` slot -> item.sender_data?.avatar, item.sender_data?.full_name; `title`; `body`; `is_readed` (truthy bool -> yes/no; getStatusColor 'finished'/'refused'); `created_at` (string displayed as-is); actions.
  - actions: router-link /notifications/show/:id; Deleter url `notifications/${item.id}` method="DELETE".
  - Dead slots: start_at/end_at (new Date(...).toLocaleDateString; uses `locale` which is not destructured -> undefined), amount_value (item.amount_value, item.amount_type=='value', item.currency).
  - base-filter v-if items.length||dataFilterd (dataFilterd is NOT defined in this file -> undefined), name="notification", inputs=[], keyword=false, @action push /notifications/form.
  - checkPermission imported but NEVER called. Template uses `breads` but script defines `breadItems` (breadcrumbs gets undefined).
  - COMMENTED: MultiArchive url="delete_ids" model="order_notifications"; global-switcher model="order_notifications" item.is_active; edit link /notifications/form/:id; archive link /menu-setup/order-notifications/archived.
- notifications/Show.vue (176) — notification detail.
  - L110 GET `notifications/${route.params.id}` (watch immediate) -> res.data.data: `.id`, `.sender_data.avatar` (img src URL), `.sender_data.full_name`, `.sender_data.phone_code`, `.sender_data.phone`, `.created_time`, `.created_at` (both pre-formatted strings displayed raw), `.title`, `.body`, `.notify_type`, `.notify_id`, `.is_readed` (bool), `.read_at` (parsed with new Date() -> toLocaleDateString; must be JS-parseable date; null -> 1970/Invalid). `locale` referenced in template but not defined in script.
#### permission-categories (backend "permission_category" — groups of permissions under a label/section)
- permission-categories/Home.vue: router-view.
- permission-categories/Form.vue (218)
  - L161 GET `permission_category/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.key` (-> type select; values "general" | "with_category"), `.icon` (string, e.g. icon class/name), `.permission_label?.id`, `.id`.
  - L124 POST `permission_category` or POST `permission_category/${values.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `icon` (string, may be "" ), `permission_label_id` (= selected id; validated as yup.string so id may be number coerced), `key` (= type: "general" | "with_category"). Success toast res.data.message, push /permission-categories. Err e.response.data.message.
  - base-select permissionLabel url="permission_label_not_paginated" filter=true multiple=false (expects items with id + name). base-select type static options [{id:"general"},{id:"with_category"}].
  - COMMENTED: base-input `key`. initialValues.permissions unused; permissionsloading unused.
- permission-categories/Row.vue (109) — UNUSED-LOOKING copy of the permission-checkbox row component (identical to roles/Row.vue). Props: permissions:number[], name:string, value: array of {id,...}. useField("permissions"). Renders VeeField name="permissions" type=checkbox :value=item.id; label `item.title ?? item[locale].title`. Emits update:permissions with array of ids. No HTTP.
- permission-categories/index.vue (125)
  - L112 GET `permission_category` — NO params at all (no page/keyword) though base-pagination is rendered from res.data.meta. Reads res.data.data, res.data.meta.
  - Columns: `${locale}.name` (item.ar.name / item.en.name), `permission_label[${locale}].name` (Vuetify path -> item.permission_label.ar.name / .en.name), `key`, `created_at` (raw string), actions.
  - actions: router-link /permission-categories/form/:id; Deleter url `permission_category/${item.id}` method DELETE.
  - base-filter v-if items.length inputs=[] keyword=false -> push /permission-categories/form.
#### permission-labels (top-level permission "label"/section)
- permission-labels/Home.vue: router-view.
- permission-labels/Form.vue (196)
  - L140 GET `permission_label/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.key`, `.icon`, `.id`.
  - L104 POST `permission_label` or POST `permission_label/${values.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `icon` (string), `key` (free-text string, optional). Success toast res.data.message, push /permission-labels. Err e.response.data.message.
- permission-labels/Row.vue (109) — byte-identical to permission-categories/Row.vue (diff = none). No HTTP.
- permission-labels/index.vue (104)
  - L91 GET `permission_label` — no params. Reads res.data.data, res.data.meta.
  - Columns: `${locale}.name`, actions. Deleter url `permission_label/${item.id}` method DELETE; edit link /permission-labels/form/:id.
#### permissions (individual permission = route-bound item under a permission_category)
- permissions/Home.vue: router-view.
- permissions/Form.vue (759) — create MANY permissions at once (repeater) or edit ONE.
  - L699 GET `permission_category_not_paginated` (onMounted, always) -> res.data.data[] each `.id`, `[locale].name` (i.e. `.ar.name`/`.en.name`) mapped to options {id, name}. Then if route.params.id -> getData().
  - L658 GET `permission/${route.params.id}` -> res.data.data: `.ar.title`, `.en.title`, `.icon`, `.front_route_name` (matched with == against hardcoded allRoutes[].frontend_url to recover the selected route option), `.show_in_side_bar` (truthy), `.is_control_permission` (truthy), `.permission_category` (compared with == against the LOCALIZED category NAME string — so backend must return permission_category as the localized name STRING in current Accept-language, not an id/object), `.id`. console.log left in.
  - L623 POST `permission` (create) — FormData, per repeater row index i:
      `titles[i][ar][title]`, `titles[i][en][title]`, `icons[i]` (string or ""), `back_route_names[i]` & `front_route_names[i]` (only if a route chosen; from hardcoded allRoutes backend_url/frontend_url), `is_control_permissions[i]` (1|0 via unary +bool), `show_in_side_bar[i]` (1|0); plus `permission_category_id` (= select "permissionLabel" value — the label name is misleading, it's a permission_category id).
  - L623 POST `permission/${values.id}` + `_method=PUT` (edit) — FormData (single row): `_method`=PUT appended TWICE (once at L580, again inside map L586), `ar[title]`, `en[title]`, `icon` (only if truthy), `back_route_name`, `front_route_name`, `is_control_permission` (1|0), `show_in_side_bar` (1|0), `permission_category_id`.
  - Success toast res.data.message, push /permissions. Error toast e.response.data.message.
  - HARDCODED route catalog `allRoutes` (L119-564): option {key,id,name(AR),frontend_url,backend_url}. backend_url format "<resource>/.<VERB>" or "<resource>/*/.<VERB>" (e.g. "slider/.GET", "slider/*/.PUT", "client/*/.DELETE", "settings/*/.POST", "cashout_requests/.GET"). Keys present: sliders, clients, providers, categories, features, sizes, colors, coupons, reject_reasons, about, terms, policy, transactions, settings, withdraw.
    DUPLICATE ids in catalog: 34 (coupon/.POST & cashout_requests/.GET), 53 (privacy/.GET & settings/.GET), 55 (privacy/*/.PUT & settings/*/.POST), 12 (provider/*/.GET & withdraw). Because submit uses allRoutes.map(if id==...) the same FormData key (e.g. `back_route_names[i]`) is appended TWICE for these ids => Laravel keeps the last; .NET binder behavior differs (must replicate "last wins" or front breaks). Also entry id 12 backend_url has a stray backtick: "cashout-requests/*/accept/.POST`" and uses hyphen vs "cashout_requests" elsewhere. Terms delete (id 52) points to about/*/.DELETE (copy-paste). sizes show-all duplicated (ids 24 & 29).
  - Validation: only permissionLabel required. Repeater add/remove buttons hidden in edit mode. Template references `titleEn` (undefined) in delete-button condition.
- permissions/index.vue (233)
  - L220 GET `permission` — no params. IMPORTANT SHAPE: the list endpoint returns permission CATEGORIES with nested permissions: res.data.data[] each: `[locale].name` (header key `${locale}.name`), `key`, `created_at` (raw), `permissions[]` (expanded row) each `.id`, `.ar.title`, `.en.title`, `.show_in_side_bar` (truthy), `.is_control_permission` (truthy). res.data.meta -> paginator.
  - Expanded row actions: router-link /permissions/form/:permissionId; Deleter url `permission/${item.id}` (inner permission id) method DELETE; @remove splices OUTER items by INNER index (bug).
  - Outer `item.actions` slot DEAD (actions header commented). clickRow() unused, console.logs.
- permissions/Row.vue (109) — identical to permission-categories/Row.vue. No HTTP.
#### roles
- roles/Home.vue: router-view.
- roles/Form.vue (232) — create/edit role with permission matrix. Uses ./Row.vue.
  - L180 GET `permission_category_not_paginated` (always, onBeforeMount) -> res.data.data[] (categories) each: `.id` (v-for key), `[locale].name` (i.e. `.ar.name`/`.en.name`, row label), `.permissions[]` each `.id` (checkbox value — number expected), `.title` (preferred) else `[locale].title` (`.ar.title`/`.en.title`) as checkbox label.
  - L164 GET `role/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.permission` (SINGULAR key; array of objects, only `.id` read -> initialValues.permissions = ids), `.id`.
  - L128 POST `role` (create) or POST `role/${values.id}` + `_method=PUT` (edit). FormData:
      `ar[name]`, `en[name]`, `permission_ids[0]`, `permission_ids[1]`, ... (indexed; value = permission id as emitted by Row: the raw `item.id` from category.permissions — typed number). Validation: at least 1 permission.
  - Success toast res.data.message, push /roles. Err toast e.response.data.message.
  - Type caveat: Row uses Set.has / Array.includes (strict) between role.permission[].id and category.permissions[].id — both must be same JS type (numbers) or pre-checking/"all/some" state breaks.
  - Skeleton import unused; permissionsloading not used in template.
- roles/Row.vue (109) — the permission row (identical copy in permission-categories/, permission-labels/, permissions/). Props: permissions (number[] selected ids, v-model:permissions), name (category name), value (category.permissions array). Header checkbox toggles all ids of the category (all->remove; some/none->add). Each checkbox: VeeField name="permissions" type=checkbox :value=item.id; label item.title ?? item[locale].title. Emits update:permissions + sets vee field "permissions". No HTTP.
- roles/index.vue (103)
  - L90 GET `role` — no params. res.data.data[] each `.name` (flat, localized string expected — unlike other entities using `.ar.name`), `.id`; res.data.meta -> paginator.
  - actions: edit /roles/form/:id; Deleter url `role/${item.id}` method DELETE.
#### rating-questions (backend "review_questions")
- rating-questions/Home.vue: router-view.
- rating-questions/Form.vue (79) — wrapper; loads data then renders steps/FacilityDetails.
  - L56 GET `review_questions/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.urd.name` (Urdu locale key "urd"), `.type`, `.is_active`. Error: errResponse = err.response; `.status === 404` -> NotFound, `=== 500` -> GlobalError.
  - NOTE mismatch: reads `{locale}.name` but submits `{locale}[title]` (see FacilityDetails) — backend must expose `name` inside ar/en/urd objects (and index reads flat `title`).
- rating-questions/steps/FacilityDetails.vue (161)
  - L136 POST `review_questions` or POST `review_questions/${route.params.id}` + `_method=PUT`. FormData: `is_active` (1|0 via +bool), `ar[title]`, `en[title]`, `urd[title]`, `type` ("provider" | "website"). Success toast res.data.message, push /rating-questions. Err toast e.response.data.message.
  - Cancel link goes to /cancel-reasons (copy-paste). Dead code re categoryIcon/categoryImage.
- rating-questions/index.vue (139)
  - L98 GET `review_questions` params {keyword: route.query.keyword||"", type: route.query.type||"" ("provider"|"website"|""), page: +route.query.page||1}. res.data.data[] mapped: `...item, name: item.title (flat localized string), type: t(`rate.${item.type}`)` ; res.data.meta (paginator; remove() does paginator.total-- => meta.total must be number).
  - Renders DetailsCard (@/components/cards/DetailsCard.vue) per item with url="review_questions" (DetailsCard passes as :name to action-menu -> DELETE `review_questions/${id}`) and :activate=`review_questions/${item.id}/toggle-active-item` (global-switcher on item.is_active), showAcivate=true. No permissionKey prop passed -> DetailsCard calls checkPermission(undefined,'destroy'/'update').
  - base-filter name="rating-questions" inputs=[type select options ""/provider/website] keyword=true.
- rating-questions/Show.vue (50) — DEAD/BROKEN: imports ./show/Details.vue, ./show/Owner.vue, ./show/Subscription.vue which DO NOT EXIST in the folder (would fail Vite build if routed). Static placeholder data, no HTTP.
#### reports
- reports/Home.vue: router-view.
- reports/index.vue (155) — statistics dashboard.
  - L122 GET `reports` — NO params (date filter is pushed to route.query.date but NOT sent to API). Called onMounted and on every dateFilter change.
  - Response: res.data.data is an OBJECT; for each key in [revenues, orders, wholesale_users, providers, stories, deals, joining_requests, contacts] reads `.past_week`, `.this_week` (copied into local cards). `res.data.data.total_sales_count` and `res.data.data.total_sales_values` passed to Bar chart (Bar maps array items: label = item.title || item.name || item.time; value = parseFloat(item.avg || item.rate_avg || item.values)). total_sales_values reused for "App download" chart. Doughnut gets literal "0".
  - Oddity: StaticsCard displays `data.count` only (past_week/this_week display commented out in StaticsCard) => cards always show 0 regardless of API. Export button has no handler. base-date min-date = today.
#### services (backend "goals-and-service")
- services/Home.vue: router-view.
- services/Form.vue (212)
  - L164 GET `goals-and-service/${route.params.id}` -> res.data.data: `.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image?.media`, `.id`.
  - L148 POST `goals-and-service` or POST `goals-and-service/${route.params.id}` + `_method=PUT`. FormData: `image` (if truthy, from base-file modalName="goals" modalType="image"), `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`. Success toast res.data.message, push /services. Err e.response.data.message.
- services/index.vue (129)
  - L107 GET `goals-and-service` params {keyword: route.query.keyword||""} (no page). res.data.data, res.data.meta.
  - Renders ServicesCard per item with url="services" and activate=`services/${item.id}/toggle-active-item` => MISMATCH: list/CRUD uses `goals-and-service` but delete (via action-menu name=url -> DELETE `services/${id}`) and toggle (global-switcher POST/GET `services/${id}/toggle-active-item`) target `services`. ServicesCard reads item.id, item.is_active, item.image?.media, item[locale]?.title, item[locale]?.desc, item.name (alt).
  - `headers` defined but unused (no table). errResponse referenced in template but not defined (always undefined).
#### servicesPage
- servicesPage/Home.vue: router-view.
- servicesPage/hero/Form.vue (152) — "Our services" page hero text.
  - L109 GET `our-service-hero-content` -> res.data.data[0]: `.ar.desc`, `.en.desc`, `.id`.
  - L94 POST `our-service-hero-content` FormData: `ar[desc]`, `en[desc]`. Toast res.data.message / e.response.data.message.
#### shipping (backend "shipping_companies"; FE route /shipping-companies)
- shipping/Home.vue: router-view.
- shipping/Form.vue (203)
  - L180 GET `shipping_companies/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.urd.name`, `.price`, `.image` (flat URL string -> preview; NOT `.image.media`), `.id`.
  - L144 POST `shipping_companies` or POST `shipping_companies/${values.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `urd[name]`, `price` (raw input string; "undefined" string if empty on create since price not in initialValues), `image[media]` (NESTED key! only if values.image truthy; value from base-file modalName="shipping_companies" modalType="image" name="image"). Success toast res.data.message, push /shipping-companies. Err e.response.data.message.
- shipping/index.vue (110)
  - L74 GET `shipping_companies` params {page: route.query.page || 1}. res.data.data, res.data.meta; err -> errResponse.status 404/500 pages.
  - ShippingCard per item, url="shipping_companies" (action-menu DELETE `shipping_companies/${id}`), activate=`shipping_companies/${item.id}/toggle-active-item` (global-switcher, item.is_active). Card reads item.name (flat localized), item.image (flat URL), item.id, item.is_active.
  - base-filter inputs=[] name="Shipping and Delivery" keyword=false (no add button props).
#### sizes (backend "size")
- sizes/Home.vue: router-view.
- sizes/Form.vue (231)
  - L201 GET `size/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.ar.tag`, `.en.tag`, `.ar.desc`, `.en.desc` (HTML from Quill), `.categories[]` (only `.id` used -> built into PrimeVue TreeSelect checkbox map {id:{checked:true,partialChecked:false}}), `.ordering`, `.id`.
  - L166 POST `size` or POST `size/${values.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `ar[tag]`, `en[tag]`, `ar[desc]`, `en[desc]` (Quill HTML), `ordering` (only if truthy), `category_ids[${index}]` (Number(key) for each tree-select key whose `.checked === true` — includes parent nodes when fully checked). Success toast res.data.message, push /sizes. Err e.response.data.message.
  - base-tree-select url="category_tree" selectionMode="checkbox" filter=true (component fetches GET category_tree; node keys must be the category ids).
- sizes/index.vue (110)
  - L73 GET `size` params {page: route.query.page||1, keyword: route.query.keyword||""}. res.data.data, res.data.meta; err.response.status 404/500.
  - DetailsCard per item: permission-key="sizes" (DetailsCard does checkPermission("sizes","destroy") for remove and checkPermission("sizes","update") for switch disable), url="size" (DELETE `size/${id}` via action-menu), show-acivate=false, activate=`sizes/${item.id}/toggle-active-item` (note PLURAL `sizes` vs resource `size`; switch hidden anyway since show-acivate=false — verify DetailsCard). DetailsCard reads item.image, item.name, item.desc||item.tag, item.parent?.name, item.ordering, item.categories[], item.is_active, item.created_at.
  - (DetailsCard detail: categories chips render `category.label` (so list items' categories[] need `id` + `label`); global-switcher only when showAcivate.)
#### sliders (backend "slider")
- sliders/Home.vue: router-view.
- sliders/Form.vue (331)
  - L302 GET `slider/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.ar.desc`, `.en.desc` (Quill HTML), `.type` ("provider"|"category"), `.ordering`, `.products[]` (mapped to ids `.id`), `.category_id?.id` (NOTE: `category_id` is an OBJECT with id!), `.provider?.id`, `.images.ar`, `.images.en` (URL strings for previews; `.images` must exist or crash), `.id`.
  - L267 POST `slider` or POST `slider/${values.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, `type`, `ordering`, `category_id` (if truthy), `provider_id` (if truthy), `product_ids[${index}]` = el.id for each products element (on EDIT without touching, products is array of raw ids => el.id undefined => sends "undefined" — depends on base-select normalizing), `en[image]` (if set) and `ar[image]` (if set) — base-file :returnFile=true => raw File binary multipart (not pre-uploaded path). Success toast res.data.message, push /sliders. Err e.response.data.message.
  - base-selects: provider url="providers_without_pagination" filter (shown when type=='provider'); category url="get_all_main_category" filter (type=='category'); products url=`category/${initialValues.category}/products` (else [] passed as url!) filter multiple.
  - Breadcrumb back="/themes" (copy-paste).
- sliders/index.vue (121)
  - L85 GET `slider` params {page: route.query.page||1}. res.data.data, res.data.meta; err status 404/500.
  - Permission checks: `checkPermission('sliders', 'store')` x2 (base-filter :canStore L7, empty-state add button L44).
  - SliderCard per item url="slider" (action-menu DELETE `slider/${id}`), activate=`slider/${item.id}/toggle-active-item`. SliderCard itself: checkPermission('sliders','update') (edit, switch disabled) and checkPermission('sliders','destroy') (remove); reads item.name (flat), item.image (flat URL), item.is_active, item.type, item.ordering, item.created_at.
  - COMMENTED: archive link /scope-settings/cities/all-trashes.
#### structure (backend "organizational-structure")
- structure/Home.vue: router-view.
- structure/Form.vue (217) — org-chart node.
  - L169 GET `organizational-structure/${route.params.id}` -> res.data.data: `.ar?.name`, `.en?.name`, `.parent?.id`, `.image?.media`, `.id`.
  - L153 POST `organizational-structure` or POST `organizational-structure/${route.params.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `parent_id` (only if truthy), `image` (only if values.image truthy — base-file modalName="org_structures" modalType="image"). Success toast res.data.message, push /structure. Err e.response.data.message.
  - base-select parent url="list/organizational_structure" (UNDERSCORE, under `list/` prefix) multiple=false.
  - Many unused initialValues (nameUr, structureImage, shortDesc*, author, date, sections...). Image validation COMMENTED.
- structure/index.vue (110)
  - L73 GET `organizational-structure` params {page: route.query.page||1, keyword: route.query.keyword||""}. res.data.data, res.data.meta; err status 404/500.
  - StructureCard per item url="organizational-structure" (action-menu DELETE `organizational-structure/${id}`); no activate prop passed (card has global-switcher with :url=activate undefined -> toggle would call undefined URL if shown). Card reads item[locale]?.name, item.image?.media, item.is_active, item.id.
#### sub-categories (backend "category" with parent)
- sub-categories/Home.vue: router-view.
- sub-categories/Form.vue (96) — wrapper; route params `id` (parent category id) and `sub_id` (edited sub-category id). Named routes used: 'sub-categories', 'add-sub-category', 'edit-sub-category'.
  - L65 GET `category/${route.params.sub_id}` (only if sub_id) -> res.data.data: `.ar.label`, `.en.label` (NOTE `label`, not `name`), `.en.desc`, `.ar.desc`, `.en.slug`, `.ar.slug`, `.image` (flat URL string preview), `.ordering`, `.is_active`, `.have_color`, `.have_size`, `.provider_add_product`, `.parent?.id` (-> {[id]: true} tree-select map; parent truthy => type "as_sub" else "as_main").
- sub-categories/steps/CategoryDetails.vue (271)
  - L242 POST `category` or POST `category/${route.params.sub_id}` + `_method=PUT`. FormData: `is_active` (1|0), `ar[name]`, `en[name]`, `ar[slug]`, `en[slug]`, `ar[desc]`, `en[desc]`; if type !== "as_sub": `have_color` (1|0), `have_size` (1|0), `provider_add_product` (1|0); else (as_sub) `parent_id` = Object.keys(values.category) — an ARRAY appended to FormData => stringified (e.g. "12"; multiple keys would become "12,13"); `ordering` (if truthy); `image` (if values.categoryImage; base-file :returnFile=true => raw File). Success toast res.data.message, router.push({name:'sub-categories', params:{id: route.params.id}}). Err toast e.response.data.message.
  - base-tree-select url="category_tree" selectionMode="single" (as_sub only).
  - Mismatch: reads `{locale}.label` on GET but sends `{locale}[name]`.
- sub-categories/index.vue (241)
  - L160 GET `category` params {category_id: route.params.id, keyword: route.query.keyword||"", page: +route.query.page||1}. res.data.data, res.data.meta (remove() does paginator.total-- ). err.response.status 404/500.
  - Category card (@/components/cards/Categories/Category.vue) per item: :sub=true url="category" (action-menu DELETE `category/${id}`), activate=`categories/${item.id}/toggle-active-item` (PLURAL "categories" vs resource "category"). Card also has global-switcher url `categories/${item.id}/toggle-latest-category` (item.is_latest) and permission checks checkPermission('categories','update'|'destroy'). Card reads item.label, item.image (flat URL), item.desc, item.facility_type?.name, item.parent?.label, item.count_of_children, item.ordering, item.count_of_products, item.is_active, item.created_at, item.is_latest.
  - Import modal (openModal never set true in live code — exportItme() never called; trigger button COMMENTED) => DEAD: L215 POST `import_sub_category` FormData {subCategory_file: File (base-file return-file)}; toast res.data.message / e.response.data.message.
  - COMMENTED: export links `axios.defaults.baseURL + 'export_sub_category?lang=' + locale`, `'export_sample_sub_category_data?lang=' + locale` (absolute href built from baseURL, opened in new tab => no auth header!), archive link /menu-setup/sub-categories/archived.
- sub-categories/Show.vue (50) — DEAD/BROKEN: imports ./show/Details.vue, ./show/Owner.vue, ./show/Subscription.vue that do not exist. No HTTP.
#### themes (backend "story_themes")
- themes/Home.vue: router-view.
- themes/Form.vue (179)
  - L157 GET `story_themes/${route.params.id}` -> res.data.data: `.ar.name`, `.en.name`, `.urd.name`, `.image` (flat URL string), `.id`.
  - L122 POST `story_themes` or POST `story_themes/${values.id}` + `_method=PUT`. FormData: `ar[name]`, `en[name]`, `urd[name]`, `image` (if values.themeImage truthy; base-file modalName="story_themes" modalType="image" name="themeImage"). Success toast res.data.message, push /themes. Err e.response.data.message.
- themes/index.vue (119)
  - L83 GET `story_themes` params {page: route.query.page||1}. res.data.data, res.data.meta; err 404/500.
  - ThemeCard url="story_themes" (action-menu DELETE `story_themes/${id}`), activate=`story_themes/${item.id}/toggle-active-item`. Card reads item.name (flat), item.image (flat URL), item.id, item.is_active, item.created_at.
#### un-goals (backend "united-nations-goals")
- un-goals/Home.vue: router-view.
- un-goals/Form.vue (220)
  - L171 GET `united-nations-goals/${route.params.id}` -> res.data.data: `.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image?.media`, `.background` (color string, e.g. "#RRGGBB"), `.id`.
  - L155 POST `united-nations-goals` or POST `united-nations-goals/${route.params.id}` + `_method=PUT`. FormData: `image` (if initialValues.image truthy; base-file modalName="goals" modalType="image"), `ar[title]`, `en[title]`, `background` (from base-input-color), `ar[desc]`, `en[desc]`. Success toast res.data.message, push /un-goals. Err e.response.data.message.
- un-goals/index.vue (140)
  - L117 GET `united-nations-goals` params {keyword: route.query.keyword||"", page: route.query.page||1}. res.data.data, res.data.meta.
  - Columns: `${locale}.title`, `background` (rendered as CSS backgroundColor), actions. Slot `item.en.title` (only fires when locale=en): item[locale].title, item.image?.media, item[locale].desc.
  - actions: edit /un-goals/form/:id; Deleter url `united-nations-goals/${item.id}` method DELETE.
#### zones
- zones/Home.vue (10): `<router-view :store-data="storeData" />` with optional prop storeData.
- zones/Form.vue (256) — delivery zone with polygon.
  - L236 GET `zones/${route.params.id}` -> res.data.data: `.is_active`, `.ar.name`, `.en.name`, `.urd.name`, `.city.id`, `.district.id`, `.location` (address text), `.lat`, `.lng` (numeric strings OK; coerced with unary +), `.area.coordinates[0]` — GeoJSON Polygon: array of [lng, lat] pairs (mapped to {lat: coord[1], lng: coord[0]}). NOTE `.postal_code` is NOT read back on edit (postalCode required => user must retype) .
  - L200 POST `zones` or POST `zones/${route.params.id}` + `_method=PUT`. FormData: `lng`, `lat` (marker location), `location` (address/desc text), `ar[name]`, `en[name]`, `urd[name]`, `postal_code`, `city_id`, `district_id`, `is_active` (1|0), `area[i][lat]`, `area[i][lng]` for each drawn vertex i=0..n-1, PLUS a closing vertex `area[n][lat]`/`area[n][lng]` = first vertex (polygon closed client-side). Success toast res.data.message, push /zones. Err toast e.response.data.message.
  - base-select city url="cities-without-paginated"; district url=`districts-without-paginated?city_id=${values.city}` (query string embedded in url prop).
  - Map component (@/components/Map.vue) canDraw: emits setPath(coordinates [{lat,lng}]) and set-location({lat,lng,address}).
  - Cancel link -> `/store-setup/${$route.params.id}/delivery-areas` (copy-paste from store delivery areas).
- zones/index.vue (151)
  - L94 GET `zones` params {city_id: route.query.city_id||"", district_id: route.query.district_id||"", page: +route.query.page||1}. res.data.data, res.data.meta (remove() does meta.total--).
  - base-filter name="zones" keyword=false inputs: select `city_id` url="cities-without-paginated", select `district_id` url="districts-without-paginated" (base-filter fetches these).
  - ZonesCard url="zones" (action-menu DELETE `zones/${id}`). ZonesCard has HARDCODED global-switcher url `features/${item.id}/toggle-active-item` (BUG: toggles a FEATURE with the zone id, not the zone). Card reads item.is_active, item.name (flat), item.city?.name, item.district?.name, item.postal_code.
- zones/Trashes.vue (160) — NOT ROUTED (no router entry). Leftover from store "delivery areas":
  - L94 GET `delivery_area/trashed` params {page, keyword}. res.data.data, res.data.meta. DeliveryAreasCard :trashed=true url="delivery_area". Edit pushes /brand-settings/loyalty-program/form/:id (nonsense). storeData[locale].name in breadcrumbs.

#### D. Realtime / push / i18n / storage
- No pusher, socket.io, firebase, Echo, websockets, setInterval polling, localStorage, sessionStorage or cookies in any of the 72 files. Verified by grep.
- Locale use: Vuetify header keys are built as `${locale.value}.name` / `.title` (members, permission-categories, permission-labels, permissions, un-goals, services). They are evaluated ONCE at setup, so list responses must carry nested `ar`/`en` objects. Arabic-only static Arabic strings appear in the permissions route catalog.
- Urdu locale key `urd` is used by rating-questions, shipping, themes and zones (`urd[name]` / `urd[title]` sent; `.urd.name` read).
- Translated values that are really backend enums: `$t(`STATUS.${item.status}`)` (joins: pending/accepted/refused) and `t(`rate.${item.type}`)` (rating-questions: provider/website). The backend must keep those enum strings.
- Dates are shown raw: `created_at`, `created_time` (notifications/Show) are displayed as pre-formatted strings. `read_at` is parsed with `new Date()` and needs a JS-parseable format. No moment usage in scope.

#### E. Oddities / breakage risks
1. **Resource-name mismatches** (the FE calls these, so the backend must serve them as-is):
   - services: CRUD on `goals-and-service`, but delete and toggle go to `services/{id}` and `services/{id}/toggle-active-item`.
   - sizes: `size` resource, but activate is `sizes/{id}/toggle-active-item` (hidden because show-acivate=false).
   - sub-categories: `category` resource, but toggles are `categories/{id}/toggle-active-item` and `categories/{id}/toggle-latest-category`.
   - ZonesCard toggles `features/{zoneId}/toggle-active-item` (bug: it hits the features resource).
   - structure: `organizational-structure` (hyphen), while the select uses `list/organizational_structure` (underscore, `list/` prefix).
2. **Read/write key mismatches**:
   - rating-questions GET reads `ar/en/urd.name`, POST sends `[title]`, and the list reads flat `title`.
   - sub-category GET reads `ar/en.label`, POST sends `[name]`, and the card reads flat `label`.
   - role GET uses key `permission` (singular) while POST sends `permission_ids[]`.
3. **Image shape inconsistency**: `image.media` (governance, home, services, structure, un-goals, ServicesCard, StructureCard) vs flat `image` URL (shipping, themes, sub-category, cards for slider/theme/shipping/category) vs `images.ar`/`images.en` (slider show). shipping POST uses nested key `image[media]`.
4. **Governance file re-post**: `initialValues.file` is seeded from GET `file.media` (a URL string), so re-saving without picking a new PDF posts the URL string as `file`.
5. **home/points** always sends `data[0..2][image]`, even "" when unchanged. Its image validation references `initialValues.preview` (undefined) instead of preview1..3.
6. **permissions/Form**: duplicate catalog ids → duplicate FormData keys; `_method` sent twice on edit; stray backtick in `"cashout-requests/*/accept/.POST`"`; the terms-delete entry points at `about/*/.DELETE`; preselect depends on `permission_category` being a localized name string; template uses an undefined `titleEn`; console.log left in.
7. **permissions/index**: deleting an inner permission splices the OUTER list at the inner index (UI bug, but the API call is correct).
8. **Pagination not forwarded**: members/index and services/index send no `page`. permission-categories, permission-labels, permissions and roles send no params at all, but still render base-pagination from `meta`. reports ignores the date filter (it only goes into route.query.date).
9. **reports**: StaticsCard shows `data.count`, which reports never sets, so the 8 KPI cards always show 0 regardless of the response. Bar charts consume `total_sales_count[]` / `total_sales_values[]` items with `title|name|time` and `avg|rate_avg|values`.
10. **Dead code with endpoints**: joins/index slots `action`/`actions`/`is_ban`/`is_admin_active_user`/`full_name`/`company`/`account_verification` never render, because their headers are commented or missing. So `change-user-status/{id}` (2 calls), `joins/{id}` DELETE and the `joins/{id}/toggle-*` switchers are unreachable. Also dead: the `import_sub_category` modal (never opened); the members/index slots `name`/`email`/`phone_complete_form`/`is_member_active_user`; notifications/index slots `start_at`/`end_at`/`amount_value`.
11. **Unrouted / broken files**: joins/Form.vue (actually a USERS form posting `users`), zones/Trashes.vue (`delivery_area/trashed`), rating-questions/Show.vue and sub-categories/Show.vue (import non-existent `./show/*.vue`), and Row.vue duplicates in permission-categories/, permission-labels/, permissions/ (byte-identical to roles/Row.vue, never imported).
12. **Copy-paste UI links**: breadcrumbs back="/themes" in notifications/Form and sliders/Form; the cancel link in rating-questions goes to /cancel-reasons; zones cancel goes to /store-setup/{id}/delivery-areas; the regulations breadcrumb path is "/regulations/disclosure".
13. **Undefined template refs**: notifications/index uses `breads` (defined as breadItems), `dataFilterd` and `locale`. notifications/Show uses `locale`. services/index uses `errResponse`. These cause no API impact.
14. **sliders edit**: `products` is loaded as an array of ids, but submit sends `el.id`. Unless base-select re-hydrates objects, this sends `product_ids[i]=undefined`. On create, `ordering` etc. are sent as raw strings.
15. **sub-category `parent_id`**: an array (`Object.keys(...)`) is appended to FormData, so it is stringified ("12").
16. **zones**: polygon read back as GeoJSON `area.coordinates[0]` with `[lng, lat]` order; sent as `area[i][lat]`/`area[i][lng]` with a duplicated closing vertex. `postal_code` is not read back on edit.
17. **COMMENTED calls/links**: MultiArchive `delete_ids` model `order_notifications`; global-switcher model `order_notifications`; export hrefs `axios.defaults.baseURL + 'export_sub_category?lang='` / `'export_sample_sub_category_data?lang='` (no auth header when opened); base-select `type-names`; routes /menu-setup/order-notifications/archived, /menu-setup/sub-categories/archived, /scope-settings/cities/all-trashes.
18. **Same endpoint, two meanings**: `GET notifications` here lists admin-sent notifications (with `sender_data`), while the Pinia app store also GETs `notifications` for the bell. The response shape must satisfy both.

## Appendix H — source: `H-locales-styles.md`

### H: locales + styles notes (Ewan-Vue-Admin)

#### Files read (wc -l)
Method note: files were parsed/flattened programmatically (node) plus targeted dumps of the contract-relevant sections (STATUS, ORDER, order_type, ERRORS, sidebar, enum-like LABELS/BUTTONS, top-level flat keys), not every line eyeballed. Styles grepped for contract-relevant content and `.status` block read.
  1316 src/locales/ar.json
  1639 src/locales/ar1.json
  1368 src/locales/en.json
  1660 src/locales/en1.json
  1821 src/locales/urd.json
    21 src/styles/colors.scss
   314 src/styles/global-classes.scss
   690 src/styles/main.scss
    10 src/styles/settings.scss
    37 src/styles/components/_data-table.scss
     0 src/styles/components/_inputs.scss
     2 src/styles/components/index.scss
    10 src/styles/abstracts/_variables.scss
     8 src/styles/css/all.min.css
     1 src/styles/css/index.css
  8897 total

Binary assets in src/styles (count only): 19 ttf, 4 woff, 8 woff2 (+2 css, 8 scss). Dirs: fonts/, fonts/din, fonts/switzer, webfonts (FontAwesome fa-brands/regular/solid/v4compat ttf+woff2), css, abstracts, components.

#### Which locale files are loaded
- Only src/plugins/i18n.ts imports locales: `en.json`, `ar.json`. vue-i18n createI18n legacy:false, locale = cookie `SAAS_DASHBOARD_LANG` || "en", fallback same cookie || "en".
- grep "locales" across src: no other importer. ar1.json, en1.json, urd.json are DEAD (not imported). They are a different product (restaurant POS "MEA": tables, KOT, dine_in, loyalty, brand/store setup) copied from another project; urd.json = Urdu. The "urd" tokens elsewhere in src are API fields (`urd[name]`, `result.urd.name`) = backend multilingual payloads with locales en/ar/urd (see forms: frmData.append("urd[name]")).
- Language labels in locale: `locale: {ar:"EN", en:"AR"}` (toggle shows other lang), `inArabic/inEnglish/inUrd`.

#### Flattened key counts / top-level namespaces
Total leaf keys: ar 1245, en 1291, ar1 1553, en1 1579, urd 1783.
Namespaces (en/ar): sidebar 165/147, locale 2, NAV 1 (home), TITLES 66/65, LABELS 597/597, TEXT 16, rate 2/3, STATUS 45/43, ERRORS 63/57, BUTTONS 160/154, ORDER 20, order_type 3, plus ~100 loose top-level flat keys (messages, days, order-state words, delivery/channel types).
(en1/ar1/urd additionally have lower-case `titles`, `labels`; TITLES ~340-363, LABELS 827-990 - POS app.)

#### Enum-like / backend-value keys (en.json, verbatim)
### STATUS (keys = backend string values the UI maps; key -> English)
Verified, undefined(Unknown), Uncompleted, unCompleted, client_cancel (Client Cancelled), admin_cancel (Wholesaler Cancelled), Rejected Stories, provider_reject (Provider Rejected), provider_cancel (Provider Cancelled), active_stories, finished, returned, delivered, admin_processing (In Progress), preparing, in_the_way, exit_from_the_store, refused, rejected, activated_stories, expired_stories, expired_vouchers, activated_coupons, admin_in_progress, admin_shipping (Shipping), admin_delivered (Shipped), unpaid, pending, cancelled, canceled, admin_rejected, admin_accept (Accepted), accepted, running, completed, expired, paid, success, faild (sic), All, uploadCanceled, available/Available, unavailable/Unavailable.
- ar lacks: Verified, undefined, "Rejected Stories"; ar has extra "Exit From The Store" key (en uses exit_from_the_store).
- Backend semantic: order lifecycle values admin_* (admin_in_progress, admin_processing, admin_shipping, admin_delivered, admin_accept, admin_rejected, admin_cancel), client_cancel, provider_reject, provider_cancel; payment: paid/unpaid; story/coupon/voucher: active_stories, activated_stories, expired_stories, expired_vouchers, activated_coupons; also "pending".
- CSS `.status` classes in src/styles/global-classes.scss: .expired, .cancelled (error color); .active, .success, .paid, .new (success color) -> UI assumes status strings expired/cancelled/active/success/paid/new.
### order_type
order = "Supply and demand", deal = "Deal", story = "Story"  (ar has 3 keys too)
### rate
provider = "Wholesalers", website = "Website" (ar also has `app`)
### ORDER (invoice fields)
Delivery Fee, Tax, Subtotal, Discount, Total Items, Total Amount, Tips amount, Tax (VAT), Tip, AppPercentage, AppPrice, maxCharge, Sub total, Delivery, PriceAfterDiscount, PriceBeforeDiscount, VATPercentage, VAT, Total, Total Paid
### TEXT
Estimated time of arrival, order date and time, deal date and time, Deal Number, Trial price, Offer(s) offered, low chance, Number of products, Trial price of products, Total order, Show Location (supply-and-demand / deals flows: offers on products, trial price).
### Loose top-level flat keys (state/channel words)
pending, placed, customer_cancel, employee_cancel, progress, in_progress, collected, ready_to_finish, ready, finished, completed, pick_up, in_the_way (POS leftovers); channels: dine_in, walk_in, take_away, take_away_orders, delivery, call_center, online, car_shop, carhop, aggregators/aggregator, talabat, deliveroo, noon, app, website, pos; item types combo/scale/regular; discount types value/percentage; one_month/two_month/three_month; Active/Expired; SAR; days sat..fri & Saturday..Friday.
### LABELS enum-like (snake_case)
Social: facebook, twitter, instagram, youtube, snapchat, whatsapp, pinterest, tik_tok. gender: male, female. Payment: cash, card, visa_master, wallet, deposit, withdrawal(s), balance_before, balance_after, transaction_id, transfer_balance, transactions. Users/roles: admin(s), provider(s), retailer, wholesalers/wholesaler, wholesale_users, member, userType, permission(s), is_control_permissions, is_side_show, permissionLabel(s), permissionCategory(ies), permissionRoute. Banks: bank_name, branch, account_number, iban. Coupons: coupon_price, discount_value, discount_percentage, max_discount, max_discount_value, max_used_for_user, max_used_num, used_num. Geography: continent (africa, asia, europe, south_america, north_america, australia), country/countries/city/cities/zone/zones/area/district(s), phone_code, phone_limit, national_id_limit, flag, coords, nationality. Entity fields: id_card_number, id_card_resource, residence_place, annual_subscription_amount, min_provider_wallet, minimum_stock_notification, has_color, has_size, hexa, parent, with_category, is_read (notifications: sender, title, body, is_read), is_open, banned/ban/activation, active/inactive/activated/inactivated, open/closed, paid/not_paid, created_at, create_time, from_date, to_date, total_sales_values, total_sales_count, joining_requests, deals, revenues, too_many_request, access_exceed. Stats: views, like, inquiry, purchase (product interaction types).
### sidebar (permission/control names)
sidebar.<Module>.{title,user,show,add,edit,delete} per module - i.e. permission names show/add/edit/delete per resource. Modules: Users, Products, Districts, Admins, Transactions, Withdrawals, Charge, Joins, Contacts, Categories, subCategory, UNGoals, Members, Colors, Providers, Sizes, Services, Countries, Blogs, Features, Events, About, "Privacy Policy", Structure, TermsAndConditions, Cities. Plus simple: countries, dashboard, brandSettings, storeSetup, menuSetup, settings, reports, Loyalty, crm. (ar lacks Withdrawals, Charge, Features modules.)
### BUTTONS enum-like
verify, permissions, finish(ed), collect, ready_to_collect, cancelled, cancel_order, modify_order, add_items, approval, reject, acceptable, rejected, archived, appoinmentapproval, monthly, weekly, daily, ar, en, resend, restore, archive, "Login as company".
### Error code strings
ERRORS.permission message: "You do not have permission to access this resource" (TITLES/LABELS), "too_many_request"/"access_exceed" = 429 handling text.

#### Validation / error message keys (ERRORS, client-side validation; interpolations {name},{value})
mustBeInteger, minOrderMustBeMoreThan({value}), smallThan({value}), shortPassword, deliveryArea, streetNumber, price, alternativePhoneCode/Number, customerName, phoneLength({value}), alternativePhoneLength, verificationCode, brandImage, between 1 and 100, between 0 and 100, points, isRequired({name}), moreThan0({name}), lessThanOrEqual10, moreThan3 (min 3 chars), name, slug, notEqualPasswords, oPassword (old password), newPassword, cNewPassword, confirmPassword, confirmNewPassword, brandLogo, phoneCode, banReason, ordering, packageFeatures, nameOfPackage, yearlyPrice, monthlyPrice, brandTypeName, featureName, password, ownerName, emailAddress, validEmailAddress, companyLogo, companyName, brandName, brandType, country, phoneNumber, timeZone, categoryNameRequired, cityRequired, availableDaysRequired, dateRequired, slugRequired, urlRequired, ProductVerifiedSuccessfully/ProductRejectedSuccessfully/ErrorOccurredDuringVerification, "At least one payment must be checked", phoneNumberSystem. Backend validation messages are NOT in locale (server messages displayed directly, presumably).

#### ar vs en key diffs (loaded files)
- en not in ar (53): sidebar.Withdrawals.*, sidebar.Charge.*, sidebar.Features.* (18), TITLES.pleaseEnterYourEmailAddressBelowToRecoveryYourPassword, LABELS."reject product", LABELS.enterReason, STATUS.Verified, STATUS.undefined, STATUS."Rejected Stories", ERRORS.{phoneNumberSystem,categoryNameRequired,cityRequired,availableDaysRequired,dateRequired,slugRequired,urlRequired}, BUTTONS.{completed,"View Bill",add_items,"Add Choice","Login as company",subscriptionDetails,show}, flat keys "Your queue number","Tel No","TOTAL DUE",Sub,INVOICE,"Payment Method We Accept",offline,"Paid successfully","Successful payment ...","Confirm Payment","Are you sure you want to Pay now",car_shop,phone,tues,Tues.
- ar not in en (7): LABELS.unique_identifier, LABELS.transaction_type, rate.app, STATUS."Exit From The Store", ERRORS."Phone Number System", BUTTONS.notAllow, phoneNumber.
- Note ar LABELS has `unique_identifier`, `transaction_type` (backend transaction fields) missing in en.
- Dead files: en1 vs ar1 differ by 67/41 keys; urd has 206 keys not in en1 (admin/deals/stories - actually urd carries the same marketplace vocabulary: Banks, stories, deals, retailers, products awaiting confirmation) - urd.json is closer to the live app domain than en1/ar1. Not loaded anyway.

#### Domain implied (from live en/ar): wholesale marketplace admin ("Wholesalers/Providers/Retailers"), supply-and-demand orders, deals/offers, stories, coupons/vouchers, banks, wallets/transactions/withdrawals/charge, subscriptions/packages (monthlyPrice/yearlyPrice), countries/cities/zones, categories/brands/colors/sizes, blogs/events/about/privacy/terms, contacts, notifications.

#### Styles (contract relevance)
- No API-relevant content. Tokens: colors.scss CSS vars (main #335099, success #06D6A0, error #FF445B), settings.scss all commented, abstracts/_variables.scss 10 lines, components/_data-table.scss 37 lines, _inputs.scss empty, css/all.min.css (FontAwesome), main.scss 690, global-classes.scss 314 (tailwind @apply).
- Only contract hint: `.status.{expired,cancelled,active,success,paid,new}` classes.
- Fonts: Montserrat-Arabic (Light/Regular/Medium/SemiBold/Bold/ExtraLight ttf), Switzer (woff/woff2 x4 weights, in fonts/switzer), NeoSansArabic (+Bold) ttf (class font-neo-sans), DIN family (fonts/din: black/bold/heavy/light/medium/regular ttf), Aclonica-Regular, FontAwesome webfonts. Totals: 19 ttf, 4 woff, 8 woff2.

#### Full-read addendum
Read in full, line by line (cat output): src/styles/main.scss (690), src/styles/global-classes.scss (314), src/styles/colors.scss (21), settings.scss (10), abstracts/_variables.scss (10), components/index.scss (2), components/_data-table.scss (37), components/_inputs.scss (0, empty), css/index.css (1), css/all.min.css (minified FontAwesome 6.4.2; header + start read, content is vendor icon CSS). src/locales/en.json (1368, all lines) and src/locales/ar.json (1316, all lines; in the sidebar block lines with show/add/edit/delete/user sub-keys were filtered from display, only title lines seen - those are label strings, no contract).
Not read line by line (dead, not imported): ar1.json (1639), en1.json (1660), urd.json (1821) - key-level coverage only (flatten, namespace counts, diffs, STATUS/sidebar/ORDER dumps).
Findings from the full read (no new backend contract beyond the sections above):
- Interpolation placeholders: `{name}` (Edit/new/Details/searchFor/Name/image/Enter/add/allTrashes/mustBeInteger/isRequired/moreThan0/lessThanOrEqual10/moreThan3/No ... found/selectedQtymoreOrequal) and `{value}` (Only pieces left, minOrderMustBeMoreThan, smallThan, shortPassword[ar only], phoneLength, alternativePhoneLength, Tax (VAT {value}), totalAmountMustEqual, "You have scheduled the order in"). `phoneLength`/`alternativePhoneLength` {value} = per-country phone digit count (matches LABELS phone_limit/national_id_limit country fields). No `{count}` anywhere. Vue-i18n pluralisation (`|`) not used.
- Template literals (dead POS text but present in loaded en/ar): `%customer_name%, %customer_email%, %customer_phone%, %brand_name%, %loyalty_points%, %last_order_no%` in key "loyalty notification template desc" - server-side template tokens from the POS product; likely irrelevant to Ewan.
- No URLs, no API paths, no emails in either file. `$vuetify.pagination.ariaLabel.*` keys are self-valued placeholders (missing Vuetify locale).
- Field names visible as label keys (backend model attributes, snake_case): id_card_number, id_card_resource, residence_place, annual_subscription_amount, created_at, is_side_show, is_control_permissions, permissionRoute, min_provider_wallet, minimum_stock_notification, has_color, has_size, with_category, max_used_for_user, max_used_num, used_num, discount_value/percentage, max_discount(_value), coupon_price, balance_before/after, transaction_id, transaction_type (ar only), unique_identifier (ar only), create_time, from_date/to_date, is_read, is_open, phone_code, phone_limit, national_id_limit, area_name, orders_count, products_count, total_returned_price, location_instruction/description, total_items/customers/orders, net_sales, total_sales_values/count, joining_requests.
- Value-semantic details: Verification product statuses labelled Verifyproducts/Pendingproducts/Rejectedproducts; ticket states Opened/Closed; Admin Status/Product Status/Paid Status/orderStatus fields; paid vs unPaid/not_paid; order_type order="Supply and demand" (ar "عرض وطلب"), deal, story; rate: provider/website/app (ar). Coupon-related: "Generate auto coupon". Shipping fields: Shipping type/company/options/Date/Time, shippingAvailable, shippingPrice, shippingOn, vatPercentage, vatPrice, AppPercentage, AppPrice (app commission on orders).
- ar-only text quirk: ERRORS.shortPassword in ar interpolates {value} (en has no {value}); en `Tax (VAT {value})` is not translated in ar.
- Styles: nothing contract-bearing beyond `.status.{expired,cancelled,active,success,paid,new}`; RTL handled by `body[dir=rtl]` / `.v-locale--is-rtl` (fonts DIN/NeoSans); LTR date picker forced (`.dp__overlay_row`); Quill editor, PrimeVue (p-*), Vuetify (v-*), Element (el-*) class overrides, google places `.pac-container` (Google Maps autocomplete used).

---

# Appendix Z — Files read (every file, line count via `wc -l`, live/dead per §1.5 reachability)

| File | Lines | Reachable from main.ts |
|---|---|---|
| index.html | 16 | config |
| vite.config.ts | 62 | config |
| package.json | 71 | config |
| tsconfig.json | 37 | config |
| tsconfig.node.json | 11 | config |
| tailwind.config.js | 94 | config |
| postcss.config.js | 8 | config |
| vercel.json | 14 | config |
| auto-imports.d.ts | 9 | config |
| components.d.ts | 94 | config |
| json-typings.d.ts | 3 | config |
| .env | 9 | config |
| README.md | 57 | config |
| .eslintrc.js | 14 | config |
| .editorconfig | 5 | config |
| .browserslistrc | 4 | config |
| .gitignore | 22 | config |
| .vscode/launch.json | 20 | config |
| public/static/sidebar.json | 59 | config |
| public/static/routers/hr-dash.json | 85 | config |
| src/App.vue | 22 | live |
| src/components/CartImagesSwiper.vue | 47 | live |
| src/components/GlobalError.vue | 17 | live |
| src/components/ImagesSwiper.vue | 60 | live |
| src/components/InputIcon.vue | 23 | live |
| src/components/Loader.vue | 94 | live |
| src/components/Map.vue | 185 | live |
| src/components/Map1.vue | 161 | live |
| src/components/SectionLoader.vue | 20 | live |
| src/components/SectionTitle.vue | 33 | live |
| src/components/SvgIcon.vue | 27 | live |
| src/components/cards/BaseCard.vue | 11 | live |
| src/components/cards/BaseCard1.vue | 32 | live |
| src/components/cards/BlogCard.vue | 84 | live |
| src/components/cards/CancelDetailsCard.vue | 93 | live |
| src/components/cards/Categories/Category.vue | 123 | live |
| src/components/cards/CategoryCard.vue | 116 | live |
| src/components/cards/ColorsCard.vue | 87 | live |
| src/components/cards/DetailsCard.vue | 92 | live |
| src/components/cards/EventCard.vue | 84 | live |
| src/components/cards/Faq.vue | 77 | DEAD |
| src/components/cards/FeaturesCard.vue | 141 | live |
| src/components/cards/NotificationsCard.vue | 76 | live |
| src/components/cards/ServicesCard.vue | 84 | live |
| src/components/cards/SettingCard.vue | 28 | DEAD |
| src/components/cards/ShippingCard.vue | 48 | live |
| src/components/cards/SliderCard.vue | 74 | live |
| src/components/cards/SmallDetailsCard.vue | 59 | live |
| src/components/cards/StateCard.vue | 29 | live |
| src/components/cards/StaticsCard.vue | 49 | live |
| src/components/cards/StoryCard.vue | 51 | DEAD |
| src/components/cards/StructureCard.vue | 89 | live |
| src/components/cards/TermsCard.vue | 46 | live |
| src/components/cards/ThemeCard.vue | 55 | live |
| src/components/cards/brands/BrandCard.vue | 72 | live |
| src/components/cards/items.vue | 36 | DEAD |
| src/components/cards/zones/ZonesCard.vue | 104 | live |
| src/components/charts/Bar.vue | 137 | live |
| src/components/charts/Doughnut.vue | 85 | live |
| src/components/charts/Line.vue | 80 | live |
| src/components/charts/OrderRate.vue | 85 | DEAD |
| src/components/core/BaseForm.vue | 17 | live |
| src/components/customers/FeedbackCard.vue | 52 | DEAD |
| src/components/customers/MostOrdered.vue | 25 | DEAD |
| src/components/customers/ReviewCard.vue | 48 | DEAD |
| src/components/deals/DealsCard.vue | 192 | live |
| src/components/deals/DealsDetails.vue | 181 | live |
| src/components/deals/DealsOffers.vue | 33 | live |
| src/components/deals/DealsOffersCard.vue | 76 | live |
| src/components/deals/DealsProductCard.vue | 101 | DEAD |
| src/components/deals/DealsProducts.vue | 73 | live |
| src/components/email/CreateMessage.vue | 82 | DEAD |
| src/components/email/EmailCard.vue | 100 | DEAD |
| src/components/filters/BaseDate.vue | 127 | live |
| src/components/filters/BaseFilter.vue | 242 | live |
| src/components/filters/BaseSelect.vue | 150 | live |
| src/components/filters/BaseSideFilter.vue | 278 | live |
| src/components/global/AddNew.vue | 51 | live |
| src/components/global/BasePagination.vue | 130 | live |
| src/components/global/BreadCrumbs.vue | 80 | live |
| src/components/global/ConfirmModal.vue | 53 | live |
| src/components/global/Deleter.vue | 140 | live |
| src/components/global/Modal.vue | 81 | live |
| src/components/global/MultiArchive.vue | 98 | live |
| src/components/global/MultiSelect.vue | 49 | live |
| src/components/global/NormalDelete.vue | 63 | DEAD |
| src/components/global/NotificationModal.vue | 40 | live |
| src/components/global/Restore.vue | 72 | live |
| src/components/global/SuccessModal.vue | 18 | DEAD |
| src/components/home/MostProducts.vue | 115 | DEAD |
| src/components/home/Orders.vue | 20 | DEAD |
| src/components/home/Products.vue | 135 | live |
| src/components/home/Stories.vue | 146 | live |
| src/components/icons/Check1.vue | 7 | live |
| src/components/inputs/AvailabilitySelect.vue | 183 | live |
| src/components/inputs/BaseButton.vue | 54 | live |
| src/components/inputs/BaseCheckbox.vue | 265 | live |
| src/components/inputs/BaseChoices.vue | 99 | live |
| src/components/inputs/BaseDate.vue | 167 | live |
| src/components/inputs/BaseEditor.vue | 62 | live |
| src/components/inputs/BaseFile.vue | 294 | live |
| src/components/inputs/BaseFileMulti.vue | 317 | live |
| src/components/inputs/BaseInput.vue | 117 | live |
| src/components/inputs/BaseInputColor.vue | 89 | live |
| src/components/inputs/BasePassword.vue | 87 | live |
| src/components/inputs/BasePhone.vue | 178 | live |
| src/components/inputs/BaseQuantity.vue | 96 | live |
| src/components/inputs/BaseSelect copy.vue | 44 | DEAD |
| src/components/inputs/BaseSelect.vue | 323 | live |
| src/components/inputs/BaseTreeSelect.vue | 211 | live |
| src/components/inputs/GlobalSwitcher.vue | 136 | live |
| src/components/inputs/NoramlSelect.vue | 80 | live |
| src/components/inputs/Quill.vue | 177 | live |
| src/components/inputs/Select.vue | 159 | live |
| src/components/inputs/SelectDateTime.vue | 226 | live |
| src/components/inputs/SelectItems.vue | 4 | DEAD |
| src/components/inputs/Switcher.vue | 116 | live |
| src/components/marketing-reports/card.vue | 25 | DEAD |
| src/components/menus/ActionMenu.vue | 170 | live |
| src/components/menus/Menu.vue | 86 | DEAD |
| src/components/menus/NotificationMenu.vue | 128 | live |
| src/components/menus/SideMenu.vue | 104 | DEAD |
| src/components/messages/MessageCard.vue | 53 | DEAD |
| src/components/notifications/NotificationCard.vue | 81 | DEAD |
| src/components/order/OrderTable.vue | 296 | DEAD |
| src/components/order/Recept.vue | 331 | live |
| src/components/packages/PackageCard.vue | 94 | DEAD |
| src/components/products/ProductsList.vue | 340 | live |
| src/components/reports/HourlySalesReport.vue | 53 | DEAD |
| src/components/reports/Items.vue | 52 | DEAD |
| src/components/reports/OrdersByStore.vue | 22 | DEAD |
| src/components/reports/SalesStats.vue | 11 | DEAD |
| src/components/reports/SalesStore.vue | 22 | DEAD |
| src/components/reports/TopGrossingItems.vue | 35 | DEAD |
| src/components/skelton/FormSkelton.vue | 48 | live |
| src/components/store-setup/Popup.vue | 24 | DEAD |
| src/layouts/auth/Auth.vue | 37 | live |
| src/layouts/auth/Navbar.vue | 45 | live |
| src/layouts/default/Default.vue | 85 | live |
| src/layouts/default/Navbar.vue | 114 | live |
| src/layouts/default/ProfileMenu.vue | 95 | live |
| src/layouts/default/Sidebar.vue | 538 | live |
| src/locales/ar.json | 1316 | - |
| src/locales/ar1.json | 1639 | - |
| src/locales/en.json | 1368 | - |
| src/locales/en1.json | 1660 | - |
| src/locales/urd.json | 1821 | - |
| src/main.ts | 32 | live |
| src/mixins/mixins.ts | 25 | live |
| src/plugins/api.ts | 49 | live |
| src/plugins/axios.ts | 59 | live |
| src/plugins/components.ts | 100 | live |
| src/plugins/i18n.ts | 17 | live |
| src/plugins/index.ts | 24 | live |
| src/plugins/veeValidate.ts | 8 | live |
| src/plugins/vuetify.ts | 43 | live |
| src/plugins/webfontloader.ts | 15 | live |
| src/router/index.ts | 2234 | live |
| src/store/app.ts | 60 | live |
| src/store/auth.ts | 56 | live |
| src/store/index.ts | 4 | live |
| src/store/pos.ts | 527 | DEAD |
| src/styles/abstracts/_variables.scss | 10 | - |
| src/styles/colors.scss | 21 | - |
| src/styles/components/_data-table.scss | 37 | - |
| src/styles/components/_inputs.scss | 0 | - |
| src/styles/components/index.scss | 2 | - |
| src/styles/css/all.min.css | 8 | - |
| src/styles/css/index.css | 1 | - |
| src/styles/global-classes.scss | 314 | - |
| src/styles/main.scss | 690 | - |
| src/styles/settings.scss | 10 | - |
| src/types.d.ts | 311 | DEAD |
| src/utils/createBills.ts | 91 | DEAD |
| src/utils/createCart.ts | 86 | DEAD |
| src/utils/fetchData.ts | 8 | live |
| src/utils/getMainTable.ts | 11 | DEAD |
| src/utils/getStatusColor.ts | 48 | live |
| src/utils/permissions.ts | 119 | live |
| src/views/402.vue | 21 | live |
| src/views/403.vue | 40 | live |
| src/views/Error.vue | 17 | live |
| src/views/Home.vue | 197 | live |
| src/views/Inputs.vue | 162 | DEAD |
| src/views/NotFound.vue | 25 | live |
| src/views/auth/CheckCode.vue | 213 | live |
| src/views/auth/Details.vue | 155 | live |
| src/views/auth/EditPhone.vue | 135 | live |
| src/views/auth/ForgetPassword.vue | 98 | live |
| src/views/auth/Login.vue | 154 | live |
| src/views/auth/Register.vue | 166 | live |
| src/views/auth/ResetPassword.vue | 122 | live |
| src/views/auth/Verify.vue | 223 | live |
| src/views/company/about/Home.vue | 9 | live |
| src/views/company/about/content/Form.vue | 197 | live |
| src/views/company/about/hero/Form.vue | 152 | live |
| src/views/company/about/values/Form.vue | 342 | live |
| src/views/company/admins/Form.vue | 331 | live |
| src/views/company/admins/Home.vue | 9 | live |
| src/views/company/admins/index.vue | 185 | live |
| src/views/company/banks/Form.vue | 154 | live |
| src/views/company/banks/Home.vue | 9 | live |
| src/views/company/banks/index.vue | 110 | live |
| src/views/company/blogs/Form.vue | 274 | live |
| src/views/company/blogs/Home.vue | 9 | live |
| src/views/company/blogs/index.vue | 110 | live |
| src/views/company/blogsPage/Home.vue | 9 | DEAD |
| src/views/company/blogsPage/hero/Form.vue | 152 | live |
| src/views/company/brands/Form.vue | 77 | live |
| src/views/company/brands/Home.vue | 9 | live |
| src/views/company/brands/Show.vue | 50 | DEAD |
| src/views/company/brands/Trashes.vue | 123 | DEAD |
| src/views/company/brands/index.vue | 233 | live |
| src/views/company/brands/steps/CategoryDetails.vue | 209 | live |
| src/views/company/cancel-reasons/Form.vue | 79 | live |
| src/views/company/cancel-reasons/Home.vue | 9 | live |
| src/views/company/cancel-reasons/Show.vue | 50 | DEAD |
| src/views/company/cancel-reasons/index.vue | 139 | live |
| src/views/company/cancel-reasons/steps/FacilityDetails.vue | 185 | live |
| src/views/company/categories/Form.vue | 82 | live |
| src/views/company/categories/Home.vue | 9 | live |
| src/views/company/categories/Show.vue | 50 | DEAD |
| src/views/company/categories/index.vue | 321 | live |
| src/views/company/categories/steps/CategoryDetails.vue | 270 | live |
| src/views/company/categories1/Form.vue | 75 | DEAD |
| src/views/company/categories1/Home.vue | 9 | DEAD |
| src/views/company/categories1/Show.vue | 50 | DEAD |
| src/views/company/categories1/index.vue | 123 | DEAD |
| src/views/company/categories1/steps/CategoryDetails.vue | 167 | DEAD |
| src/views/company/colors/Form.vue | 168 | live |
| src/views/company/colors/Home.vue | 9 | live |
| src/views/company/colors/index.vue | 111 | live |
| src/views/company/contacts/Home.vue | 9 | live |
| src/views/company/contacts/Show.vue | 112 | live |
| src/views/company/contacts/index.vue | 237 | live |
| src/views/company/contacts/reasons/Form.vue | 89 | live |
| src/views/company/contacts/reasons/index.vue | 170 | live |
| src/views/company/contacts/show/ContactDetails.vue | 128 | live |
| src/views/company/contacts/show/ContactReplies.vue | 183 | live |
| src/views/company/contacts/types.ts | 11 | live |
| src/views/company/coupons/Form.vue | 289 | live |
| src/views/company/coupons/Home.vue | 9 | live |
| src/views/company/coupons/Show.vue | 50 | DEAD |
| src/views/company/coupons/Trashes.vue | 226 | DEAD |
| src/views/company/coupons/index.vue | 337 | live |
| src/views/company/coupons/steps/Availability.vue | 91 | DEAD |
| src/views/company/coupons/steps/DiscountDetails.vue | 417 | DEAD |
| src/views/company/coupons/steps/OrderTypes.vue | 268 | DEAD |
| src/views/company/coupons/steps/ScheduleDiscount.vue | 88 | DEAD |
| src/views/company/deals/Home.vue | 9 | live |
| src/views/company/deals/Show.vue | 272 | live |
| src/views/company/deals/index.vue | 139 | live |
| src/views/company/deals/show/Form.vue | 200 | DEAD |
| src/views/company/deals/show/Products.vue | 13 | live |
| src/views/company/deals/show/index.vue | 15 | live |
| src/views/company/deals/show/offers/index.vue | 15 | live |
| src/views/company/events/Form.vue | 294 | live |
| src/views/company/events/Home.vue | 9 | live |
| src/views/company/events/index.vue | 111 | live |
| src/views/company/events/sections/Home.vue | 9 | DEAD |
| src/views/company/events/sections/SectionCard.vue | 82 | DEAD |
| src/views/company/events/sections/index.vue | 190 | DEAD |
| src/views/company/eventsPage/Home.vue | 9 | DEAD |
| src/views/company/eventsPage/hero/Form.vue | 152 | live |
| src/views/company/facility/Form.vue | 81 | live |
| src/views/company/facility/Home.vue | 9 | live |
| src/views/company/facility/Show.vue | 50 | DEAD |
| src/views/company/facility/index.vue | 142 | live |
| src/views/company/facility/steps/FacilityDetails.vue | 182 | live |
| src/views/company/features/Form.vue | 332 | live |
| src/views/company/features/Home.vue | 9 | live |
| src/views/company/features/index.vue | 151 | live |
| src/views/company/governance/Home.vue | 9 | live |
| src/views/company/governance/disclosure/Form.vue | 153 | live |
| src/views/company/governance/regulations/Form.vue | 198 | live |
| src/views/company/home/Home.vue | 9 | live |
| src/views/company/home/hero/Form.vue | 195 | live |
| src/views/company/home/points/Form.vue | 342 | live |
| src/views/company/home/un/Form.vue | 152 | live |
| src/views/company/joins/Form.vue | 291 | DEAD |
| src/views/company/joins/Home.vue | 9 | live |
| src/views/company/joins/index.vue | 408 | live |
| src/views/company/members/Form.vue | 167 | live |
| src/views/company/members/Home.vue | 9 | live |
| src/views/company/members/index.vue | 141 | live |
| src/views/company/menu-setup/Home.vue | 6 | DEAD |
| src/views/company/menu-setup/food-icons/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/food-icons/Trashes.vue | 165 | DEAD |
| src/views/company/menu-setup/food-icons/index.vue | 354 | DEAD |
| src/views/company/menu-setup/index.vue | 104 | DEAD |
| src/views/company/menu-setup/item-discount/Form.vue | 321 | DEAD |
| src/views/company/menu-setup/item-discount/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/item-discount/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/item-discount/Trashes.vue | 225 | DEAD |
| src/views/company/menu-setup/item-discount/index.vue | 237 | DEAD |
| src/views/company/menu-setup/item-discount/steps/Availability.vue | 114 | DEAD |
| src/views/company/menu-setup/item-discount/steps/DiscountDetails.vue | 213 | DEAD |
| src/views/company/menu-setup/item-discount/steps/FoodItems.vue | 101 | DEAD |
| src/views/company/menu-setup/item-discount/steps/OrderTypes.vue | 137 | DEAD |
| src/views/company/menu-setup/item-discount/steps/ScheduleDiscount.vue | 88 | DEAD |
| src/views/company/menu-setup/item-modifiers/Form.vue | 241 | DEAD |
| src/views/company/menu-setup/item-modifiers/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/item-modifiers/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/item-modifiers/Trashes.vue | 190 | DEAD |
| src/views/company/menu-setup/item-modifiers/index.vue | 285 | DEAD |
| src/views/company/menu-setup/item-modifiers/steps/Form.vue | 1001 | DEAD |
| src/views/company/menu-setup/items/index.vue | 83 | DEAD |
| src/views/company/menu-setup/menu-items/Form.vue | 374 | DEAD |
| src/views/company/menu-setup/menu-items/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/menu-items/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/menu-items/Trashes.vue | 185 | DEAD |
| src/views/company/menu-setup/menu-items/index.vue | 415 | DEAD |
| src/views/company/menu-setup/menu-items/steps/Form.vue | 1596 | DEAD |
| src/views/company/menu-setup/menu-items/steps/combo/ComboCard.vue | 47 | DEAD |
| src/views/company/menu-setup/menu-items/steps/combo/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/menu-items/steps/combo/Trashes.vue | 197 | DEAD |
| src/views/company/menu-setup/menu-items/steps/combo/index.vue | 280 | DEAD |
| src/views/company/menu-setup/modifiers-group/Form.vue | 176 | DEAD |
| src/views/company/menu-setup/modifiers-group/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/modifiers-group/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/modifiers-group/Trashes.vue | 156 | DEAD |
| src/views/company/menu-setup/modifiers-group/index.vue | 234 | DEAD |
| src/views/company/menu-setup/modifiers-group/steps/Form.vue | 268 | DEAD |
| src/views/company/menu-setup/modifiers-sub-group/Form.vue | 180 | DEAD |
| src/views/company/menu-setup/modifiers-sub-group/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/modifiers-sub-group/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/modifiers-sub-group/Trashes.vue | 211 | DEAD |
| src/views/company/menu-setup/modifiers-sub-group/index.vue | 302 | DEAD |
| src/views/company/menu-setup/modifiers-sub-group/steps/Form.vue | 305 | DEAD |
| src/views/company/menu-setup/order-discounts/Form.vue | 294 | DEAD |
| src/views/company/menu-setup/order-discounts/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/order-discounts/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/order-discounts/Trashes.vue | 226 | DEAD |
| src/views/company/menu-setup/order-discounts/index.vue | 241 | DEAD |
| src/views/company/menu-setup/order-discounts/steps/Availability.vue | 91 | DEAD |
| src/views/company/menu-setup/order-discounts/steps/DiscountDetails.vue | 417 | DEAD |
| src/views/company/menu-setup/order-discounts/steps/OrderTypes.vue | 268 | DEAD |
| src/views/company/menu-setup/order-discounts/steps/ScheduleDiscount.vue | 88 | DEAD |
| src/views/company/menu-setup/payment-methods/index.vue | 293 | DEAD |
| src/views/company/menu-setup/surchargers/Form.vue | 144 | DEAD |
| src/views/company/menu-setup/surchargers/Home.vue | 9 | DEAD |
| src/views/company/menu-setup/surchargers/Show.vue | 50 | DEAD |
| src/views/company/menu-setup/surchargers/Trashes.vue | 105 | DEAD |
| src/views/company/menu-setup/surchargers/index.vue | 113 | DEAD |
| src/views/company/menu-setup/surchargers/steps/Form.vue | 318 | DEAD |
| src/views/company/menu-setup/tax-rates/Trashes.vue | 110 | DEAD |
| src/views/company/menu-setup/tax-rates/index.vue | 347 | DEAD |
| src/views/company/notifications/Form.vue | 201 | live |
| src/views/company/notifications/Home.vue | 9 | live |
| src/views/company/notifications/Show.vue | 176 | live |
| src/views/company/notifications/index.vue | 248 | live |
| src/views/company/orders/Home.vue | 9 | live |
| src/views/company/orders/Show.vue | 168 | live |
| src/views/company/orders/index.vue | 852 | live |
| src/views/company/orders/show/ChangeStatus.vue | 92 | DEAD |
| src/views/company/orders/show/CustomerDetails.vue | 19 | live |
| src/views/company/orders/show/Items.vue | 37 | DEAD |
| src/views/company/orders/show/OrderDetails.vue | 202 | live |
| src/views/company/orders/show/OrderStatus.vue | 73 | live |
| src/views/company/orders/show/OrderSummary.vue | 149 | live |
| src/views/company/permission-categories/Form.vue | 218 | live |
| src/views/company/permission-categories/Home.vue | 9 | live |
| src/views/company/permission-categories/Row.vue | 109 | DEAD |
| src/views/company/permission-categories/index.vue | 125 | live |
| src/views/company/permission-labels/Form.vue | 196 | live |
| src/views/company/permission-labels/Home.vue | 9 | live |
| src/views/company/permission-labels/Row.vue | 109 | DEAD |
| src/views/company/permission-labels/index.vue | 104 | live |
| src/views/company/permissions/Form.vue | 759 | live |
| src/views/company/permissions/Home.vue | 9 | live |
| src/views/company/permissions/Row.vue | 109 | DEAD |
| src/views/company/permissions/index.vue | 233 | live |
| src/views/company/products/Form.vue | 492 | live |
| src/views/company/products/Home.vue | 9 | live |
| src/views/company/products/Show.vue | 246 | live |
| src/views/company/products/accepted.vue | 7 | live |
| src/views/company/products/index.vue | 691 | live |
| src/views/company/products/pending.vue | 7 | live |
| src/views/company/products/rejected.vue | 7 | live |
| src/views/company/products/show/Items.vue | 54 | DEAD |
| src/views/company/products/show/ItemsDetails/history.vue | 72 | DEAD |
| src/views/company/products/show/ItemsDetails/modifications.vue | 67 | DEAD |
| src/views/company/products/show/ItemsDetails/payment.vue | 103 | DEAD |
| src/views/company/products/show/ItemsDetails/receipt.vue | 321 | DEAD |
| src/views/company/products/show/OrderDetails.vue | 83 | DEAD |
| src/views/company/products/show/ProviderDetails.vue | 136 | DEAD |
| src/views/company/products/show1/Items.vue | 54 | DEAD |
| src/views/company/products/show1/ItemsDetails/history.vue | 72 | DEAD |
| src/views/company/products/show1/ItemsDetails/modifications.vue | 67 | DEAD |
| src/views/company/products/show1/ItemsDetails/payment.vue | 103 | DEAD |
| src/views/company/products/show1/ItemsDetails/receipt.vue | 321 | DEAD |
| src/views/company/products/show1/OrderDetails.vue | 83 | DEAD |
| src/views/company/products/show1/ProviderDetails.vue | 136 | DEAD |
| src/views/company/providers/Form.vue | 531 | live |
| src/views/company/providers/Home.vue | 9 | live |
| src/views/company/providers/Show.vue | 233 | live |
| src/views/company/providers/index.vue | 395 | live |
| src/views/company/providers/requests.vue | 359 | live |
| src/views/company/providers/show/OrdersDetails.vue | 238 | live |
| src/views/company/providers/show/ProductsDetails.vue | 211 | live |
| src/views/company/providers/show/ProviderDetails.vue | 234 | live |
| src/views/company/providers/show/SellerDetails.vue | 113 | DEAD |
| src/views/company/providers/show/TransactionsDetails.vue | 256 | live |
| src/views/company/providers/show/WarehouseDetails.vue | 134 | live |
| src/views/company/rates/Home.vue | 9 | live |
| src/views/company/rates/Show.vue | 168 | DEAD |
| src/views/company/rates/index.vue | 645 | live |
| src/views/company/rates/show/ChangeStatus.vue | 92 | DEAD |
| src/views/company/rates/show/CustomerDetails.vue | 19 | DEAD |
| src/views/company/rates/show/Items.vue | 37 | DEAD |
| src/views/company/rates/show/OrderDetails.vue | 202 | DEAD |
| src/views/company/rates/show/OrderStatus.vue | 73 | DEAD |
| src/views/company/rates/show/OrderSummary.vue | 149 | DEAD |
| src/views/company/rating-questions/Form.vue | 79 | live |
| src/views/company/rating-questions/Home.vue | 9 | live |
| src/views/company/rating-questions/Show.vue | 50 | DEAD |
| src/views/company/rating-questions/index.vue | 139 | live |
| src/views/company/rating-questions/steps/FacilityDetails.vue | 161 | live |
| src/views/company/reports/Home.vue | 9 | live |
| src/views/company/reports/index.vue | 155 | live |
| src/views/company/returned-orders/Home.vue | 9 | live |
| src/views/company/returned-orders/Show.vue | 168 | live |
| src/views/company/returned-orders/index.vue | 670 | live |
| src/views/company/returned-orders/show/ChangeStatus.vue | 92 | DEAD |
| src/views/company/returned-orders/show/CustomerDetails.vue | 19 | live |
| src/views/company/returned-orders/show/Items.vue | 37 | DEAD |
| src/views/company/returned-orders/show/OrderDetails.vue | 202 | live |
| src/views/company/returned-orders/show/OrderStatus.vue | 73 | live |
| src/views/company/returned-orders/show/OrderSummary.vue | 149 | live |
| src/views/company/roles/Form.vue | 232 | live |
| src/views/company/roles/Home.vue | 9 | live |
| src/views/company/roles/Row.vue | 109 | live |
| src/views/company/roles/index.vue | 103 | live |
| src/views/company/services/Form.vue | 212 | live |
| src/views/company/services/Home.vue | 9 | live |
| src/views/company/services/index.vue | 129 | live |
| src/views/company/servicesPage/Home.vue | 9 | DEAD |
| src/views/company/servicesPage/hero/Form.vue | 152 | live |
| src/views/company/shipping/Form.vue | 203 | live |
| src/views/company/shipping/Home.vue | 9 | live |
| src/views/company/shipping/index.vue | 110 | live |
| src/views/company/sizes/Form.vue | 231 | live |
| src/views/company/sizes/Home.vue | 9 | live |
| src/views/company/sizes/index.vue | 110 | live |
| src/views/company/sliders/Form.vue | 331 | live |
| src/views/company/sliders/Home.vue | 9 | live |
| src/views/company/sliders/index.vue | 121 | live |
| src/views/company/store-setup/Form.vue | 322 | DEAD |
| src/views/company/store-setup/Home.vue | 9 | DEAD |
| src/views/company/store-setup/POS-waiting-time/index.vue | 139 | DEAD |
| src/views/company/store-setup/Show.vue | 68 | DEAD |
| src/views/company/store-setup/Trashes.vue | 89 | DEAD |
| src/views/company/store-setup/available-order-types/Form.vue | 368 | DEAD |
| src/views/company/store-setup/central-kitchen/index.vue | 131 | DEAD |
| src/views/company/store-setup/dine-in-areas/Home.vue | 3 | DEAD |
| src/views/company/store-setup/dine-in-areas/Trashes.vue | 165 | DEAD |
| src/views/company/store-setup/dine-in-areas/index.vue | 483 | DEAD |
| src/views/company/store-setup/dine-in-areas/tables/Circle.vue | 190 | DEAD |
| src/views/company/store-setup/dine-in-areas/tables/Rectangle.vue | 100 | DEAD |
| src/views/company/store-setup/dine-in-areas/tables/Square.vue | 121 | DEAD |
| src/views/company/store-setup/dine-in-tables/index.vue | 221 | DEAD |
| src/views/company/store-setup/index.vue | 101 | DEAD |
| src/views/company/store-setup/integration-settings/index.vue | 214 | DEAD |
| src/views/company/store-setup/kot-kitchen/Form.vue | 179 | DEAD |
| src/views/company/store-setup/kot-kitchen/Show.vue | 193 | DEAD |
| src/views/company/store-setup/kot-kitchen/Trashes.vue | 127 | DEAD |
| src/views/company/store-setup/kot-kitchen/home.vue | 9 | DEAD |
| src/views/company/store-setup/kot-kitchen/index.vue | 175 | DEAD |
| src/views/company/store-setup/kot-kitchen/steps/FoodItems.vue | 91 | DEAD |
| src/views/company/store-setup/kot-kitchen/steps/GeneralDetails.vue | 109 | DEAD |
| src/views/company/store-setup/list/Home.vue | 40 | DEAD |
| src/views/company/store-setup/list/Subscription.vue | 269 | DEAD |
| src/views/company/store-setup/list/index.vue | 208 | DEAD |
| src/views/company/store-setup/list/subscriptions.vue | 275 | DEAD |
| src/views/company/store-setup/printers/Trashes.vue | 123 | DEAD |
| src/views/company/store-setup/printers/home.vue | 7 | DEAD |
| src/views/company/store-setup/printers/index.vue | 256 | DEAD |
| src/views/company/store-setup/show/Details.vue | 143 | DEAD |
| src/views/company/store-setup/show/Subscription.vue | 154 | DEAD |
| src/views/company/store-setup/table-available/index.vue | 167 | DEAD |
| src/views/company/store-setup/token-screen/index.vue | 186 | DEAD |
| src/views/company/store-setup/work-times/annual-holidays/holidays.vue | 310 | DEAD |
| src/views/company/store-setup/work-times/index.vue | 432 | DEAD |
| src/views/company/store-setup/work-times/indexcopy.vue | 333 | DEAD |
| src/views/company/stories/Home.vue | 9 | live |
| src/views/company/stories/Show.vue | 385 | live |
| src/views/company/stories/index.vue | 457 | live |
| src/views/company/stories/show/Items.vue | 54 | DEAD |
| src/views/company/stories/show/ItemsDetails/history.vue | 72 | DEAD |
| src/views/company/stories/show/ItemsDetails/modifications.vue | 67 | DEAD |
| src/views/company/stories/show/ItemsDetails/payment.vue | 103 | DEAD |
| src/views/company/stories/show/ItemsDetails/receipt.vue | 321 | DEAD |
| src/views/company/stories/show/OrderDetails.vue | 83 | DEAD |
| src/views/company/stories/show/ProviderDetails.vue | 136 | DEAD |
| src/views/company/structure/Form.vue | 217 | live |
| src/views/company/structure/Home.vue | 9 | live |
| src/views/company/structure/index.vue | 110 | live |
| src/views/company/sub-categories/Form.vue | 96 | live |
| src/views/company/sub-categories/Home.vue | 9 | live |
| src/views/company/sub-categories/Show.vue | 50 | DEAD |
| src/views/company/sub-categories/index.vue | 241 | live |
| src/views/company/sub-categories/steps/CategoryDetails.vue | 271 | live |
| src/views/company/themes/Form.vue | 179 | live |
| src/views/company/themes/Home.vue | 9 | live |
| src/views/company/themes/index.vue | 119 | live |
| src/views/company/tickets/Home.vue | 9 | live |
| src/views/company/tickets/Show.vue | 151 | live |
| src/views/company/tickets/index.vue | 232 | live |
| src/views/company/tickets/reasons/Form.vue | 89 | live |
| src/views/company/tickets/reasons/index.vue | 170 | live |
| src/views/company/tickets/show/TicketDetails.vue | 131 | live |
| src/views/company/tickets/show/TicketReplies.vue | 175 | live |
| src/views/company/tickets/types.ts | 13 | live |
| src/views/company/transactions/Form.vue | 291 | DEAD |
| src/views/company/transactions/Home.vue | 9 | live |
| src/views/company/transactions/charge/Form.vue | 159 | live |
| src/views/company/transactions/index.vue | 413 | live |
| src/views/company/transactions/withdrawals/Form.vue | 193 | live |
| src/views/company/un-goals/Form.vue | 220 | live |
| src/views/company/un-goals/Home.vue | 9 | live |
| src/views/company/un-goals/index.vue | 140 | live |
| src/views/company/users/Form.vue | 331 | live |
| src/views/company/users/Home.vue | 9 | live |
| src/views/company/users/Show.vue | 205 | live |
| src/views/company/users/index.vue | 388 | live |
| src/views/company/users/show/UserDetails.vue | 661 | live |
| src/views/company/withdrawals/Home.vue | 9 | live |
| src/views/company/withdrawals/Show.vue | 168 | DEAD |
| src/views/company/withdrawals/index.vue | 722 | live |
| src/views/company/zones/Form.vue | 256 | live |
| src/views/company/zones/Home.vue | 10 | live |
| src/views/company/zones/Trashes.vue | 160 | DEAD |
| src/views/company/zones/index.vue | 151 | live |
| src/views/profile/Account.vue | 183 | live |
| src/views/profile/Password.vue | 79 | live |
| src/views/profile/Provider.vue | 233 | live |
| src/views/profile/index.vue | 70 | live |
| src/views/settings/about/Form.vue | 125 | live |
| src/views/settings/about/Home.vue | 9 | live |
| src/views/settings/about/index.vue | 111 | live |
| src/views/settings/about/steps/Form.vue | 180 | live |
| src/views/settings/cities/Form.vue | 219 | live |
| src/views/settings/cities/Home.vue | 9 | live |
| src/views/settings/cities/index.vue | 172 | live |
| src/views/settings/countries/Form.vue | 314 | live |
| src/views/settings/countries/Home.vue | 9 | live |
| src/views/settings/countries/index.vue | 163 | live |
| src/views/settings/districts/Form.vue | 212 | live |
| src/views/settings/districts/Home.vue | 9 | live |
| src/views/settings/districts/index.vue | 170 | live |
| src/views/settings/index.vue | 80 | live |
| src/views/settings/privacy/Form.vue | 117 | live |
| src/views/settings/privacy/Home.vue | 9 | live |
| src/views/settings/privacy/index.vue | 111 | live |
| src/views/settings/privacy/steps/Form.vue | 135 | live |
| src/views/settings/terms/Form.vue | 117 | live |
| src/views/settings/terms/Home.vue | 9 | live |
| src/views/settings/terms/index.vue | 113 | live |
| src/views/settings/terms/steps/Form.vue | 137 | live |
| src/views/settings/web-settings/index.vue | 480 | live |
| src/vite-env.d.ts | 9 | DEAD |

**Binary assets, not read, counted by folder:**

- `public/`: 31 files
- `public/announcements/`: 2 files
- `public/food-icons/`: 5 files
- `public/icons/`: 12 files
- `public/images/`: 1 files
- `public/tables/`: 5 files
- `src/assets/images/`: 10 files
- `src/assets/images/bg/`: 6 files
- `src/assets/images/brand/`: 8 files
- `src/assets/images/categories/`: 1 files
- `src/assets/images/departments/`: 4 files
- `src/assets/images/icons/`: 75 files
- `src/assets/images/icons/brand/`: 9 files
- `src/assets/images/logo/`: 1 files
- `src/assets/images/old/`: 24 files
- `src/assets/images/sidebar/`: 58 files
- `src/assets/images/static/`: 1 files
- `src/assets/images/stats/`: 31 files
- `src/assets/images/store/`: 2 files
- `src/styles/fonts/`: 9 files
- `src/styles/fonts/din/`: 6 files
- `src/styles/fonts/switzer/`: 8 files
- `src/styles/webfonts/`: 8 files

Not read line by line: `package-lock.json` (only the axios version was checked) and `node_modules/`.
