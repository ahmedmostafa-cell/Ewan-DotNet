# 08 — Front-end consumer contract: Vue Provider portal

**Repo analysed (read-only):** `D:\Ewan-Vue-Provider\Ewan-Vue-Provider` (branch HEAD `78e8a83`, "Merge pull request #40 … phase2-sprint1-feature").
**Goal:** the Laravel 8 backend is being rewritten in .NET. The rule is that **this portal must keep working with ZERO code change**, so this document records every HTTP contract the portal relies on, from the consumer side.
**Coverage:** all 478 text source files under `src/` (72,138 lines), plus every root config file, were read in full. Binary assets were only counted (Appendix 7). Six parallel readers each covered one folder group, and their raw notes are reproduced in Part II. The core layer (plugins, store, router, utils, layouts, root views, configs) was read directly.

> Base-URL legend used throughout: relative URLs are resolved against `VITE_BASE_URL` = **`{host}/api/provider/`**. `V2/` = `{host}/api/v2/provider/`. `ABS` = absolute URL built from `VITE_GENERAL_URL` = `{host}/api` (e.g. `{host}/api/general/attachments`). FD = multipart `FormData`. `T{x}` = translatable triple `ar[x]`, `en[x]`, `urd[x]`.

---

## 0. Executive summary: what the .NET backend must honour

1. **Envelope.** Every response the portal reads is shaped as follows:
   - `{ data, message?, meta? }`.
   - Lists use `meta: { current_page, last_page, total }`.
   - Mutations return `message` (a few components fall back to `messages`).
   - Extra top-level siblings of `data` are read in some places: `unread_count` (notifications), `report_schedule` (work times), and `pending_stories`, `canceled_stories`, `active_stories` (stories).
2. **Errors.**
   - **No screen reads per-field `errors`.** Every error toast reads `err.response.data.message`, so 422 validation failures must summarise their messages into `message`.
   - 401 → client-side logout.
   - 403 → `/402` "Access denied" page.
   - 402 or 429 → `/403` "Too many requests" page.
   - Many list/show screens branch on 404 vs 500 to render the NotFound or BackError component.
3. **Auth.**
   - Header: `Authorization: Bearer <token>`. The token comes from `POST login` → `data.token` and is stored in `localStorage.token_ewan_provider`.
   - There is no refresh token and no expiry handling apart from the 401 logout.
   - Registration uses a separate short-lived token. It comes from `verify` → `data.token`, or, for an incomplete account, from the *error* body of `login`: `{message, register_complete_step: 1, token}` at the top level.
4. **Language.**
   - The header is literally named `Accept-language`. Its value is `en` or `ar`, set once at boot from the cookie `SAAS_DASHBOARD_LANG` (default `en`).
   - List endpoints are expected to return already-localised flat `name`/`title`.
   - Show/edit endpoints must return the per-locale objects `ar{…}`, `en{…}`, `urd{…}`. The Urdu key is `urd`, not `ur`.
   - Some lists (blogs, events, members, services, structure, un-goals, ticket-types, countries) also read `item[locale].field`, so those lists must include the per-locale objects too.
5. **Writes are Laravel-style.**
   - Create/update is almost always `POST` with multipart FormData. Updates add `_method=PUT`, or `_method=PATCH` for toggles, posted to `{resource}/{id}`. **The .NET backend must honour `_method` spoofing in multipart bodies.**
   - Nested keys use bracket notation: `ar[name]`, `categories[0][category_id]`, `work_times[0][from_time]`, `ids[0]`, `data[0][file]`.
   - Booleans are sent as `0`/`1` but read back as JSON booleans.
   - The same endpoint sometimes receives **JSON for "accept" and multipart for "refuse"**: `deals/{id}/update-status`, `stories/{id}/update-status`, `change-user-status/{id}`, `change-provider-status/{id}`, `products/{id}/update-status`. Both content types must bind.
   - `DELETE` requests from the `Deleter` component carry a multipart body (`id`, `model`).
6. **Toggles carry no value.**
   - `GlobalSwitcher` with a `url` posts only `_method=PATCH` to e.g. `admins/{id}/toggle-active-user`, `brands/{id}/toggle-active-item`, `providers/{id}/toggle-active-user`. The **server must flip the flag itself**.
   - Without a `url` it posts `is_active/{id}` with `model` and `is_active=0|1`.
7. **Uploads are two-step.**
   - Step 1: the file goes to `POST {host}/api/general/attachments` (FD `file`, `model`, `attachment_type`), or to `POST {host}/api/general/multi-attachments` (`data[i][file|model|attachment_type]`). The response returns an opaque `data` value.
   - Step 2: that value is posted back as `image`, `main_image`, `file`, `images[i]`, `videos[i]` or `image[media]` on the resource.
   - The only direct multipart file uploads are:
     - `profile` (`avatar`) and `provider_data` (`image`);
     - products V2 (`images[i]`);
     - the unrouted store-setup `logo`.
   - **Image URLs are returned absolute** and bound directly to `<img src>`, with `@error` falling back to `/logo.png`.
   - `products/Form.vue` derives the attachment id to delete from the **file name of the image URL**, so that URL format is part of the contract.
8. **List query conventions** (BaseFilter / BaseSideFilter / BasePagination):
   - `page` is always sent; `page_num` is sometimes sent as well.
   - The search key is `keyword`.
   - Multi-select filters are sent as **JSON-array strings** (`?categories=[1,2]`), not `ids[]=`.
   - Cleared filters are sent as **empty strings** (`status=`), and the backend must treat them as "no filter".
   - Dates are `yyyy-MM-dd`.
   - Some screens also send the literal string `null` (e.g. `categories-without-paginated?category_id=null`, `{host}/api/general/facility-type-categories/null`).
9. **Enum strings are i18n keys.** Changing their spelling breaks labels:
   - `STATUS.{status}`: `pending, preparing, in_the_way, delivered, finished, provider_reject, provider_cancel, accepted, refused, admin_*`, etc.
   - `order_type.{order|deal|story}`.
   - `LABELS.{pay_type}`: `cash|card|wallet|visa_master`.
   - `verification_status`: `verified|pending|rejected`.
10. **Numbers must be JSON numbers** wherever the FE calls `.toFixed()`: order `items[].price`, `total_price`, the `price_details.*` amounts, the OrderTable `total`, and product prices.
11. **Realtime.**
    - The only realtime code is socket.io in support tickets: events `ticket-list:{userId}` and `ticket-details:{ticketId}`, URL `VITE_BASE_SOCKET_URL`.
    - That env key is **not present in `.env`**, so it currently connects to the page origin and is effectively inert.
    - Notifications are **polled**: `GET notifications` runs on every route change.
12. **What the provider portal actually exposes to users.** The sidebar offers only:
    - Home
    - Wallet (transactions / charge / withdrawals)
    - Products (verified / pending / rejected, on **V2** `own_products`)
    - Categories
    - Orders
    - Notifications

    Profile and the provider store profile are reached from the avatar menu, and Deals from notification links.

    About 40 further admin-portal screens are still **routed** but not linked: CMS pages, users, providers/wholesalers, sliders, roles, settings, countries, and so on. They call `/api/provider/<admin-ish resource>`. Whether .NET must serve them is a product decision. With zero FE change, they keep working only if those endpoints exist under `/api/provider`.
13. **Dead code (no contract obligation).** None of these are reachable:
    - `views/company/menu-setup/**` (62 files) and `views/company/store-setup/**` (37 files) are **not routed**. They also import components that don't exist, so they would not build if routed.
    - `sub-categories/**` and `categories1/**`.
    - `store/pos.ts` (the `pos/*` endpoints), which only dead components use.

    Their endpoints are listed separately in §6.b.

---

## 1. Tech stack, build, env config, routing

### 1.1 Stack
| Concern | Choice (package.json) |
|---|---|
| Framework | Vue `^3.5.13` (Composition API, `<script setup>`; one global Options-API mixin `imgError`) |
| Build | Vite `^4.5.14`, `@vitejs/plugin-vue` (with `reactivityTransform`), `vite-plugin-vuetify`, `vite-svg-loader`; dev server port **3030** on `0.0.0.0`; alias `@` → `src`; `define: {'process.env': {}}` |
| UI | Vuetify 3 (`3.7.5` dev / `^3.0.0`), PrimeVue `^3.32.2` (tailwind-light theme, `v-tooltip`), Element Plus `^2.5.5` (types only; resolver commented), Tailwind `^3.3.3` + PostCSS (`postcss-import`, `tailwindcss/nesting`, autoprefixer), SCSS (`additionalData` injects `abstracts/_variables.scss`), headlessui, MDI icons, Font Awesome webfonts (local) |
| State | Pinia `^2` — stores `app`, `authStore`, `pos` |
| Router | vue-router `^4.5.0`, `createWebHistory(BASE_URL)` |
| i18n | vue-i18n `^9.2.2` (`legacy:false`), messages `en`, `ar` only |
| Forms | vee-validate `^4.11.3` + yup |
| HTTP | axios `^1.2.3` (installed 1.10.0) + vue-axios |
| Other | `@fawmi/vue-google-maps` (Places lib; **API key hard-coded in `src/main.ts:28` — value redacted**), socket.io-client `^4.7.5`, chart.js, swiper, jspdf + html2canvas, moment, vue3-toastify (used) + vue-toastification (unused), @vuepic/vue-datepicker, @vueup/vue-quill, vue-draggable-next / vue3-draggable, vue3-dropzone, vue3-otp-input, vue-the-mask, vue-uuid, mitt (global `emitter`), webfontloader (Roboto from Google Fonts) |
| Deploy | `vercel.json`: SPA rewrite `/(.*)` → `/`; git deployments only from `release` branch |
| Misc config | `tsconfig.json` (strict, `types: node, element-plus/global, vuetify`), `tsconfig.node.json`, `.eslintrc.js` (vue3-essential + TS), `.browserslistrc`, `.editorconfig`, `index.html` (title "Ewan \| Provider", favicon `/logo-favicon.png`, mounts `/src/main.ts`), `auto-imports.d.ts`/`components.d.ts` = stale generated files (unplugin disabled in vite.config; `components.d.ts` references non-existent `components/pos/**`, `cards/store/StoreCard.vue` etc.), `json-typings.d.ts`, `src/vite-env.d.ts`, `src/types.d.ts` (POS cart/order/table types — legacy), README = stock Vite template |

### 1.2 Environment (`.env`; no `.env.*` variants present; `.env` has a local uncommitted modification)
| Key | Value (non-secret) | Used by |
|---|---|---|
| `VITE_BASE_URL` | `http://127.0.0.1:8000/api/provider` (staging commented: `https://ewan-stg-…herokuapp.com/api/provider`) | global axios `baseURL` (`plugins/axios.ts:12`), `apiV1`, `ProfileMenu.vue:72` (logout), `views/profile/index.vue:52` |
| `VITE_BASE_URL_V2` | `http://127.0.0.1:8000/api/v2/provider` | `apiV2` (products list/form/pending/rejected) |
| `VITE_GENERAL_URL` | `http://127.0.0.1:8000/api` | `BaseFile.vue:187`, `BaseFileMulti.vue:159,195`, `wholesalers/Form.vue:90` → `{host}/api/general/...` |
| `VITE_BASE_SOCKET_URL` | **not defined** | `tickets/index.vue:106`, `tickets/Show.vue:22` (socket.io) |
| `BASE_URL` | Vite builtin (`/`) | router history base |

Hard-coded secrets found (values redacted, flag for rotation): Google Maps key in `src/main.ts:28` and `src/components/Map1.vue:69`; Wathq `apiKey` + `Authorization` in `views/company/wholesalers/show/ProviderDetails.vue:121-122`.

### 1.3 Route map (`src/router/index.ts`, 1,882 lines)

Guard (`router.beforeEach`, lines 1840-1880):
1. If `appAuth.getRoles` (from `localStorage.ewan_provider_user_roles`) is set:
   - `meta.permissions` (array) → `includesSome(groups, list)`, otherwise → `/402`.
   - `meta.permission = [group, action]` → `checkPermission` (`roles.group_permissions[group].includes(action)`), otherwise → `/402`.
2. If `meta.auth` and there is no `localStorage.token_ewan_provider` → `/auth/login`.
3. If `meta.guest` and logged in → `/`.

**Important:** nothing ever writes `ewan_provider_user_roles`. `getPermissions()` (`GET permission_not_paginated`) is commented out in `store/auth.ts` and `Login.vue`, so `roles` is `null`. As a result **every permission check passes** and the only active guard is "token present". The `permission` meta values below are informational. They are the permission names the Laravel backend uses, and they would matter if role loading is re-enabled.

Layout `/` → `layouts/default/Default.vue` (sidebar + navbar + footer; `meta.auth`). On mount it calls `GET profile` (store/auth). It calls `GET notifications` on every route change, except under `/notifications`.

| Path | Name | Component | permission meta | In sidebar / linked? | Business function |
|---|---|---|---|---|---|
| `/` | dashboard | views/Home.vue | — | Sidebar "Home" item has no `permission` key → **hidden** (`v-if="main.permission"`); reached via logo | Logo only; still calls `GET home` (stats UI commented out) |
| `/notifications` | notifications | company/notifications/index.vue | — | Sidebar | Notification list |
| `/notifications/show/:id` | notification-show | company/notifications/Show.vue | — | from list | Notification detail |
| `/wallet/transactions` | transactions | company/transactions/index.vue | (commented) | Sidebar › Wallet | Wallet transaction history (`all_transations`) |
| `/wallet/charge-form` | charge-form | company/transactions/charge/Form.vue | — | Sidebar › Wallet | Top up wallet (`POST charge`) |
| `/wallet/withdrawals-form` | withdrawals-form | company/transactions/withdrawals/Form.vue | — | Sidebar › Wallet | Withdrawal request (`POST withdrawals`) |
| `/products` | products | company/products/index.vue | products.index | Sidebar › Products | Own products, verified (V2) |
| `/products/pending` | pending-products | company/products/pendingProducts.vue | — | Sidebar › Products | Own products pending verification (V2) — provider-only file |
| `/products/rejected` | rejected-products | company/products/rejectedProducts.vue | — | Sidebar › Products | Rejected own products (V2) — provider-only file |
| `/products/form`, `/products/form/:id` | add-/edit-products | company/products/Form.vue | products.store/update | from list | Create/edit own product (V2 multipart or PATCH JSON) |
| `/products/show/:id` | show-product | company/products/Show.vue | products.show | from list | Admin-style product approval screen (`products/{id}`, `update-status`) |
| `/categories` (+`/form`, `/form/:id`) | categories, add-/edit-categories | company/categories/index.vue, Form.vue | categories.* | Sidebar | Read-only category browser; Form.vue is a copied USERS form (posts `users`) |
| `/orders` | orders | company/orders/index.vue | order.index | Sidebar | Incoming orders, filter, accept/advance status |
| `/orders/show/:id` | show-order | company/orders/Show.vue | order.show | from list | Order detail, status timeline, receipt |
| `/deals`, `/deals/:id` (children `''`, `products`, `offers`) | deals, show-deal, show-deal-products, show-deal-offers | company/deals/** | deals.index/show | from notifications | Incoming RFQ "deals": view, accept/refuse |
| `/profile` | profile | profile/Account.vue (layout profile/index.vue) | — | avatar menu | Account info (`GET/POST profile`) |
| `/profile/provider` | provider | profile/Provider.vue | — | profile tabs | Store/provider data (`GET/POST provider_data`) |
| `/profile/reset-password` | resetProfilePassword | profile/Password.vue | — | profile tabs | Change password (`POST edit_password`) |
| `/support-tickets`, `/support-tickets/show/:id` | tickets, show-ticket | company/tickets/** | tickets.index/show | URL only | Support tickets + replies + socket.io |
| `/stories`, `/stories/show/:id` | stories, show-story | company/stories/** | stories.index/show | URL only | Admin-style story moderation |
| `/wholesalers` (+`requests`, `show/:id`, `form`, `form/:id`) | wholesalers… | company/wholesalers/** (provider-only files) | providers.* | URL only (NotificationsCard links) | Admin-style provider management/approval |
| `/users` (+`show/:id`, `form`, `form/:id`) | users… | company/users/** | users.* | URL only | Admin-style end-user management |
| `/reports` | reports | company/reports/index.vue | — | URL only | Platform KPI report (`GET reports`) |
| `/roles` (+form) | roles… | company/roles/** | (commented) | URL only | Roles CRUD (`role`, `permission_not_paginated`) |
| `/admins` (+form) | admins… | company/admins/** | admins.* | URL only | Sub-admin users (`admins`, `role-names`) |
| `/facility`, `/cancel-reasons`, `/rating-questions`, `/features`, `/sizes`, `/banks`, `/themes`, `/shipping-companies`, `/sliders`, `/brands`, `/structure`, `/zones` (each with `form`, `form/:id`) | … | company/<folder>/** | facility-types.*, cancel_reasons.* (store/update swapped), review_questions.*, features.*, sizes.*, banks.*, story_themes.*, shipping_companies.*, sliders.*, brands.*, structure.*, zones.* | URL only | Admin lookup CRUDs (copied) |
| `/joins`, `/contacts` (+`show/:id`), `/members`, `/events` (+`hero-form`), `/blogs` (+`hero-form`), `/services` (+`hero-form`), `/un-goals`, `/governance/{disclosure,regulations}`, `/home/{hero,points,un}-form`, `/about/{hero,values,content}-form` | … | company/<folder>/** | (commented) | URL only | Public-website CMS / association screens (copied) |
| `/scope-settings/{countries,cities,districts}/{all,form,form/:id}`, `/scope-settings/{terms,about,privacy}` (+form), `/scope-settings/settings` | countries, cities, districts, terms, about, privacy, web-settings… | views/settings/** | `permissions: allRoles.settings`, countries.*, cities.*, districts.*, pages.*, settings.index | URL only | Admin geo lookups, CMS pages, web settings (copied) |
| `/403` | not-authorized | views/403.vue | — | interceptor on 402/429 | **"Too many requests"** page, 60 s countdown then `router.back()` (names swapped vs content) |
| `/402` | too-many-requests | views/402.vue | — | interceptor/guard on 403 | **"Access denied"** page |
| `/:pathMatch(.*)*` | not-found | views/NotFound.vue | — | — | 404 |
| `/auth/login` | login | auth/Login.vue | guest | — | Phone + country + password login |
| `/auth/register` | register | auth/Register.vue | guest | — | Step 1 registration |
| `/auth/verify` | verify | auth/Verify.vue | guest | — | OTP for registration |
| `/auth/edit-phone` | edit-phone | auth/EditPhone.vue | guest | — | Change phone during registration |
| `/auth/details` | details | auth/Details.vue | guest | — | Step 2 registration (store data, categories) |
| `/auth/forget-password` | forget-password | auth/ForgetPassword.vue | guest | — | Request reset OTP |
| `/auth/check-code` | check-code | auth/CheckCode.vue | guest | — | Verify reset OTP |
| `/auth/reset-password` | changePassword | auth/ResetPassword.vue | guest | — | Set new password |

**Not routed (dead):** `views/Inputs.vue` (demo), `views/company/menu-setup/**`, `views/company/store-setup/**`, `views/company/sub-categories/**` (route block commented out at router lines 911-991), `views/company/categories1/**`, plus various `Show.vue` / `Trashes.vue` stubs (details in Part II). `public/static/sidebar.json` and `public/static/routers/hr-dash.json` are not referenced by any code (they come from a POS/HR template).

---

## 2. HTTP client setup

### 2.1 Instances
| Instance | Defined | baseURL | Headers | Interceptors |
|---|---|---|---|---|
| **Global `axios`** (also `this.axios` via vue-axios) — used by ~99% of calls | `plugins/axios.ts` `registerAxios()` at boot | `VITE_BASE_URL` = `{host}/api/provider` | `Authorization: Bearer ${localStorage.token_ewan_provider}` (only if present at boot); `Accept-language: ${i18n locale}` | request-error + response-error (below) |
| `apiV1` | `plugins/api.ts:3` `axios.create` | `{host}/api/provider` | **Snapshot** of global defaults at the moment `api.ts` is first imported (axios 1.10 `create` = `mergeConfig(defaults, cfg)`); since `api.ts` is imported only by lazily-loaded product views, it normally inherits Bearer + Accept-language | **none** (401/403/429 not handled) |
| `apiV2` | `plugins/api.ts:7` | `VITE_BASE_URL_V2` = `{host}/api/v2/provider` | same snapshot behaviour | **none** |
| Absolute URLs through global axios | BaseFile/BaseFileMulti/wholesalers Form, `axios({baseURL: VITE_BASE_URL, url:'logout'})` | `{host}/api/general/...` | global defaults (Bearer **is** sent to `/api/general/*`) | global |
| `fetchData(url, params)` (`utils/fetchData.ts`) | wrapper `axios.get(url, params)` — **unused** by any routed screen | — | — | — |
| socket.io `io(VITE_BASE_SOCKET_URL, {transports:['websocket'], reconnection…})` | tickets index/Show | — | none (no auth payload) | — |

Caveats for .NET parity:
- Because the snapshot is taken at first import, a user who logs out and back in during one SPA session can send a **stale Bearer token** on V2 calls. The backend must answer 401 normally. The FE won't log out on it, because there is no interceptor.
- `wholesalers/show/ProviderDetails.vue` calls `api.wathq.sa/...` **without a scheme**. It therefore goes to `{host}/api/provider/api.wathq.sa/v1/exp/search/commercialregistrations?...` with a foreign `Authorization`/`apiKey` header. If .NET answers that path with 401, the global interceptor **logs the user out**. Return 404 instead.

### 2.2 Token storage and lifecycle
| Key | Where | Written by | Read by |
|---|---|---|---|
| `localStorage.token_ewan_provider` | main bearer token | Login.vue:93 (`res.data.data.token`) | plugins/axios.ts, store/auth, store/app, router guard |
| `localStorage.ewan_provider_user_data` | login body, later GET profile body | Login.vue, profile screens | order/Recept.vue (`full_name`) |
| `localStorage.ewan_provider_data` | GET `provider_data` body | profile/Provider.vue | profile |
| `localStorage.ewan_provider_user_roles` | `{groups, group_permissions}` | only `setRolesSettings` (never called) | guard/permissions |
| `localStorage.token_ewan_provider_register` | registration token | Verify.vue (`verify` → `data.token`), Login.vue error path (`err.response.data.token`) | Details.vue (sets **global** Authorization to it) |
| `localStorage.lastPage` | path before a 401 | interceptor | Login.vue redirect (`location.href`) |
| `sessionStorage.phone`, `country_id`, `verifyCode` | OTP flows | Register/ForgetPassword/EditPhone/CheckCode | Verify/CheckCode/ResetPassword |
| Cookie `SAAS_DASHBOARD_LANG` | locale `en`/`ar` | language toggles | i18n init → `Accept-language` header |
| `localStorage.cart`, `order_bill`, `sessionStorage.pos_store` | POS (dead) | store/pos.ts | dead components |

Logout (`ProfileMenu.vue:74`) → `POST logout`. On success it toasts `res.data.message`, then calls `appAuth.logout()`, which clears the three localStorage keys, nulls the Authorization header and pushes `/auth/login`. On a 401 it also logs out locally. **There is no refresh endpoint**, so token lifetime is fully server-defined.

### 2.3 Error handling
`plugins/axios.ts` response interceptor (the identical request-error interceptor is effectively unused):
```js
if (error.response?.status == "401") { localStorage.setItem("lastPage", router.currentRoute.value.path); appAuth.logout(); }
if (error.response.status === 403) router.push("/402");          // "Access Denied" page
if (error.response.status == "402" || error.response.status == "429") router.replace("/403"); // "too many requests" page
return Promise.reject(error);
```
- `error.response.status` is read **without `?.`**, so on network or CORS errors the interceptor throws a TypeError. Screens then often crash on `e.response.data.message`.
  - **CORS must therefore be correct for the SPA origin(s):** `http://localhost:3030` in dev, and the Vercel domain.
  - Headers to allow: `Authorization`, `Accept-language`, `Content-Type`, plus `apiKey` from the Wathq bug.
- **401:** logout as above. Note that `login` itself returning 401 for bad credentials would trigger `logout()`, which only redirects to `/auth/login`, so that is harmless. The incomplete-registration case relies on reading `register_complete_step` and `token` from the error body, whatever the status.
- **403:** navigate to the access-denied page. Returning 403 for business-rule violations would therefore hijack navigation. Use 422 or 400 with `message` instead.
- **422 / 400:** no global handling. Screens show `err.response.data.message` in a toast, sometimes falling back to `messages`. **`errors` (field map) is never read.**
- **404 / 500:** a number of list/show/edit screens check `err.response.status == 404` → NotFound component, and `== 500` → BackError component. Many GETs have no `.catch` at all, so an error leaves the skeleton loader spinning forever.
- **Success toasts** use `res.data.message`. Components accept `message || messages`, and ActionMenu prefers `messages ?? message`.

### 2.4 Request encoding conventions (summary — detail per call in §3 / Part II)
- JSON bodies (axios default `application/json`) are used only by:
  - `login`
  - `update_lang` (`{locale}`)
  - `settings`
  - accept actions (`{status:"accepted"}`)
  - order status advance (`POST change_status/{id} {status}`)
  - V2 `PATCH own_products/{id}`
- Everything else is `FormData`: multipart with a boundary set by the browser.
- Repeated arrays are sent as indexed brackets (`category_ids[0]`, `ids[0]`, `permission_ids[0]`, `area[0][lat]`), never as `[]`. The V2 PATCH JSON uses real arrays.
- Spoofed verbs are sent as `_method=PUT|PATCH` in FD. Real verbs are also used: `DELETE` (ActionMenu, Deleter), `PATCH` (V2), `PUT` (dead OrderTable).
- Times are `hh:mm aa` (e.g. `09:30 AM`), dates `yyyy-MM-dd`. Dates in query strings come from BaseFilter's `setDateFilter`.

### 2.5 Response-type assumptions
- **Images** are absolute URLs used directly in `<img :src>`, either as a plain string (`image`, `avatar`, `logo`, `qr_code`) or as an object with `.media` (`image.media`, `main_image.media`, `images[].media`, `file.media`). The shape differs by resource, and blogs list vs show differ (see Part II).
- **Dates:**
  - Mostly server-formatted display strings rendered raw: `created_at`, `create_at`, `create_time`, `created_time`.
  - Contacts and tickets parse `created_at` / `read_at` with `new Date()`, so those need ISO-8601.
  - Holidays use `from_day` / `to_day` in `yyyy-MM-dd`.
- **Booleans:** `is_active`, `is_open`, `is_readed`, `is_ban`, `is_admin_active_user`, `has_pending_update` and `with_order` are read as booleans.
- **Numbers:** prices, totals and quantities must be numbers (`.toFixed`). `phone_number_limit` must be a number. `phone_complete_form` is expected without a leading `+`.
- **Translation objects:** `ar|en|urd: { name | title | desc | sub_title | job_title | tag | slug | nationality | currency | short_name }`.

---

## 3. API call inventory

The per-call inventory, with `file:line`, method, URL, request payload and every response field read, is in **Part II** (sections B of each scope). It contains about 600 call-site entries. This section adds the **core-layer** calls that sit outside those scopes. The consolidated, de-duplicated list is in §6.

| # | file:line | Client | Method + URL | Request | Response fields read / usage |
|---|---|---|---|---|---|
| C1 | `src/store/auth.ts:24` (called from `layouts/default/Default.vue:39` on mount) | axios | GET `profile` | — (skipped if no token) | `res.data.data` → `userData` (Navbar/ProfileMenu: `image ?? avatar` img src, `full_name`, `email`; tickets: `id`), `res.data.data.user_type` → `user_type` |
| C2 | `src/store/auth.ts:31` (DEAD, commented) | axios | GET `permission_not_paginated` | — | would be `data` = `{group: [actions]}` → `setRolesSettings` |
| C3 | `src/store/app.ts:36` (Default.vue route watcher; Navbar bell click; NotificationMenu infinite scroll) | axios | GET `notifications` | `params: {page}` (1, or next page) | `res.data.data[]` (list, appended on next page), **`res.data.unread_count`** (badge), `res.data.meta.last_page`, `res.data.meta.current_page`; item fields used by NotificationMenu/NotificationsCard: `id, title, body, is_readed, created_time, key (deal\|order\|contact\|ticket\|user\|product\|provider), key_id, sender_data{avatar,full_name}` |
| C4 | `src/layouts/default/Navbar.vue:55` | axios | POST `update_lang` | JSON `{ locale: <current locale BEFORE switching> }` (bug: sends old locale) | ignores body; on success flips cookie and `location.reload()` — failure = language can't be switched |
| C5 | `src/layouts/default/ProfileMenu.vue:75` | axios (explicit `baseURL: VITE_BASE_URL`) | POST `logout` | no body | `res.data.message` toast (after 400 ms); on `err.response.status == 401` still logs out locally |
| C6 | `src/views/Home.vue:166` | axios | GET `home` | none (the `date` filter is only pushed to the URL query) | `res.data.data` entries keyed `revenues`, `orders` → `.past_week`, `.this_week` (UI that renders them is commented out; only the request is live) |
| C7 | `src/layouts/default/Sidebar.vue:266` (DEAD, commented) | axios | GET `un-read-messages-count` | — | `res.data.data.un_read_replies` |
| C8–C15 | `src/store/pos.ts:77,89,99,112,132,166,173,187,207` (DEAD — store only used by unrouted/dead components) | axios | GET `pos/store/{id}/drivers`, `pos/customer?page&keyword`, `pos/all_customer`, `pos/all-data?store_id`, `pos/store/{id}/pos_settings`, `pos/store/{id}/surchare`, `pos/store/{id}/tax_rate`, `pos/store/{id}/delivery_area?lat&lng&sub_total`, `pos/{id}/tables` | as listed | `data[]{full_name}`, `meta`, `data.{categories,products,sub_categories}`, `data.{tax_rate,surcharge,tables,areas}`, `data.{min_order_price,delivery_price}`, `data.{tables,areas}` |
| C16 | `src/utils/fetchData.ts:5` | axios | GET `{url}` | passes 2nd arg as axios **config** | (no routed caller) |

---

## 4. Per-screen summary (live screens; full per-screen notes in Part II §C)

| Screen (route) | Business function | Calls (see §6 for shapes) |
|---|---|---|
| Default layout (all `/` routes) | Shell, profile header, notification bell, language toggle, logout | GET `profile`; GET `notifications?page`; POST `update_lang`; POST `logout` |
| Home `/` | Branding page | GET `home` |
| Login `/auth/login` | Phone/country/password sign-in | GET `countries` (BasePhone); POST `login` (JSON) |
| Register → Verify → Details | Provider self-registration (2 steps + OTP) | GET `countries`; POST `first_step_for_register`; POST `verify`; POST `resend_code`; POST `edit_number`; GET `category_tree`; GET `country/{id}/cities`; GET `city/{id}/districts`; POST `second_step_for_register` (Bearer register token) |
| Forgot → CheckCode → Reset | Password reset by OTP | POST `forgot_password`; POST `check_code`; POST `resend_code`; POST `reset_password` |
| Profile `/profile`, `/profile/provider`, `/profile/reset-password` | Edit account, store data, password | GET/POST `profile` (FD incl. `avatar` file); GET/POST `provider_data` (FD incl. `image` file, `category_ids[i]`, `is_open` 0/1); POST `edit_password`; GET `countries`, `cities-without-paginated` / `country/{id}/cities`, `city/{id}/districts`, `categories` |
| Products `/products`, `/products/pending`, `/products/rejected` | List own products by verification status | GET **V2** `own_products?keyword&category_ids[i]&verification_status&page`; DELETE **V1** `own_products/{id}` (Deleter); GET `categories` (filter tree) |
| Product form `/products/form[/:id]` | Create / edit own product, images | GET **V2** `own_products/{id}`; POST **V2** `own_products` (FD `images[i]` files…); PATCH **V2** `own_products/{id}` (JSON) or POST with `_method=PATCH` + `deleted_image_ids[i]`; GET `categories` |
| Product show `/products/show/:id` | Admin-style accept/refuse | GET `products/{id}`; POST `products/{id}/update-status` |
| Orders `/orders` | Incoming orders; filter; accept/advance/reject | GET `orders?from_date&to_date&pay_type&user_id&provider_id&status&page`; GET `provider_clients`; POST `change_status/{id}` JSON `{status}`; (reject FD `status`,`rejected_reason` — broken by FE bug) |
| Order detail `/orders/show/:id` | Timeline, items, totals, receipt PDF (jspdf client-side) | GET `orders/{id}` |
| Categories `/categories` | Browse platform categories | GET `categories?keyword&page` |
| Deals `/deals`, `/deals/:id/*` | RFQ deals: list, details, products, offers; accept/refuse | GET `deals?keyword&status&category_id&page`; GET `categories-without-paginated`; GET `deals/{id}`; POST `deals/{id}/update-status` (JSON accept / FD refuse+notes) |
| Notifications `/notifications`, `/notifications/show/:id` | List, open (marks read), delete | GET `notifications?page`; GET `notifications/{id}`; DELETE `notifications/{id}` (FD `id`) |
| Wallet `/wallet/*` | Transactions, charge, withdrawal | GET `all_transations?user_type&keyword&page`; POST `charge` (FD `amount`,`transaction_id`); POST `withdrawals` (FD `amount, bank_name, city, branch, account_number, iban`) |
| Tickets `/support-tickets[/show/:id]` | Support tickets with live replies | GET `tickets?page&keyword`; GET `tickets/{id}`; POST `tickets/{id}/reply` (FD `reply`); GET `close-ticket/{id}`; ticket-types CRUD (modal); socket `ticket-list:{userId}`, `ticket-details:{id}` |
| Other routed admin-copy screens | see §1.3 table | see §6 rows tagged company-A / company-B / auth-settings |

---

## 5. Realtime / push, i18n

**Realtime**
- socket.io-client is used only in `views/company/tickets/index.vue:105-199` and `tickets/Show.vue:16,50-66`. Every mount opens a new connection that is never disconnected:
  - Options: `transports:['websocket']`, infinite reconnection, `timeout:1000`.
  - Event `ticket-list:{appAuth.userData.id}`: the payload is only `console.log`-ed.
  - Event `ticket-details:{ticketId}`: the payload must include `replies[]`, with the same shape as the `tickets/{id}` replies (`{id, content, created_at, sender{id,image,full_name}}`), and `status`. It overwrites the on-screen thread.
  - `VITE_BASE_SOCKET_URL` is undefined in `.env`, so the client connects to the page origin. Keeping or replacing this is optional for "zero FE change", because the HTTP paths still work.
- `Default.vue:28,58` holds a commented `io(...)` / `setConnection()`. There is no Pusher, Laravel Echo, Firebase/FCM, SSE or service worker.
- Login hard-codes `device_token:"web"`, `type:"android"`, `guest_token:"web"`.
- Notifications are polled via `GET notifications` on every route change, which also refreshes `unread_count`.

**i18n**
- `plugins/i18n.ts` loads only `locales/en.json` and `locales/ar.json`. The locale comes from cookie `SAAS_DASHBOARD_LANG` (default `en`), with the same value as fallback. `App.vue` sets `document.body.dir="rtl"` for `ar`. Vuetify uses the vue-i18n adapter.
- `locales/en1.json`, `ar1.json` and `urd.json` are **never imported**. They are legacy restaurant-POS strings. Even so, forms send `urd[...]` fields (labelled "in Urdu").
- Switching language:
  - Navbar → `POST update_lang`, then cookie flip and full reload. A failing endpoint blocks the switch.
  - The auth Navbar flips the cookie without calling the API.
  - The new language reaches the API only through the `Accept-language` header, which is set once at boot.
- Server values that are used as i18n keys must keep their exact spelling: `STATUS.*`, `order_type.*`, `LABELS.{pay_type|is_payment}`, `rate.{provider|website}`, `ticketStatus` `opened|closed`. Full key analysis and en/ar gaps are in Part II §06-D: en has 151 keys that ar lacks, and ar has 8 that en lacks.

**Shared / duplicated code with the Vue Admin repo (`D:\Ewan-Vue-Admin\Ewan-Vue-Admin`)**
- Byte comparison of the 478 source files:
  - **370 are byte-identical** to the Admin repo.
  - **98 differ**.
  - **10 exist only here**: `components/filters/BaseTreeSelect.vue`, `views/company/products/pendingProducts.vue`, `rejectedProducts.vue`, and `views/company/wholesalers/{Form,Home,index,requests,Show}.vue` plus `wholesalers/show/{ProviderDetails,SellerDetails}.vue`.
- The largest divergences (diff lines) are:

  | File | Diff lines |
  |---|---|
  | `locales/ar.json` | 768 |
  | `products/index.vue` | 600 |
  | `styles/global-classes.scss` | 553 |
  | `users/show/UserDetails.vue` | 539 |
  | `products/Form.vue` | 538 |
  | `products/Show.vue` | 501 |
  | `orders/index.vue` | 430 |
  | `router/index.ts` | 418 |
  | `layouts/default/Sidebar.vue` | 360 |
  | `categories/Form.vue` | 287 |
  | `sliders/Form.vue` | 251 |
  | `features/Form.vue` | 248 |
  | `BaseTreeSelect.vue` | 232 |
  | `settings/web-settings/index.vue` | 213 |
  | `locales/en.json` | 160 |
  | `plugins/api.ts` | 46 |

- **Implication:** most screens, URLs and payload shapes are shared with the Admin portal (see the Admin-FE analysis doc in this folder, if present). The provider-specific deltas are:
  - products (V2 `own_products`);
  - orders (provider statuses);
  - the sidebar and router;
  - wholesalers;
  - auth/profile.
- The Admin and Provider backends expose the same resource names under `/api/admin` vs `/api/provider`, so .NET can share controllers and DTOs and route them under both prefixes.
- **Template leftovers:** the restaurant-POS template (menu-setup, store-setup, `store/pos.ts`, `types.d.ts`, `utils/create*.ts`, `public/static/*.json`, `public/tables|food-icons`), plus one Nuxt file (`components/deals/DealsProductCard.vue`).

---

## 6. Consolidated contract expectations (sorted by endpoint)

Generated by merging the section-E tables of all six scopes and de-duplicating by sort only. The same endpoint may appear once per scope that uses it, because those rows are the **union of fields** each scope reads, and the backend must satisfy all of them. Core-layer calls not in the scope tables are:
- `GET profile` / `GET notifications` (also in the scope rows);
- `POST update_lang` JSON `{locale}` → any 2xx;
- `POST logout` → `message`;
- `GET home` → `data.{revenues,orders}.{past_week,this_week}`.

### 6.a Endpoints exercised by live (routed) code

| # | Endpoint (METHOD path; base `{host}/api/provider/` unless ABS/V2) | Request | Response the FE needs | Scope notes |
|---|---|---|---|---|
| 1 | `GET about-content` (LIVE) |  | `data`: ARRAY ordered [visions, goals, strategies], each `{ar:{desc}, en:{desc}}`. | company-A |
| 2 | `POST about-content` (LIVE) | `data[visions|goals|strategies][ar|en][desc]` | `message`. | company-A |
| 3 | `GET about-hero-content` (LIVE) |  | `data[0]:{id, ar:{desc}, en:{desc}}`. | company-A |
| 4 | `POST about-hero-content` (LIVE) | `ar[desc]`, `en[desc]` | `message`. | company-A |
| 5 | `GET about-values` (LIVE) |  | `data[0..3]:{id, ar:{title}, en:{title}, image:{media}}`. | company-A |
| 6 | `POST about-values` (LIVE) | `data[0..3][image]` (token or ""), `data[0..3][ar|en][title]` | `message`. | company-A |
| 7 | `POST admins` / `POST admins/{id}` + `_method=PUT` (LIVE) | `full_name, email, phone, phone_code, role_id?, password?, image?(token)` | `message`. | company-A |
| 8 | `GET admins/{id}` (LIVE) |  | `data:{id, full_name, email, phone, country:{id, phone_code, phone_number_limit}, role:{id}|null, image|logo}`. | company-A |
| 9 | `DELETE admins/{id}` (LIVE, Deleter; multipart body `id`) |  | `message`, `data`. | company-A |
| 10 | `POST admins/{id}/toggle-active-user` + `_method=PATCH` (LIVE) |  | (nothing read on success); error `message`. | company-A |
| 11 | `GET admins?keyword=` (LIVE) |  | `data[]:{id, full_name, image, email, phone_complete_form (no leading +), is_admin_active_user:bool}`, `meta{last_page,current_page}`. | company-A |
| 12 | GET `all_transations` | q `user_type`, `keyword`, `page` | LIST rows `{object:{key_data:{full_name,avatar,phone}}, type, amount, balance_before, balance_after, currency, create_at, create_time}` | company-B |
| 13 | GET `api.wathq.sa/v1/exp/search/commercialregistrations?crEntityNumber=` (accidental relative) | headers apiKey/Authorization overridden | ignored — must NOT 401 | company-B |
| 14 | `POST banks` / `POST banks/{id}` + `_method=PUT` (LIVE) | `ar[name], en[name], urd[name]` | `message`. | company-A |
| 15 | `GET banks/{id}` (LIVE) |  | `data:{id, ar:{name}, en:{name}, urd:{name}}`. | company-A |
| 16 | `DELETE banks/{id}` (LIVE, ActionMenu) |  | `messages|message`. | company-A |
| 17 | `GET banks?page=` (LIVE) |  | `data[]:{id, name, image?, created_at?, ...DetailsCard fields}`, `meta`. | company-A |
| 18 | `GET blog-hero-content` (LIVE) | `data[0]:{id, ar:{desc}, en:{desc}}`.  `POST blog-hero-content` | `message`. | company-A |
| 19 | `POST blogs` / `POST blogs/{id}` + `_method=PUT` (LIVE) | `ar[title], en[title], ar[sub_title], en[sub_title], ar[desc], en[desc], image?(token)` | `message`. | company-A |
| 20 | `GET blogs/{id}` (LIVE) |  | `data:{id, ar:{title,sub_title,desc}, en:{title,sub_title,desc}, image (URL string)}`. | company-A |
| 21 | `DELETE blogs/{id}` (LIVE, ActionMenu) |  | `messages|message`. | company-A |
| 22 | `GET blogs?page=&keyword=` (LIVE) |  | `data[]:{id, name, image:{media}, ar:{title,desc}, en:{title,desc}}`, `meta`. | company-A |
| 23 | `POST brands` / `POST brands/{id}` + `_method=PUT` (LIVE) | `is_active(0/1), ar[name], en[name], urd[name], categories[i][category_id], image?(token)` | `message`. | company-A |
| 24 | `GET brands/{id}` (LIVE) |  | `data:{ar:{name}, en:{name}, urd:{name}, image, is_active, categories:[{id, parent:{id}}] (>=1 with parent)}`. | company-A |
| 25 | `DELETE brands/{id}` (LIVE) |  | `messages|message`. | company-A |
| 26 | `POST brands/{id}/toggle-active-item` + `_method=PATCH` (LIVE). |  |  + `_method=PATCH` (LIVE). | company-A |
| 27 | `GET brands?category_id=&keyword=&page=` (LIVE) |  | `data[]:{id, name, image, is_active:bool, created_at, categories:[{id,name}] (required)}`, `meta{last_page,total}`. | company-A |
| 28 | `POST cancel_reasons` / `POST cancel_reasons/{id}` + `_method=PUT` (LIVE) | `is_active(0/1), ar[title], en[title], urd[title], type` | `message`. | company-A |
| 29 | `GET cancel_reasons/{id}` (LIVE) |  | `data:{ar:{title}, en:{title}, urd:{title}, type, is_active}`; 404/500 handled. | company-A |
| 30 | `DELETE cancel_reasons/{id}` (LIVE) ; `POST cancel_reasons/{id}/toggle-active-item` + `_method=PATCH` (LIVE). |  |  (LIVE) ; `POST cancel_reasons/{id}/toggle-active-item` + `_method=PATCH` (LIVE). | company-A |
| 31 | `GET cancel_reasons?keyword=&type=&page=` (LIVE) |  | `data[]:{id, title, type:'order'|'story'|'deal', is_active, created_at, image?}`, `meta{last_page,total}`. | company-A |
| 32 | GET P/categories (base-filter tree / base-tree-select) | — | tree nodes (keys = category ids) | store/orders/products |
| 33 | `GET categories-without-paginated` (LIVE: brands form main select, deals filter) |  | `data[]:{id, name}`. | company-A |
| 34 | `GET categories-without-paginated?category_id={id|null}` (LIVE: brands form sub select) |  | `data[]:{id, name}`. | company-A |
| 35 | `POST categories/{id}/toggle-latest-category` | FormData `_method=PATCH` | 2xx | components |
| 36 | `GET categories?user_type=&keyword=&page=` (LIVE, provider read-only) |  | `data[]:{id, name, image}`, `meta`. (DEAD categories1 usage also reads `facility_type.name, parent.name, numb_children, created_at, is_active, is_latest`.) | company-A |
| 37 | GET `category_tree` | — (Bearer register token) | `data[] {id, label, children[] {id, label}}` | auth/profile/settings |
| 38 | POST `change-provider-status/{id}` | accept: JSON `{status:"accepted"}`; refuse: FD `status=refused`,`notes` | `data` = full provider resource (Show replaces object; lists read `data.status`); MSG | company-B |
| 39 | POST `change-user-status/{id}` | same shapes as above | `data` = full user resource (`status`…); MSG | company-B |
| 40 | POST P/change_status/{orderId} (advance) | JSON `{status: preparing | in_the_way | store/orders/products |
| 41 | POST P/change_status/{orderId} (reject/cancel; currently never sent due to FE bug) | FormData `status` = provider_reject | provider_cancel, `rejected_reason` | store/orders/products |
| 42 | POST `charge` | FD `amount`, `transaction_id` | MSG | company-B |
| 43 | POST `check_code` | FD `code`, `phone`, `country_id` | `message` / err `message` | auth/profile/settings |
| 44 | GET `cities` | `page`, `country_id`, `keyword` | `data[] {id, name, country{name}, is_active}`, `meta{last_page,total,...}` | auth/profile/settings |
| 45 | POST `cities` / POST `cities/{id}` (`_method=PUT`) | FD `ar[name]`, `en[name]`, `country_id` | `message` | auth/profile/settings |
| 46 | GET `cities-without-paginated` | — | `data[]` `{id,name}` | company-B |
| 47 | GET `cities-without-paginated` | — | `data[] {id, name}` | auth/profile/settings |
| 48 | GET `cities/{id}` | — | `data {id, ar{name}, en{name}, country{id}}` | auth/profile/settings |
| 49 | DELETE `cities/{id}` | — | `message` (or `messages`) | auth/profile/settings |
| 50 | GET `city/{cityId}/districts` | — | `data[] {id, name}` | auth/profile/settings |
| 51 | GET `close-ticket/{id}` | — | `data.status`; MSG | company-B |
| 52 | `POST contacts/{id}/reply` (LIVE) | FormData `reply` | `data.replies[]` (full updated contact). | company-A |
| 53 | `GET contacts/{id}?keyword=` (LIVE) |  | `data:{id, full_name, email, content, created_at (ISO), read_at (ISO|null), status, replies:[{id, content, created_at (display string)}] (required array)}`. | company-A |
| 54 | `GET contacts?page=&keyword=` (LIVE) |  | `data[]:{id, image, full_name, email, content, created_at (ISO), read_at (ISO|null)}`, `meta`. | company-A |
| 55 | GET `countries` | — | `data[]` `{id,phone_code,phone_number_limit}` | company-B |
| 56 | GET `countries` | none (selects/phone) or `page`, `keyword` (list) | `data[] {id, name, phone_code, flag, phone_number_limit, en{name,short_name,nationality,currency}, ar{...}}`, `meta` | auth/profile/settings |
| 57 | `GET countries` (LIVE, base-phone) |  | `data[]:{id, phone_code, phone_number_limit:number}`. | company-A |
| 58 | `GET countries` / `GET all_brandCountry` (via BasePhone url) | none | `data: [{ id, phone_code, … }]` | components |
| 59 | POST `countries` / POST `countries/{id}` (`_method=PUT`) | FD `ar | en[name]`, `ar | auth/profile/settings |
| 60 | GET `countries/{id}` | — | `data {id, ar/en{name,currency,nationality,short_name}, phone_code, flag{media}, phone_number_limit, national_id_limit, time_zone}` | auth/profile/settings |
| 61 | DELETE `countries/{id}` | — | `message`/`messages` | auth/profile/settings |
| 62 | GET `country/{countryId}/cities` | — | `data[] {id, name}` | auth/profile/settings |
| 63 | `GET deals/{id}` (LIVE) |  | `data:{id, status, serial_number, created_at, offers_count, total, sub_total, shipping_type, date, shipping_price, notes, user{full_name,email,created_at,facility_type{name}}, address{address,lat,lng}, products[{id,name,main_category{name},sub_category{name},price,quantity}], offers[{id,order_id,sub_total,date,user{full_name},pay_type,is_available_all}]}` (child-component fields from grep only — verify with the components/ agent). | company-A |
| 64 | `POST deals/{id}/update-status` | (a) FormData `status=refused`, `notes`; (b) JSON `{status:"accepted"}` | `data.status` ; error `message` | components |
| 65 | `POST deals/{id}/update-status` (LIVE) | multipart `status=refused`, `notes` OR JSON `{status:"accepted"}` | `data.status`; error `message`. | company-A |
| 66 | `GET deals?keyword=&status=&category_id=&page=` (LIVE) |  | `data[]` (DealsCard: `id, products_count, created_at, first_product{main_image,name}, sub_total, sub_categories[{id,name}], offers_count, status`), `meta`; 404/500 handled. | company-A |
| 67 | `POST delete_availability` | FormData `id` (=availability_id), `model` (e.g. `payment_availability`) | `message`/`messages` | components |
| 68 | `POST delete_ids` (MultiArchive) | FormData `model`, `ids[0..n]` | `message`; error `message` | components |
| 69 | GET `districts` | `page`, `city_id`, `keyword` | `data[] {id, name, city{name, country{name}}, is_active}`, `meta` | auth/profile/settings |
| 70 | POST `districts` / POST `districts/{id}` (`_method=PUT`) | FD `ar | en | auth/profile/settings |
| 71 | GET `districts-without-paginated[?city_id=]` | optional `city_id` (may be `null`) | `data[]` `{id,name}` | company-B |
| 72 | GET `districts/{id}` | — | `data {id, ar{name}, en{name}, urd{name}, city{id}}` | auth/profile/settings |
| 73 | DELETE `districts/{id}` | — | `message`/`messages` | auth/profile/settings |
| 74 | POST `districts/{id}/toggle-active-item` | FD `_method=PATCH` | 2xx; err `message`/`messages` | auth/profile/settings |
| 75 | POST `edit_number` | FD `phone`, `country_id`, `old_phone`, `old_country_id` | `message` | auth/profile/settings |
| 76 | POST `edit_password` | FD `old_password`, `password` | `message` | auth/profile/settings |
| 77 | `GET event-hero-content` (LIVE) | `data[0]:{id, ar:{desc}, en:{desc}}`.  `POST event-hero-content` | `message`. | company-A |
| 78 | `POST events` / `POST events/{id}` + `_method=PUT` (LIVE) | `ar[title], en[title], ar[desc], en[desc], main_image?(token), images[i]?, videos[i]?` | `message`. | company-A |
| 79 | `GET events/{id}` (LIVE) |  | `data:{id, ar:{title,desc}, en:{title,desc}, main_image:{media}, images:[{id, media}], videos:[{id, media}]}`. | company-A |
| 80 | `DELETE events/{id}` (LIVE). `POST events/{id}/toggle-active-item` (DEAD). |  |  (LIVE). `POST events/{id}/toggle-active-item` (DEAD). | company-A |
| 81 | `GET events?page=&keyword=` (LIVE) |  | `data[]:{id, main_image:{media}, ar:{title,desc}, en:{title,desc}}`, `meta`. | company-A |
| 82 | `POST facility-types` / `POST facility-types/{id}` + `_method=PUT` (LIVE) | `is_active(0/1), ar[name], en[name], urd[name], type, image?(token)` | `message`. | company-A |
| 83 | `GET facility-types/{id}` (LIVE) |  | `data:{ar:{name}, en:{name}, urd:{name}, type, image, ordering, is_active}`; 404/500. | company-A |
| 84 | `DELETE facility-types/{id}` (LIVE). `POST facility-types/{id}/toggle-active-item` + `_method=PATCH` (LIVE). |  |  (LIVE). `POST facility-types/{id}/toggle-active-item` + `_method=PATCH` (LIVE). | company-A |
| 85 | `GET facility-types?keyword=&type=&page=` (LIVE) |  | `data[]:{id, name, image, type:'provider'|'wholesale', is_active, created_at}`, `meta{last_page,total}`. | company-A |
| 86 | `POST features` / `POST features/{id}` + `_method=PUT` (LIVE) | `ar[name], en[name], urd[name]` | `message`. | company-A |
| 87 | `GET features/{id}` (LIVE) |  | `data:{id, ar:{name}, en:{name}, urd:{name}}`. | company-A |
| 88 | `DELETE features/{id}` (LIVE). `POST features/{id}/toggle-active-item` (DEAD). |  |  (LIVE). `POST features/{id}/toggle-active-item` (DEAD). | company-A |
| 89 | `POST features/{id}/toggle-active-item` | FormData `_method=PATCH` | 2xx | components |
| 90 | POST `features/{zoneId}/toggle-active-item` (zones card quirk) | toggle | MSG | company-B |
| 91 | `GET features?page=&country_id=` (LIVE) |  | `data[]:{id, name, ...}`, `meta`. | company-A |
| 92 | POST `first_step_for_register` | FD `email`(x2), `password`, `full_name`, `phone`, `country_id` | `message` | auth/profile/settings |
| 93 | POST `forgot_password` | FD `phone`, `country_id` | `message` | auth/profile/settings |
| 94 | GET `goals-and-service` | q `keyword` | LIST rows `{id, image{media}, name, ar{title,desc}, en{title,desc}}` | company-B |
| 95 | POST `goals-and-service` / `goals-and-service/{id}` (+PUT) | FD `image`(token, opt), `T{title}`, `T{desc}` (ar/en only) | MSG | company-B |
| 96 | GET `goals-and-service/{id}` | — | `{id, ar{title,desc}, en{title,desc}, image{media}}` | company-B |
| 97 | `GET governance-disclosure-and-orality` (LIVE) | `data[0]:{id, image:{media}, file:{media}}` (non-empty).  `POST` same | `message`. | company-A |
| 98 | `GET governance-policies-and-regulations` (LIVE) | `data[0]:{id, ar:{desc}, en:{desc}, image:{media}, file:{media}}`.  `POST` same | `message`. | company-A |
| 99 | `GET home-hero-point` (LIVE) | `data[0..2]:{id, ar:{title,desc}, en:{title,desc}, image:{media}}`.  `POST` | `message`. | company-A |
| 100 | `GET home-hero-section` (LIVE) | `data[0]:{id, ar:{title,desc}, en:{title,desc}, image:{media}}`.  `POST` | `message`. | company-A |
| 101 | `GET home-united-nations-goals-content` (LIVE) | `data[0]:{id, ar:{desc}, en:{desc}}`.  `POST` | `message`. | company-A |
| 102 | `GET https://maps.googleapis.com/maps/api/geocode/json` | `latlng`, `key` | `results[0].formatted_address` / `plus_code.compound_code` | components |
| 103 | `POST is_active/{id}` | FormData `model`, `is_active` (0/1), `_method=PUT` | 2xx; error `message`/`messages` | components |
| 104 | POST `is_active/{id}` (`_method=PUT`) | FD `model`, `is_active` 0/1 | (only from non-rendered switchers in this scope) | auth/profile/settings |
| 105 | `GET join-request?user_type=&keyword=&page=` (LIVE) |  | `data[]:{id, name, email, phone, work_place, id_card_number, id_card_resource, d_o_b, residence_place, annual_subscription_amount, created_at}`, `meta`. | company-A |
| 106 | GET `list/organizational_structure` | — | `data[]` `{id,name}` | company-B |
| 107 | POST `login` | JSON `phone`, `country_id`, `password`, `device_token`, `type`, `guest_token` | 2xx: `message`, `data{token, ...user}`; incomplete reg: non-2xx `{message, register_complete_step:1, token}` | auth/profile/settings |
| 108 | POST `logout` | — | `message`; 401 tolerated | auth/profile/settings |
| 109 | `POST members` / `POST members/{id}` + `_method=PUT` (LIVE) | `ar[name], en[name], ar[job_title], en[job_title]` | `message`. | company-A |
| 110 | `GET members/{id}` (LIVE) |  | `data:{id, ar:{name,job_title}, en:{name,job_title}}`. | company-A |
| 111 | `DELETE members/{id}` (LIVE, Deleter multipart `id`). `POST members/{id}/toggle-active-user` (DEAD). |  |  (LIVE, Deleter multipart `id`). `POST members/{id}/toggle-active-user` (DEAD). | company-A |
| 112 | `GET members?keyword=` (LIVE) |  | `data[]:{id, ar:{name,job_title}, en:{name,job_title}}`, `meta`. | company-A |
| 113 | GET `notifications` | q `page` | LIST rows `{id, sender_data{avatar,full_name}, title, body, is_readed(bool), created_at(str)}` | company-B |
| 114 | `DELETE notifications/{id}` | FormData `id` (body on DELETE) | `message`/`messages` | components |
| 115 | GET `notifications/{id}` | — | `{sender_data{avatar,full_name}, created_time, created_at, title, body, notify_type, notify_id, is_readed, read_at(date)}` | company-B |
| 116 | DELETE `notifications/{id}` | FD `id` | MSG | company-B |
| 117 | `GET notifications/{id}` (written `/notifications/{id}`) | — | `data: { id, title, body, is_readed, created_time, key (deal | components |
| 118 | GET P/orders | `?from_date&pay_type&user_id&provider_id&to_date&status&page` (all always present, "" when empty) | `data[]{id, client{id,full_name,avatar}, price_details{total_price,currency}, pay_type, is_payment, is_payment_trans, status, status_trans}`, `meta` | store/orders/products |
| 119 | GET P/orders/{id} | — | `data{id,status,desc_status_trans,pay_type,is_payment,order_status[]{key,icon,status:'done' | store/orders/products |
| 120 | GET `organizational-structure` | q `page`,`keyword` | LIST rows `{id, ar{name}, en{name}, parent{ar{name},en{name}}, image{media}}` | company-B |
| 121 | POST `organizational-structure` / `/{id}` (+PUT) | FD `T{name}`(ar/en), `parent_id`(opt), `image`(opt) | MSG | company-B |
| 122 | GET `organizational-structure/{id}` | — | `{id, ar{name}, en{name}, parent{id}, image{media}}` | company-B |
| 123 | DELETE `organizational-structure/{id}` | — | MSG | company-B |
| 124 | GET `our-service-hero-content` | — | `data` = ARRAY; `[0].{id, ar{desc}, en{desc}}` | company-B |
| 125 | POST `our-service-hero-content` | FD `ar[desc]`, `en[desc]` | MSG | company-B |
| 126 | GET V2/own_products | `?keyword&category_ids[i]&verification_status(verified | pending | store/orders/products |
| 127 | POST V2/own_products | FormData `images[i]` (files), `category_ids[i]`, `ar[desc]`,`en[desc]`,`ar[name]`,`en[name]`, `quantity`, `limit_num`, `price`, `code`, `offer_price`? | `data{verification_status}`, `message` | store/orders/products |
| 128 | GET V2/own_products/{id} | — | `data{id,name_ar,name_en,desc_ar,desc_en,code,media[]{image (URL basename = attachment id)},categories[]{id},product_details[]{id,quantity,price,limit_num,offer_price,size_id,color_id}}` | store/orders/products |
| 129 | PATCH V2/own_products/{id} | JSON `{category_ids[],ar{desc,name},en{desc,name},quantity,limit_num,price,code,offer_price?}` | `data{verification_status}`, `message` | store/orders/products |
| 130 | POST V2/own_products/{id} (`_method=PATCH`) | FormData as POST + `deleted_image_ids[i]` | `data{verification_status}`, `message` | store/orders/products |
| 131 | DELETE P/own_products/{id} (Deleter, V1 base!) | — | `message`/`messages` | store/orders/products |
| 132 | GET `pages` | `page`, `type` (about/privacy-policy/terms-conditions), `keyword` | `data[] {id, title, desc}`, `meta{last_page,total}` | auth/profile/settings |
| 133 | POST `pages` / POST `pages/{id}` (`_method=PUT`) | FD `type`, `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`, `ordering` | `message` | auth/profile/settings |
| 134 | GET `pages/{id}` | — | `data {ar{title,desc}, en{title,desc}, ordering}` | auth/profile/settings |
| 135 | DELETE `pages/{id}` | — | `message`/`messages` | auth/profile/settings |
| 136 | GET `permission_not_paginated` | — | `data` = object `{groupName: [{id,title}]}` | company-B |
| 137 | GET P/products/{id} | — | `data{id,name,status(pending | store/orders/products |
| 138 | POST P/products/{id}/update-status | JSON `{status:"accepted"}` OR FormData `status=refused`, `notes` | `data{status}`, `message`/`messages` | store/orders/products |
| 139 | GET `profile` | — | `data {full_name, email, phone, country{id, phone_code,...}, image?, avatar, user_type}` | auth/profile/settings |
| 140 | POST `profile` | FD `avatar`?(file), `full_name`, `phone`, `phone_code`, `email` | `message`, `data {full_name, email, phone, phone_code, avatar}` | auth/profile/settings |
| 141 | GET P/provider_clients (base-filter select) | — | client options (id,name) | store/orders/products |
| 142 | GET `provider_data` | — | `data {store_name, email, location_description, city{id}, district{id}, categories[]{id}, phone, country{id, phone_code}, is_open(bool), image?, avatar}` | auth/profile/settings |
| 143 | POST `provider_data` | FD `image`?(file), `store_name`, `location_description`, `email`, `city_id`, `district_id`, `category_ids[i]`, `phone`, `phone_code`, `country_id`, `is_open` 0/1 | `message`, `data {store_name, email, location_description, city{id}, district{id}, category{id}?, phone, country{id}, avatar, is_open}` | auth/profile/settings |
| 144 | GET `providers` | q `status` (`""` or `pending`), `keyword`, `page` | LIST rows `{id, full_name, image, company{name}, phone_code, phone, account_verification, is_admin_active_user, status}` | company-B |
| 145 | POST `providers` / `providers/{id}` (+PUT) | FD `image`(opt), `facility_type_id`, `categories[i][category_id]`, `lat`, `lng`, `location`(opt), `phone`, `phone_code`, `full_name`, `name`, `email`, `commercial_registration_date`, `commercial_registration_number`, `company_phone`(opt), `whats`(opt), `password`(create) | MSG | company-B |
| 146 | GET `providers-without-paginated` | — | `data[]` `{id, name ?? full_name}` | company-B |
| 147 | GET `providers/{id}` | — | `{id, full_name, status, notes, created_at, account_verification, is_admin_active_user, image, phone, phone_complete_form, country{phone_code,phone_number_limit}, categories[{id,name}], commercial_registration_number, commercial_registration_date, company{name,email,whats,lat,lng,company_phone,location,facility_type{id}}}` | company-B |
| 148 | DELETE `providers/{id}` | FD `id` | MSG | company-B |
| 149 | POST `providers/{id}/toggle-active-user` | toggle | MSG | company-B |
| 150 | GET `reports` | (none; FE never sends date) | `data.{revenues,orders,wholesale_users,providers,stories,deals,joining_requests,contacts}.{past_week,this_week}` + `data.total_sales_count[]`, `data.total_sales_values[]` each `{title\|name\|time, avg\|rate_avg\|values}` | company-B |
| 151 | POST `resend_code` | FD `phone`, `country_id` | `message`, `data{token}` (register flow reads it) | auth/profile/settings |
| 152 | POST `reset_password` | FD `phone`, `password`, `country_id`, `code` | `message` | auth/profile/settings |
| 153 | `POST restore_ids` (MultiArchive) | FormData `model`, `_method=PUT`, `ids[0..n]` | `message` | components |
| 154 | GET `review_questions` | q `keyword`, `type`, `page` | LIST rows `{id, title, type(provider\|website), is_active, created_at, image?}`; meta.total | company-B |
| 155 | POST `review_questions` / `review_questions/{id}` (+PUT) | FD `is_active` 0/1, `T{title}`, `type` | MSG | company-B |
| 156 | GET `review_questions/{id}` | — | `{ar,en,urd:{name}, type, is_active}` (NB reads `name`) | company-B |
| 157 | DELETE `review_questions/{id}` | — | MSG | company-B |
| 158 | POST `review_questions/{id}/toggle-active-item` | toggle | MSG | company-B |
| 159 | GET `role` | (none) | LIST rows `{id,name}` | company-B |
| 160 | POST `role` / `role/{id}` (+PUT) | FD `ar[name]`, `en[name]`, `permission_ids[i]` | MSG | company-B |
| 161 | `GET role-names` (LIVE, admins form) |  | `data[]:{id, name}`. | company-A |
| 162 | GET `role/{id}` | — | `{id, ar{name}, en{name}, permission[{id}]}` | company-B |
| 163 | DELETE `role/{id}` | FD `id` | MSG | company-B |
| 164 | POST `second_step_for_register` | FD `store_name`, `location_description`, `email`, `country_id`(x2), `city_id`, `district_id`, `phone`, `category_ids[i]`; header Bearer register token | `message` | auth/profile/settings |
| 165 | DELETE `services/{id}` | — | MSG | company-B |
| 166 | GET `settings` | — | `data[] {key, value}` (or null) | auth/profile/settings |
| 167 | POST `settings` | JSON `{email, phone, locationInformation_en, locationInformation_ar, facebook, linkedin, x, instagram, whatsapp, ...}` | `message` | auth/profile/settings |
| 168 | GET `shipping_companies` | q `page` | LIST rows `{id,name,image(url),is_active}` | company-B |
| 169 | POST `shipping_companies` / `/{id}` (+PUT) | FD `T{name}`, `price`, `image[media]`(opt) | MSG | company-B |
| 170 | GET `shipping_companies/{id}` | — | `{id, ar,en,urd:{name}, price, image(url)}` | company-B |
| 171 | POST `shipping_companies/{id}/toggle-active-item` | toggle | MSG | company-B |
| 172 | GET `sizes` | q `page` | LIST rows `{id,name,tag,image?,created_at?}` | company-B |
| 173 | POST `sizes` / `sizes/{id}` (+PUT) | FD `T{name}`, `T{tag}` | MSG | company-B |
| 174 | GET `sizes/{id}` | — | `{id, ar,en,urd:{name,tag}}` | company-B |
| 175 | DELETE `sizes/{id}` | — | MSG | company-B |
| 176 | GET `slider` | q `page` | LIST rows `{id,name,image(url),is_active,created_at}` | company-B |
| 177 | DELETE `slider/{id}` | — | MSG | company-B |
| 178 | POST `sliders` / `sliders/{id}` (+PUT) | FD `T{name}`, `type`, `image`(opt) | MSG | company-B |
| 179 | GET `sliders/{id}` | — | `{id, ar,en,urd:{name}, type, image(url)}` | company-B |
| 180 | POST `sliders/{id}/toggle-active-item` | toggle | MSG | company-B |
| 181 | GET `stories` | q `keyword`, `provider_id`, `status`(pending\|active\|refused\|""), `page` | LIST + top-level `pending_stories`, `canceled_stories`, `active_stories`; rows `{id, status, quantity, price, price_before_discount, discount, product{name,main_image,main_category{name},sub_category{name}}, provider{id,full_name,facility_type{name}}}` | company-B |
| 182 | GET `stories/{id}` | — | `{id,status,notes,price,discount,price_before_discount,enquiries_count,views_count,likes_count,orders_count, product{name,desc,main_image,images[{media}],features[{id,name,value}]}}` | company-B |
| 183 | POST `stories/{id}/update-status` | accept JSON `{status:"accepted"}`; refuse FD `status=refused`,`notes` | `data.status`; MSG | company-B |
| 184 | GET `story_themes` | q `page` | LIST rows `{id,name,image(url),is_active,created_at}` | company-B |
| 185 | POST `story_themes` / `/{id}` (+PUT) | FD `T{name}`, `image`(opt) | MSG | company-B |
| 186 | GET `story_themes/{id}` | — | `{id, ar,en,urd:{name}, image(url)}` | company-B |
| 187 | DELETE `story_themes/{id}` | — | MSG | company-B |
| 188 | POST `story_themes/{id}/toggle-active-item` | toggle | MSG | company-B |
| 189 | socket.io `ticket-list:{userId}`, `ticket-details:{ticketId}` | — | details payload `{replies[], status}` | company-B |
| 190 | GET `ticket-types` | q `page` (from `page_num`) | LIST rows `{id, title, ar{title}, en{title}, urd{title}}` | company-B |
| 191 | POST `ticket-types` / `/{id}` (+PUT) | FD `type=about`, `T{title}` | MSG | company-B |
| 192 | DELETE `ticket-types/{id}` | — | MSG | company-B |
| 193 | GET `tickets` | q `page`, `keyword` | LIST rows `{id, ticket_number, status(opened\|closed), created_at(ISO), unread_messages, ticket_type{title}, user{image,full_name,facility_type{name}}}` | company-B |
| 194 | GET `tickets/{id}` | q `keyword=` | `{id,ticket_number,status,phone,created_at,content,ticket_type{title},user{id,full_name,email,image,phone_code,phone},replies[{id,content,created_at,sender{id,image,full_name}}]}` | company-B |
| 195 | POST `tickets/{id}/reply` | FD `reply` | `data` = reply `{id,content,created_at,sender{id,image,full_name}}` | company-B |
| 196 | GET `united-nations-goals` | q `keyword`, `page` | LIST rows `{id, ar{title,desc}, en{title,desc}, image{media}, background}` | company-B |
| 197 | POST `united-nations-goals` / `/{id}` (+PUT) | FD `image`(opt), `ar[title]`,`en[title]`, `background`, `ar[desc]`,`en[desc]` | MSG | company-B |
| 198 | GET `united-nations-goals/{id}` | — | `{id, ar{title,desc}, en{title,desc}, image{media}, background}` | company-B |
| 199 | DELETE `united-nations-goals/{id}` | FD `id` | MSG | company-B |
| 200 | GET `users` | q `user_type`, `keyword`, `page` | LIST rows `{id, full_name, image, email, phone_code, phone, is_admin_active_user, is_ban}` | company-B |
| 201 | POST `users` / `users/{id}` (+PUT) | FD `image`(opt), `full_name`, `phone`, `phone_code`, `email`, `user_type=user`, `password`(create) | MSG | company-B |
| 202 | GET `users/{id}` | — | `{id, full_name, email, phone, phone_complete_form, country{name,phone_code,phone_number_limit}, image\|logo, status, created_at, is_admin_active_user, is_ban, company{lat,lng}?}` | company-B |
| 203 | DELETE `users/{id}` | FD `id` | MSG | company-B |
| 204 | POST `users/{id}/toggle-active-user`, `users/{id}/toggle-ban-user` | toggle | MSG | company-B |
| 205 | POST `verify` | FD `code`, `phone`, `country_id` | `message`, `data{token}` | auth/profile/settings |
| 206 | POST `withdrawals` | FD `amount`, `bank_name`, `city`, `branch`, `account_number`, `iban` | MSG | company-B |
| 207 | GET `zones` | q `city_id`, `district_id`, `page` | LIST rows `{id,name,is_active,postal_code,city{name},district{name}}` | company-B |
| 208 | POST `zones` / `zones/{id}` (+PUT) | FD `lng`,`lat`,`location`,`T{name}`,`postal_code`,`city_id`,`district_id`,`is_active` 0/1, `area[i][lat]`,`area[i][lng]` (closed ring) | MSG | company-B |
| 209 | GET `zones/{id}` | — | `{is_active, ar,en,urd:{name}, city{id}, district{id}, location, lat, lng, area{coordinates:[[[lng,lat],...]]}}` | company-B |
| 210 | DELETE `zones/{id}` | — | MSG | company-B |
| 211 | `POST {activate/url}` (GlobalSwitcher mode A; e.g. `admins/{id}/toggle-active-user`, `providers/{id}/toggle-active-user`, `products/{id}/toggle-active-product`, `districts/{id}/toggle-active-item`) | FormData `_method=PATCH` (or caller `method`) — **no value** | 2xx; on error `message` (or `messages`) | components |
| 212 | `GET {caller url}` (inputs/BaseSelect, optional `baseUrl`) | none | `data: [{ id, name or [optionLabel], …}]` | components |
| 213 | `GET {caller url}` (inputs/BaseTreeSelect) | none | `data: [{ id, name/[optionLabel], sub_categories? / children? (recursive) }]` | components |
| 214 | `GET {item.url}` (filters/BaseSelect) | none | `data: [{ id, name or full_name }]` | components |
| 215 | `GET {item.url}` (filters/BaseTreeSelect) | none | `data: [{ id, name/[optionLabel], sub_categories?/children? }]` | components |
| 216 | `DELETE {name}/{id}` (ActionMenu; e.g. `pages/{id}`, `faq/{id}`, `package/{id}`, `product/{id}`, `food_icon/{id}`, `item_discount/{id}`, `countries/{id}`, …) | none | `messages` or `message` | components |
| 217 | `GET {secondUrl}{parentId}[?product_id=]` (BaseCheckbox) | query `product_id` on menu-items routes | `data: [{ id, name, image }]` | components |
| 218 | `{method} {url}` (Deleter; default POST) | FormData `id`, optional `model` | `message` or `messages`; optional `data` | components |
| 219 | `POST {url}` (Restore; e.g. `faq/restore/{id}`, `product/restore/{id}`, `food_icon/restore/{id}`) | FormData `_method=PUT` | `message` | components |
| 220 | `POST {url}` (Switcher; e.g. `users/{id}/toggle-ban-user`) | FormData `_method=PUT`, `{name}=0 | 1`, `ban_reason` (when is_ban→1) | components |
| 221 | POST ABS `{host}/api/general/attachments` | FD `file`, `model` (goals, shipping_companies, sliders, org_structures, story_themes, users, categories), `attachment_type=image` | `data` = opaque token/path later posted back as `image`/`image[media]` | company-B |
| 222 | `POST {host}/api/general/attachments` (BaseFile default; overridable) | multipart `file`, `model`, `attachment_type` | `data` (attachment identifier the form will submit); error `message` | components |
| 223 | `POST {host}/api/general/attachments` (LIVE, via BaseFile) | FormData `file` (single), `model` (`contents|users|blogs|brands|events|facility_types|categories|blog_sections`), `attachment_type` (`image|file`) | `data` = opaque value (string token/path) echoed back later as the resource's image/file field; `message` on error. | company-A |
| 224 | POST `{host}/api/general/attachments` (VITE_GENERAL_URL + "/general") | FD `file`, `model` ("countries"), `attachment_type` ("image") | `data` = stored file identifier (sent back as `flag[media]`); `message` on error | auth/profile/settings |
| 225 | `DELETE {host}/api/general/attachments/{id}` (BaseFileMulti via Deleter) | FormData `id` | `message`/`messages` | components |
| 226 | `DELETE {host}/api/general/attachments/{id}` (LIVE, events form existing media) | multipart body `id` | `message`. | company-A |
| 227 | GET ABS `{host}/api/general/facility-type-categories/{facilityTypeId\|null}` | — | `data[]` `{id,name}` | company-B |
| 228 | GET ABS `{host}/api/general/facility-types?type=provider` | — | `data[]` `{id,name}` | company-B |
| 229 | `POST {host}/api/general/multi-attachments` | multipart `data[i][file]`, `data[i][model]`, `data[i][attachment_type]` | `data: [...]` (array of attachment identifiers) | components |
| 230 | `POST {host}/api/general/multi-attachments` (LIVE, events form) | FormData `data[i][file]`, `data[i][model]`=`events`, `data[i][attachment_type]` (`image|file`) | `data` = array (items later sent as `images[i]` / `videos[i]`). | company-A |

#### 6.b Endpoints used ONLY by dead / unrouted code (keep only if another client needs them)

| # | Endpoint | Request | Response | Scope notes |
|---|---|---|---|---|
| 1 | `GET` *(bare base, url=undefined)* | — | (bogus) | components |
| 2 | GET `aggregator_payment_method` | — | `data[]` `{id, is_active, type, availability[]: AV}` | menu-setup |
| 3 | GET `aggregators_visibility` | `id` (entity id or ""), `type` ∈ `item_modifiers | modifiers | menu-setup |
| 4 | GET P/all_area [U] | `?store_id` | `data[]{id,name}` | store/orders/products |
| 5 | GET P/all_brandCity/{countryId} [U] | — | `data[]` select options (id,name) | store/orders/products |
| 6 | GET P/all_brandCountry [U] (base-select / base-phone url) | — | options; for base-phone also phone code data | store/orders/products |
| 7 | GET `all_category` | — | `data[]` `{id, name}` (index.vue reads `res.data.data` as well as `res.data.data[0].id`) | menu-setup |
| 8 | GET P/all_category [U] | — | `data[]` categories (id + name for base-checkbox) | store/orders/products |
| 9 | GET P/all_franchise_group [U] | — | options (id,name) | store/orders/products |
| 10 | GET `all_modifier` | — | `data[]` `{id, name}` | menu-setup |
| 11 | GET `all_sub_category/{categoryId}` | — | `data[]` `{id, name, availability_days{from_day, to_day, from_time "hh:mm AM", to_time, is_available_24h, available_at (JSON string of day codes)}}` | menu-setup |
| 12 | GET `all_unit` | — | `data[]` `{id, name}` | menu-setup |
| 13 | POST P/area [U] | FormData `name`, `is_active`=1, `store_id` | `message` | store/orders/products |
| 14 | GET `availabilities` | — | `data[]` `{id, name (or full_name), type}` (type echoed as `availability_type`) | menu-setup |
| 15 | POST P/available_order_type [U] | FormData `has_pos` 1/0, `has_online` 1/0, `pos_order_type`=JSON string `{type:bool}`, `online_order_type`=JSON string `{web_*:bool,app_*:bool}`, `store_id` | `message` | store/orders/products |
| 16 | GET P/available_order_type/{storeId} [U] | — | `data{id,has_pos:bool,has_online:bool}` | store/orders/products |
| 17 | `POST banks/{id}/toggle-active-item` (DEAD). |  |  (DEAD). | company-A |
| 18 | POST P/cancel_subscription/{subscriptionId} [U] | no body | `data`, `message` | store/orders/products |
| 19 | GET `categories` (unrouted) | q `category_id`, `keyword`, `page` | LIST `{id,image,name,facility_type{name},parent{name},numb_children,created_at,is_active,is_latest}` | company-B |
| 20 | POST `categories` / `categories/{id}` (+PUT) (unrouted) | FD `parent_id`(create), `is_active` 0/1, `T{name}`, `image` | MSG | company-B |
| 21 | `POST categories` / `categories/{id}` PUT, `GET categories/{id}`, `DELETE categories/{id}`, `POST categories/{id}/toggle-active-item`, `POST categories/{id}/toggle-latest-category` (all DEAD). |  |  PUT, `GET categories/{id}`, `DELETE categories/{id}`, `POST categories/{id}/toggle-active-item`, `POST categories/{id}/toggle-latest-category` (all DEAD). | company-A |
| 22 | GET `categories-without-paginated` (unrouted) | — | `data[]` `{id,name}` | company-B |
| 23 | GET `categories/{id}` (unrouted) | — | `{ar,en,urd:{name}, parent{id}, image, ordering, is_active}` | company-B |
| 24 | DELETE `categories/{id}` (unrouted) | — | MSG | company-B |
| 25 | POST `categories/{id}/toggle-active-item`, `categories/{id}/toggle-latest-category` (unrouted) | toggle | MSG | company-B |
| 26 | POST P/central_kitchen [U] | FormData `store_as_central_kitchen` 1/0, `store_id` | `data{store_as_central_kitchen}`, `message` | store/orders/products |
| 27 | GET P/central_kitchen/{storeId} [U] | — | `data` nullable `{store_as_central_kitchen:bool}` | store/orders/products |
| 28 | `POST change-user-status/{id}` (DEAD; categories/index, joins/index) | `status=refused&notes` (multipart) or JSON `{status:'accepted'}` | `data.status`. | company-A |
| 29 | `GET close-contact/{id}` (DEAD) |  | `message`, `data.status`. | company-A |
| 30 | POST `delete_availability` | FD `id` (pivot/price row id), `model` ∈ `discount_availability, modifier_availability, sub_mod_availability, order_availability, surcharge_availability, tax_rate_availability, payment_availability, item_modifier_pricing, product_prices, combo_prices` | `message`, `data` | menu-setup |
| 31 | `DELETE delete_blog_section/{id}` (DEAD). |  |  (DEAD). | company-A |
| 32 | POST `delete_ids` | FD `model` ∈ `item_discounts, item_modifiers, products, sub_modifiers, order_discounts`, `ids[i]` | `message` | menu-setup |
| 33 | `POST delete_product_deal/{id}` | — | `message` | components |
| 34 | GET `delivery_area/trashed` (unrouted) | q `page`,`keyword` | LIST | company-B |
| 35 | `GET facility-types-without-paginated` (DEAD). |  |  (DEAD). | company-A |
| 36 | GET `food_icon` | `page` | `data[]` `{id, image (URL), ar{name,desc}, en{name,desc}, is_active}`, `meta{total,last_page}` | menu-setup |
| 37 | POST `food_icon` / `food_icon/{id}` (`_method=PUT`) | FD `is_active` bool01, `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]` (HTML), `image` (attachment ref, optional on edit) | `message` (i18n key or text), `data` = food icon row | menu-setup |
| 38 | POST `food_icon/restore/{id}` | FD `_method=PUT` | `message` | menu-setup |
| 39 | (Restore) P/food_icon/restore/{id} [U, copy] | per Restore component | — | store/orders/products |
| 40 | GET `food_icon/trashed` | `page` | `data[]` row + `deleted_at` (string), `meta.total` | menu-setup |
| 41 | GET P/food_icon/trashed [U, copy] | `?page` | `data[]{id,image,ar{name,desc},en{name,desc},deleted_at}`, `meta` | store/orders/products |
| 42 | DELETE `food_icon/{id}` | — | `message`/`messages` | menu-setup |
| 43 | POST `franchise_group` / `franchise_group/{id}` (DEAD) | FD `is_active`, `ordering`, `ar[name]`, `en[name]` | `data` with `ar/en.name` | menu-setup |
| 44 | GET `franchise_group/trashed` (DEAD) | — | `data[]`, `meta` | menu-setup |
| 45 | GET P/get_categories_features [D] (apiV1) | `category_ids[i]` | `data{sizes[]{id,name},colors[]{id,name}}` | store/orders/products |
| 46 | POST P/holiday ; POST P/holiday/{id} (`_method=PUT`) [U] | FormData `is_active` 1/0, `ar[name]`, `en[name]`, `from_day`, `to_day` (yyyy-MM-dd), `store_id` | `data` = full holiday row, `message` | store/orders/products |
| 47 | GET P/holiday [U] | `?store_id&page` | `data[]{id,ar{name},en{name},from_day:'yyyy-MM-dd',to_day,is_active:bool}`, `meta` | store/orders/products |
| 48 | DELETE P/holiday/{id} [U] | — | `messages` (FE reads plural) | store/orders/products |
| 49 | `POST import_sub_category` (DEAD) |  | `subCategory_file` (raw file). | company-A |
| 50 | POST `import_sub_category` (unreachable) | FD `subCategory_file` (File) | MSG | company-B |
| 51 | POST P/integration_setting [U] | FormData `integration_setting[i][is_active]` 1/0 + optional `[brand_id]`,`[vendor_branch_id]`,`[branch_id]`,`[type]`,`[id]`; `store_id` | `message` | store/orders/products |
| 52 | POST `is_active/{id}` | FD `model` ∈ `food_icons, item_discounts, item_modifiers, products, sub_modifiers, order_discounts, payment_methods`, `is_active` bool01, `_method=PUT` | 2xx (message unused); error `message`/`messages` | menu-setup |
| 53 | POST P/is_active/{id} (GlobalSwitcher, model=holidays) [U] | FormData `model=holidays`, `is_active` 1/0, `_method=PUT` | per GlobalSwitcher | store/orders/products |
| 54 | GET `item_discount` | `keyword`, `is_active` (1/0/""), `amount_type` (value/percentage/""), `page` | `data[]` `{id, name, amount_value, amount_type, is_active}`, `meta{last_page,total}` | menu-setup |
| 55 | POST `item_discount` / `item_discount/{id}` (`_method=PUT`) | FD `from_day`, `from_time`, `to_day`, `to_time`, `ar[name]`, `en[name]`, `is_active`, `have_surcharge`, `amount_type`, `amount_value`, `products[i]`, AV-in, `order_type` (JSON map), `order_type_aggregators` (JSON map) | `message` | menu-setup |
| 56 | POST `item_discount/restore/{id}` | `_method=PUT` | `message` | menu-setup |
| 57 | GET `item_discount/trashed` | `keyword`, `is_active`, `amount_type`, `page` | `data[]` + `deleted_at`, `added_by{full_name}`; `meta.total` | menu-setup |
| 58 | DELETE `item_discount/{id}` | — | `message`/`messages` | menu-setup |
| 59 | GET `item_discount/{id}` | — | `data{ar{name}, en{name}, is_active, have_surcharge, amount_type, amount_value, products[]{id}, from_day, to_day, from_time, to_time, availability[]: AV (availability non-null)}` | menu-setup |
| 60 | GET `item_lists` | `type=products`, `id` (edit only) | `data[]` of `{type, value}` with types `visibility` (map), `aggregator_visibility` (map), `categories` (`[{id,name}]`), `foodIcons` (`[{id,name,image}]`), `taxRates` (unused) | menu-setup |
| 61 | GET `item_modifier` | `keyword`, `page` | `data[]` `{id, name, modifier{name}, sub_modifier{name}, is_active}`, `meta` | menu-setup |
| 62 | POST `item_modifier` / `item_modifier/{id}` (`_method=PUT`) | FD `is_mandatory_price`, `is_active`, `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, `visibility` (JSON map), `aggregators_visibility` (JSON map), `modifier_id`, `sub_modifier_id`, `prices[i][type | availability_type | menu-setup |
| 63 | GET `item_modifier/excel-export` | — | binary file (blob) | menu-setup |
| 64 | POST `item_modifier/excel-import` | FD `file` | `message` | menu-setup |
| 65 | GET `item_modifier/excel-template` | — | binary file | menu-setup |
| 66 | POST `item_modifier/restore/{id}` | `_method=PUT` | `message` | menu-setup |
| 67 | GET `item_modifier/trashed` | `page`, `keyword` | `data[]` + `deleted_at`, `added_by{full_name}`; `meta.total` | menu-setup |
| 68 | DELETE `item_modifier/{id}` | — | `message`/`messages` | menu-setup |
| 69 | GET `item_modifier/{id}` | — | `data{ar{name,desc}, en{name,desc}, modifier{id}, sub_modifier{id}, is_active, is_mandatory_price, prices[]{id,type,availability_type,price,availability{id,name,complete_name}}, aggregators_prices[] same}` | menu-setup |
| 70 | `DELETE joins/{id}` , `POST joins/{id}/toggle-active-user`, `POST joins/{id}/toggle-ban-user` (DEAD). |  | , `POST joins/{id}/toggle-active-user`, `POST joins/{id}/toggle-ban-user` (DEAD). | company-A |
| 71 | POST P/kot ; POST P/kot/{kotId} (`_method=PUT`) [U] | FormData `is_active` 1/0, `ar[name]`,`en[name]`,`ar[desc]`,`en[desc]`, `printer_id`, `store_id`, `products[i]` | `message` | store/orders/products |
| 72 | GET P/kot [U] | (no params) | `data[]` kot cards, `meta{total}` | store/orders/products |
| 73 | GET P/kot/trashed [U] | `?page&keyword` | `data[]`, `meta` | store/orders/products |
| 74 | GET P/kot/{kotId} [U] | — | `data{ar{name,desc},en{name,desc},printer{id},is_active,products[]{id}}` | store/orders/products |
| 75 | GET P/loyal_program/{id} [U, copy] | `?keyword&page` | `data{id,[locale]{name},...}`, `meta` | store/orders/products |
| 76 | GET `modifier` | `page`, `keyword` | `data[]` (card missing — unknown), `meta` | menu-setup |
| 77 | POST `modifier` / `modifier/{id}` (`_method=PUT`) | FD `is_active`, `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`, `visibility`, `aggregators_visibility` (JSON maps), AV-in, `products[i]` | `message` | menu-setup |
| 78 | GET `modifier/excel-export` / `modifier/excel-template` | — | blob | menu-setup |
| 79 | POST `modifier/excel-import` | FD `file` | `message` | menu-setup |
| 80 | GET `modifier/trashed` | `keyword`, `page` | `data[]`, `meta` | menu-setup |
| 81 | GET `modifier/{id}` | — | `data{ar{name,desc}, en{name,desc}, is_active, products[]{id}, availability[]: AV (uses complete_name only)}` | menu-setup |
| 82 | GET `modifier/{id}/sub_modifier` | — | `data[]` `{id, name}` | menu-setup |
| 83 | GET `online_order_type` | `id`, `type=order_discounts` | `data` = map with keys prefixed `web_` / `app_` | menu-setup |
| 84 | GET P/online_order_type [U] | `?id={availableOrderTypeId}&type=store_settings` | `data` object map `{web_xxx:bool, app_xxx:bool}` | store/orders/products |
| 85 | `POST order/{id}/change_status` | FormData `status=admin_rejected`, `_method=PUT`, `rejected_reason` | `message`, `data.status` | components |
| 86 | `PUT order/{id}/change_status` | JSON `{ status: "admin_accept" }` | `message`, `data.status`; error `message` | components |
| 87 | PUT P/order/{id}/change_status [D] | JSON `{status: admin_*}` | `data`, `message` | store/orders/products |
| 88 | GET `order_discount` | `keyword`, `is_active`, `amount_type`, `page` | `data[]` `{id, name, code, amount_value, amount_type, currency, is_active}`, `meta` | menu-setup |
| 89 | POST `order_discount` / `order_discount/{id}` (`_method=PUT`) | FD `from_day`, `from_time`, `to_day`, `to_time`, `ar[name]`, `en[name]`, `code`, `limit_per_user`, `max_number_of_used`, `min_order_cost`, `user_type` (employee/client), `is_active`, `have_surcharge`, `auto_apply_discount`, `amount_type`, `amount_value`, `max_value` (percentage only), AV-in, `has_pos`, `has_online`, `pos_order_type` (JSON map), `online_order_type` (JSON map) | `message` | menu-setup |
| 90 | POST `order_discount/restore/{id}` | `_method=PUT` | `message` | menu-setup |
| 91 | GET `order_discount/trashed` | `keyword`, `is_active`, `amount_type`, `page` | `data[]` + `currency`, `deleted_at`, `added_by{full_name}`; `meta.total` | menu-setup |
| 92 | DELETE `order_discount/{id}` | — | `message`/`messages` | menu-setup |
| 93 | GET `order_discount/{id}` | — | `data{ar{name}, en{name}, code, limit_per_user, max_number_of_used, min_order_cost, user_type, is_active, max_value, have_surcharge, auto_apply_discount, amount_type, amount_value, from_day, to_day, from_time, to_time, availability[]: AV, has_pos, has_online}` | menu-setup |
| 94 | GET `order_type_aggregators` | `id`, `type` ∈ `item_discounts | surcharges` | menu-setup |
| 95 | GET `order_types` | `id`, `type` ∈ `item_discounts | surcharges` | menu-setup |
| 96 | `POST package/force-delete/{id}` / `POST package/restore/{id}` | (Deleter/Restore shapes) | `message` | components |
| 97 | GET P/packages [U] (base-select) | — | options with `id`, `name`, `monthly_price`, `yearly_price` | store/orders/products |
| 98 | GET `payment_method` | — | `data[]` `{id, is_active, type, availability[]: AV}` | menu-setup |
| 99 | POST `payment_method/{id}` | FD `_method=PUT`, `is_active` (always 1), AV-in | `message`, `data{type, availability[]: AV}` | menu-setup |
| 100 | GET `pos_order_type` | `id`, `type=order_discounts` | `data` = map | menu-setup |
| 101 | GET P/pos_order_type [U] | `?id={availableOrderTypeId}&type=store_settings` | `data` object map `{typeName:bool}` | store/orders/products |
| 102 | POST P/pos_waiting_time [U] | FormData `pos_waiting_time` (int minutes), `store_id` | `data{pos_waiting_time}`, `message` | store/orders/products |
| 103 | GET P/pos_waiting_time/{storeId} [U] | — | `data` nullable `{pos_waiting_time:int}` | store/orders/products |
| 104 | POST P/printer ; POST P/printer/{id} (`_method=PUT`) [U] | FormData `name`, `ip` (IPv4), `port`, `store_id` | `message` | store/orders/products |
| 105 | GET P/printer [U] | (no params) | `data[]`, `meta{total}` | store/orders/products |
| 106 | GET P/printer/all [U] (base-select) | — | options (id,name) | store/orders/products |
| 107 | GET P/printer/trashed [U] | `?page&keyword` | `data[]`, `meta` | store/orders/products |
| 108 | GET P/printer/{id} [U] | — | `data{name,ip,port}` | store/orders/products |
| 109 | GET `product` | `keyword`, `type`, `page` (buggy), `is_active`, `category_id[i]` (sub-category ids), `category[i]` (category ids) | `data[]` `{id, image, name, category{name}, sub_category{name}, type, is_active}`, `meta` | menu-setup |
| 110 | POST `product` / `product/{id}` (`_method=PUT`) | see #50 (type, unit_num/unit_id, upselling_items[], barcode, ar/en name/desc/slug/seo_url/meta_keywords/meta_desc, category_id, sub_category_id, images[], food_icon[], availability_days[available_at (JSON)/is_available_24h/from_time/to_time/from_day/to_day], visibility, aggregators_visibility, combo_items[i][id/ar[name]/en[name]/selection_num/productIDs[j]/prices[k][availability_type/availability_id/price/id]], prices[i][...], aggregators_prices[i][...]) | `message` | menu-setup |
| 111 | DELETE `product/combo/{id}` | — | `message`/`messages` | menu-setup |
| 112 | GET `product/excel-export` / `product/excel-template` | — | blob | menu-setup |
| 113 | POST `product/excel-import` | FD `file` | `message` | menu-setup |
| 114 | POST `product/restore/{id}` | `_method=PUT` | `message` | menu-setup |
| 115 | GET `product/trashed` | `page` | `data[]` + `deleted_at`, `added_by{full_name}`; `meta.total` | menu-setup |
| 116 | DELETE `product/{id}` | — | `message`/`messages` | menu-setup |
| 117 | GET `product/{id}` | — | see #51 (incl. `sub_category` full object with `availability_days`, `combo[]`, `images[]{id,image}`, `upselling_products[]{id,name,image}`, `food_icons[]`, `availability_days{...available_at JSON string}`) | menu-setup |
| 118 | GET `products?category_id={id}` | optional `product_id` (when on menu-items edit) | `data[]` `{id, name, image}` | menu-setup |
| 119 | GET P/products?category_id={id} [U] (base-checkbox secondUrl) | — | products of category (ids) | store/orders/products |
| 120 | POST `restore_ids` | FD `model`, `ids[i]`, `_method=PUT` | `message` | menu-setup |
| 121 | POST P/store ; POST P/store/{id} (`_method=PUT`) [U] | FormData `is_active` 1/0, `ar[name]`, `en[name]`, `phone`, `logo` (File, optional), `brand_country_id`, `lng`, `lat`, `location_description`?, `time_zone` (IANA), `phone_code_id`, `franchise_group_id`?, `brand_city_id` | `message` | store/orders/products |
| 122 | GET P/store [U] | (no params) | `data[]` store cards, `meta{total}` | store/orders/products |
| 123 | GET P/store/trashed [U] | — | `data[]`, `meta{total}` | store/orders/products |
| 124 | GET P/store/{id} [U] | — | `data{id,image,is_active,en{name},ar{name},location_description,brand_country{id,name},brand_city{id,name},franchise_group{id}?,phone,phone_code_data{image,name,phone_code},time_zone,lat,lng,subscription_type('active' | store/orders/products |
| 125 | GET P/store/{id}/aggregators-integration-setting [U] | — | `data[]{id?,type,is_active,brand_id,vendor_branch_id,branch_id}` | store/orders/products |
| 126 | GET P/store/{storeId}/subscribes-excel-sheet [U] | responseType blob | binary file with Content-Type | store/orders/products |
| 127 | `GET sub_category/trashed` , `DELETE sub_category/{id}`, `POST sub_categories` (DEAD). |  | , `DELETE sub_category/{id}`, `POST sub_categories` (DEAD). | company-A |
| 128 | GET `sub_modifier` | `keyword`, `page` | `data[]` `{id, name, modifiers_count, min_num_of_selection, max_num_of_selection, is_active}`, `meta` | menu-setup |
| 129 | POST `sub_modifier` / `sub_modifier/{id}` (`_method=PUT`) | FD `is_active`, `ar[name]`, `en[name]`, `min_num_of_selection`, `max_num_of_selection`, `ar[desc]`, `en[desc]`, `visibility`, `aggregators_visibility`, AV-in, `modifiers[i]` | `message` | menu-setup |
| 130 | GET `sub_modifier/excel-export` / `sub_modifier/excel-template` | — | blob | menu-setup |
| 131 | POST `sub_modifier/excel-import` | FD `file` | `message` | menu-setup |
| 132 | POST `sub_modifier/restore/{id}` | `_method=PUT` | `message` | menu-setup |
| 133 | GET `sub_modifier/trashed` | `page`, `keyword` | `data[]` + `deleted_at`, `added_by{full_name}`; `meta.total` | menu-setup |
| 134 | DELETE `sub_modifier/{id}` | — | `message`/`messages` | menu-setup |
| 135 | GET `sub_modifier/{id}` | — | `data{ar{name,desc}, en{name,desc}, modifiers[]{id,name}, min_num_of_selection, max_num_of_selection, is_active, availability[]: AV}` | menu-setup |
| 136 | POST P/subscribe [U] | FormData `package_id`, `store_id`, `type` (month | year) | store/orders/products |
| 137 | POST P/subscribe_confirm [U] | FormData `subscription_id`, `transaction_id` | `message` | store/orders/products |
| 138 | GET P/subscriptions [U] | `?status(paid | expired | store/orders/products |
| 139 | GET `surcharge` | `page` | `data[]` (card missing), `meta` | menu-setup |
| 140 | POST `surcharge` / `surcharge/{id}` (`_method=PUT`) | FD `is_active`, `amount_type`, `amount_value`, `ar[name]`, `en[name]`, `order_type` (JSON map), `order_type_aggregators` (JSON map), AV-in | `message` | menu-setup |
| 141 | GET `surcharge/trashed` | `keyword`, `page` | `data[]`, `meta` | menu-setup |
| 142 | GET `surcharge/{id}` | — | `data{is_active, ar{name}, en{name}, amount_type, amount_value, availability[]: AV}` | menu-setup |
| 143 | POST P/table ; POST P/table/{id} (`_method=PUT`) [U] | FormData `num_of_chairs` (1..10), `table_num`, `type`, `area_id`, `is_active`=1, `store_id` | `message` | store/orders/products |
| 144 | GET P/table [U] | `?store_id&page&area_id` or `?store_id&page&keyword` | `data[]{id,type(circle | store/orders/products |
| 145 | POST P/table_available [U] | FormData `time_available` (int>0), `store_id` | `data{time_available}`, `message` | store/orders/products |
| 146 | GET P/table_available/{storeId} [U] | — | `data` nullable `{time_available:int}` | store/orders/products |
| 147 | GET `tax_rate` | `page` | `data[]` `{id, ar{name}, en{name}, percentage, is_applied_in_open_item, is_applied_in_new_item, is_active, availability[]: AV}`, `meta` | menu-setup |
| 148 | POST `tax_rate` / `tax_rate/{id}` (`_method=PUT`) | FD `is_active`, `is_applied_in_open_item`, `is_applied_in_new_item` (bool01), `ar[name]`, `en[name]`, `percentage`, AV-in | `message`, `data` = tax rate row | menu-setup |
| 149 | GET `tax_rate/trashed` | `page` | `data[]`, `meta` | menu-setup |
| 150 | `POST test` | — | — | components |
| 151 | `GET ticket-types?page=` , `POST ticket-types` / `ticket-types/{id}` PUT (`type=about, ar[title], en[title], urd[title]`), `DELETE ticket-types/{id}` (DEAD in practice). |  | , `POST ticket-types` / `ticket-types/{id}` PUT (`type=about, ar[title], en[title], urd[title]`), `DELETE ticket-types/{id}` (DEAD in practice). | company-A |
| 152 | GET P/token_screen [U] | `?store_id` | `data` nullable `{id,is_active:bool,reset_start_num_daily:bool,token_number}` | store/orders/products |
| 153 | POST P/token_screen [U] | FormData `token_number`? , `store_id`, `is_active` 1/0, `reset_start_num_daily` 1/0 | `data` (same), `message` | store/orders/products |
| 154 | `GET users/{id}` , `POST users` / `users/{id}` PUT (`full_name, phone, phone_code, email, user_type=user, password?, image?`) — reachable only by typing `/categories/form[/:id]` (categories/Form.vue); joins/Form.vue copy is DEAD. |  | , `POST users` / `users/{id}` PUT (`full_name, phone, phone_code, email, user_type=user, password?, image?`) — reachable only by typing `/categories/form[/:id]` (categories/Form.vue); joins/Form.vue copy is DEAD. | company-A |
| 155 | GET `visibility` | `id`, `type` ∈ `item_modifiers | modifiers | menu-setup |
| 156 | GET P/work_time [U] | `?store_id` | `data[]{id,available_at(sat | store/orders/products |
| 157 | POST P/work_time [U] | FormData `report_schedule`, `store_id`, `work_times[i][available_at | is_active(1/0) | store/orders/products |
| 158 | POST ABS `{host}/api/general/attachments` | FD `file`, `model` (`food_icons`), `attachment_type`=`image` | `data` = attachment reference (scalar, re-sent as `image`) | menu-setup |
| 159 | POST ABS `{host}/api/general/multi-attachments` | FD `data[i][file]`, `data[i][model]`=`products`, `data[i][attachment_type]`=`image` | `data` = array of scalar references (re-sent as `images[i]`) | menu-setup |
| 160 | DELETE ABS `{host}/apiproduct/image/{id}` (BROKEN; intended `{host}/api/product/image/{id}`) | FD `{id}` | `message`/`messages`, `data` | menu-setup |

---

# Part II — Detailed per-scope inventories (verbatim reader notes)

Each scope below lists **every call site** (`file:line`, client, method, URL, request encoding, every response path read), a per-screen summary and observations. Paths in these notes are relative to the scope folder named in the heading unless they start with `src/` or `views/`. Each scope's section A ("files read") is folded into Appendix 7, and its section E is merged into §6.

> **Editor's correction (applies to II.3 and to any §6 row that says "apiV2 … no auth header").** This was checked against the installed axios 1.10 source. `axios.create()` copies the global defaults at creation time, so `apiV1`/`apiV2` *do* send `Authorization: Bearer …` and `Accept-language`, using the values present when `plugins/api.ts` is first imported. What they lack is the global **interceptors**, so a 401/403/429 on V2 calls does not trigger logout or redirect. See §2.1.


## II.1 `src/components/**` (shared components — URL-prop contracts)

Repo: `D:\Ewan-Vue-Provider\Ewan-Vue-Provider` (read-only). Scope: every file under `src/components` — 112 files, all `.vue`, 10,786 lines total. No `.ts`/`.js`/binary files live in this folder.
All paths below are relative to `src/components/` unless prefixed with `src/`.
Base URLs: global `axios` -> `{host}/api/provider/` (Bearer + Accept-language). Every call in this folder uses the **global axios**, except where noted. No file here uses `apiV1`/`apiV2` or `fetchData`. Two files build absolute URLs from `VITE_GENERAL_URL` (`{host}/api`), see BaseFile / BaseFileMulti. One file calls Google directly (Map1).

Global registrations (from `src/plugins/components.ts`, which matter when resolving tags used inside components):
`Deleter`, `Restore`, `MultiArchive`, `GlobalSwitcher`, `Switcher`, `action-menu`(menus/ActionMenu), `base-filter`(filters/BaseFilter), `BaseSideFilter`, `BaseSelect` = **inputs/BaseSelect** (NOT filters/BaseSelect), `BaseTreeSelect` = **inputs/BaseTreeSelect**, `BaseDate` = **inputs/BaseDate**, `BaseFile`, `BaseFileMulti`, `BasePhone`, `BaseCheckbox`, `SingleSelect`(inputs/Select), `AvailabilitySelect`, `NoramlSelect`, `BasePagination`, `MultiSelect` = **global/MultiSelect** (print-confirm button, not PrimeVue), `notify`(global/NotificationModal), `Modal`, `ConfirmModal`, `small-details-card`, `state-card`, `base-card`, `base-card1`, `SelectDateTime`, `BaseQuantity`, `BaseChoices`, etc. `filters/BaseSelect`, `filters/BaseTreeSelect`, `filters/BaseDate` are only used via local import inside `filters/BaseFilter.vue`.

---

### B. API call inventory

#### B.1 Reusable HTTP-issuing components (URL comes from the caller) — MOST IMPORTANT

##### B1-1 `global/Deleter.vue:118` — generic delete/confirm action
- Client: global `axios({ method, url, data })`.
- Props: `url` (optional; **if falsy, no HTTP — just emits `remove`**, line 105-109), `method` (default **`"post"`**, line 58-61; callers pass `"delete"`/`"DELETE"`), `id` (required), `modalType` (optional -> sent as `model`), UI props `icon`, `iconName`(default `trash`), `iconClass`, `classes`, `title`, `noIcon`, `buttonName`(default `BUTTONS.delete`), `message`(default `TITLES.finalDelete`).
- METHOD: `props.method` (default POST). URL: `props.url` relative to `{host}/api/provider/` unless absolute.
- Request: **FormData always** (even for DELETE): `id` = props.id (only if truthy) (l.112-114); `model` = props.modalType (only if set) (l.115-117). No `_method`. NB: for `method: "delete"` the FormData is sent as a DELETE body (multipart) — backend must tolerate/ignore a body on DELETE.
- Response read: `res.data.message` else `res.data.messages` (toast.success, l.124); `res.data.data` emitted as payload of `remove` event (l.127).
- Error: `err.response.data?.message` shown in a "Sorry" modal for 2 s (l.130-136). (No guard if `err.response` undefined.)

##### B1-2 `global/Restore.vue:59` — restore a single trashed item
- Client: global `axios.post(props.url, frmData)`.
- Props: `url` (only prop).
- Request: FormData `{ _method: "PUT" }` only (method spoofing -> server sees PUT). No id in body (id is in URL).
- Response read: `res.data.message` (toast, l.62). Emits `remove` (no payload).
- Error: `toast.error(err.response.data.message)` (l.69).
- Note: modal is always shown (`v-if="true"`, l.6) — parent mounts it conditionally.

##### B1-3 `global/MultiArchive.vue:78` — bulk archive / bulk restore
- Client: global `axios.post(props.url, frmData)`.
- Props: `model` (required), `items` (required, array of ids), `url` (required), `message`, `btnName`.
- Request FormData: `model` = props.model; `_method = "PUT"` **only when `url == "restore_ids"`** (l.73-75); `ids[0]`, `ids[1]`, … = each element of `items` (l.77) — indexed-bracket array encoding of scalar ids.
- Known URL values (from callers, grep): `delete_ids` (POST, archive), `restore_ids` (POST + `_method=PUT`), and template literally checks `employee/archive-all` for the button label (l.22) — label = "archive" when url is `delete_ids` or `employee/archive-all`, else "restore".
- Response read: `res.data.message` (toast). Then emits `reload` and router-push `?page=1`.
- Error: `toast.error(t(err.response.data.message))` (message passed through i18n `t`, so raw server text is fine).

##### B1-4 `global/NormalDelete.vue:50` — DELETE by URL (appears UNUSED — no importer found; not globally registered)
- `axios.delete(props.url)`; no body.
- Response read: `res.data.messages` (**plural** only, l.53). Error: `t(err.response.data.message)`.

##### B1-5 `inputs/GlobalSwitcher.vue:86` — activation toggle (two modes)
- Client: global `axios.post(url, frmData)`.
- Props: `model`, `id` (required), `url`, `modalValue` (current boolean/0-1), `method` (default **`"PATCH"`**), `color`, `disabled`.
- Mode A — `url` given (l.75-77): POST `props.url`, FormData **only** `{ _method: props.method }` (default `PATCH`). **No status value is sent** → the endpoint must be a pure server-side toggle (e.g. `.../toggle-active-user`, `.../toggle-active-item`, `categories/{id}/toggle-latest-category`).
- Mode B — no `url` (l.78-84): POST `is_active/${props.id}` with FormData `{ model: props.model, is_active: +(!modalValue) (0|1), _method: "PUT" }`. Generic polymorphic activation endpoint keyed by `model` (e.g. `faqs`, `food_icons`, `item_discounts`, `item_modifiers`, `products`, `sub_modifiers`, `order_discounts`, `payment_methods`, `holidays`, `cities`, `brand_countries`).
- Response: **body not read**. On 2xx flips local value (`update:modalValue`), emits `refresh`, toast is local i18n `"Edited successfully"`.
- Error: `toast.error(err.response.data.message ?? err.response.data.messages)`.

##### B1-6 `inputs/Switcher.vue:73` — named boolean field toggle (e.g. ban)
- `axios.post(props.url, frmData)`; FormData: `_method: "PUT"`, `[props.name]: +(!modalValue)` (0|1), plus `ban_reason` (textarea) **only when `name == "is_ban"` and new status truthy** (l.70-72).
- Response read: `res.data.message` (toast). No `.catch` (errors unhandled except by global interceptor).
- Note: if `name` prop is omitted (PackageCard), the FormData key becomes the string `"undefined"`.

##### B1-7 `menus/ActionMenu.vue:151` — 3-dot menu; Delete / Archive both call DELETE
- Props: `item` (object; uses `item.id`), `name` (resource path segment), flags `edit`, `show`, `add`, `remove`, `archive`, `restore`, `showTitle`.
- If `item.id` truthy: `axios.delete(\`${props.name}/${props.item?.id}\`)` → `DELETE {name}/{id}`; no body. **Both the "delete" and "archive" menu items call the same `confirm()`** (archiveType is set but never used, l.135-142) → "archive" = soft delete via HTTP DELETE.
- Response read: `res.data.messages ?? res.data.message` (toast). Emits `remove`.
- Error: `toast.error(err.response.data.message)`.
- If no `item.id`: no HTTP, emits `remove`.
- `edit` / `show` / `restore` just emit events (restore is handled by parent, usually by mounting `<Restore>`).

##### B1-8 `inputs/BaseSelect.vue:151` (global `BaseSelect`) — PrimeVue Dropdown / MultiSelect with remote options
- Props carrying URLs: `url`, `baseUrl` (overrides axios base), `options` (if provided → **no HTTP**). Others: `itemValue` (v-model, id or array of ids), `item` (v-model:item → full selected object), `optionLabel` (default `name`), `multiple`, `filter`, `customName`, `customIcon`, `loading`, `disabled`, `name`, `id`, `label`, `placeholder`, `display`, `emptyFilterMessage`.
- Call: `axios({ method: "GET", url: props.url, baseURL: props.baseUrl ?? axios.defaults.baseURL })` (l.151-155). No query params. Re-fetches when `url` prop changes (l.224-230); also triggered when `itemValue` changes and list still empty.
- Response read: `res.data.data` must be an **array**; each element spread and given `label = el[optionLabel] ?? el.name` (l.157-160). Dropdown uses `optionValue="id"`, `dataKey="id"`, label from `optionLabel` (default `name`); option template shows `option.name` and optionally `option[customName]` (l.22-24). MultiSelect filters on `['name','email','question']`.
- Prefill: matches `el.id == itemValue` (loose equality, so numeric vs string ids both OK). For `multiple`, selected values are full objects (`selectedValue.push(el)`), so the emitted v-model value for multi is an array of objects.
- Error: swallowed.

##### B1-9 `inputs/BaseTreeSelect.vue:122` (global `BaseTreeSelect`)
- Props: `url`, `baseUrl`, `options` (bypasses HTTP), `itemValue`, `optionLabel` (default **`label`**), `multiple`, etc.
- Call: `axios.get(props.url, { baseURL: props.baseUrl || axios.defaults.baseURL })` (immediate watcher on url **and** onMounted → typically fires **twice** on mount).
- Response read: `response.data.data` array → tree nodes `{ key: item.id, label: item[optionLabel] || item.name, children: item.sub_categories || item.children (recursive) }` (l.137-146).
- Error: console only.

##### B1-10 `filters/BaseSelect.vue:82` (used only inside BaseFilter, item type `select`)
- Input: `item` object from the screen's filter config: `item.url`, `item.options` (bypasses HTTP), `item.multiple`, `item.placeholder` (i18n key under `LABELS.`), `item.icon`, `item.canSearch`→`search`.
- Call: `axios({ method: "GET", url: props.item.url })` — lazily on mount and on dropdown `before-show` (only if list empty). No params.
- Response read: `res.data.data[]` → each `{...item, name: item.name ?? item.full_name}`; then prepends `{ id: "", name: t("STATUS.All") }`. Option value `id`, label `name`; multi filters on `['name','email']`.
- Emits `update:itemValue` with `event.value` → for multi, array of **objects** (BaseFilter later maps `.id`).

##### B1-11 `filters/BaseTreeSelect.vue:127` (BaseFilter item type `tree-select`)
- `axios({ method: "GET", url: props.item.url })` unless `item.options`.
- Response read: `res.data.data[]` → nodes `{ key: id, label: item[optionLabel]||item.name (optionLabel default 'name'), children: sub_categories||children }`.
- Emits values: multi → `[{id:Number}]`; single → `{id:Number}` (on select) or Number (after fetch).

##### B1-12 `inputs/BaseCheckbox.vue:194` (global `BaseCheckbox`) — expandable category→items checklist
- Props: `item` (parent, uses `item.id`, `item.name`), `secondUrl` (URL prefix), `secondProducts` + `subOptions` (local mode, no HTTP), `itemValue` (array of ids), `selectedItems`, `loading`, `baseUrl` (declared, unused).
- Call: `axios.get(\`${props.secondUrl}${id}\`, { params })` where `id = item.id`; `params` is a URLSearchParams containing `product_id = route.params.id` **only when current route path contains `menu-items` and has `:id`** (l.187-192).
- Response read: `res.data.data[]` → `{ id, name, image }` (image used as `<img src>` unless `subOptions`). Selected ids compared with `el.id == sub`.

##### B1-13 `inputs/BasePhone.vue:114` (global `BasePhone`) — phone + country code picker
- Props: `url` (only fetches if set), `phone_code` (prefill object), `name`, `phoneCode` (vee field name, default `phoneCode`), `label`, `topLabel`, `regularPhone`, `id`.
- Call: `axios({ method: "GET", url: props.url })`. Callers (grep): `url="countries"` (Login, Register, ForgetPassword, EditPhone, Details, profile Account/Provider, several company forms), `url="all_brandCountry"` (store-setup Form).
- Response read: `res.data.data[]` countries; each `option.id` (key), `option.phone_code` (displayed as `+{phone_code}` and `({phone_code}+)`). Default selection = `countries[0]` unless `phone_code` prop passed. The **whole country object** is set into the vee-validate field `phoneCode` → the screen decides what to send.

##### B1-14 `inputs/BaseFile.vue:181` (global `BaseFile`) — single file upload to the GENERAL attachments endpoint
- Props: `modalName` (→ `model`, `.trim()`ed), `modalType` (→ `attachment_type`, e.g. `image`/`file`), `attachment` (URL path, default **`attachments`**), `baseUrl` (override), `returnFile` (if truthy → **no HTTP**, emits the raw File), `accept`, `itemValue` (preview URL), `image` (v-model:image → upload result), `no_preview`, `notPreview`, `imgErrors`, `multiple`.
- Call: `axios({ url: props.attachment, method: "POST", data: frmData, baseURL: props.baseUrl ? props.baseUrl : import.meta.env.VITE_GENERAL_URL + "/general", onUploadProgress, cancelToken })`.
  → default absolute target: **`POST {host}/api/general/attachments`** (NOT under `/provider`). Still sends global axios headers (Bearer, Accept-language).
- Request: multipart FormData `file` (single File), `model`, `attachment_type`.
- Response read: `res.data.data` → emitted as `update:image` and set as vee field value (the screen then submits it, usually an attachment id/name string — type depends on server). Preview uses local `URL.createObjectURL(file)`, not the server response.
- Error: `toast.error(err.response?.data.message || t("STATUS.uploadCanceled"))`.

##### B1-15 `inputs/BaseFileMulti.vue:188` (global `BaseFileMulti`) — multi upload + per-image server delete
- Upload: `axios({ url: "multi-attachments", method: "POST", baseURL: props.baseUrl ? props.baseUrl : VITE_GENERAL_URL + "/general", ... })` → default **`POST {host}/api/general/multi-attachments`**.
- Request FormData (per file index i): `data[i][attachment_type]` = modalType, `data[i][file]` = File, `data[i][model]` = modalName.
- Response read: `res.data.data` (array) → emitted `update:image`, stored in `images`, set as vee value.
- Prefill: `itemValue` array items rendered as `image.media || image` (img/video src); if `deleteUrl` prop set **and** `image.id` exists, renders a Deleter (B2-2 below).
- `returnFile` → no HTTP (emits File[]).
- Error: `toast.error(err.response?.data.message || t("STATUS.uploadCanceled"))`.

##### B1-16 `cards/NotificationsCard.vue:42` — mark notification read on click
- `axios.get(\`/notifications/${item.value.id}\`)` — **leading slash**: with baseURL `{host}/api/provider` axios joins to `{host}/api/provider/notifications/{id}` (axios combineURLs strips duplicate slash; the path is relative to baseURL, not origin). Only when `!item.is_readed`.
- Response read: `res.data.data` replaces the item (re-rendered: `title`, `body`, `is_readed`, `created_time`, `key`, `key_id`, `id`). Decrements `appStore.unreadNotification`.
- Routing by `item.key`: `deal`→`/deals/{key_id}`, `order`→`/orders/show/{key_id}`, `contact`|`ticket`→`/support-tickets/show/{key_id}`, `user`→`/retailers/show/{key_id}`, `product`→`/products/show/{key_id}`, `provider`→`/wholesalers/show/{key_id}`.

#### B.2 Fixed (hard-coded) calls issued inside components

| # | path:line | client | METHOD | URL (resolved) | Request | Response read | Success / error |
|---|---|---|---|---|---|---|---|
| B2-1 | inputs/AvailabilitySelect.vue:18 | `<Deleter>` | POST (Deleter default) | `delete_availability` → `/api/provider/delete_availability` | FormData `id` = `item.availability_id`, `model` = prop `modalName` (callers pass e.g. `payment_availability`) | `res.data.message`/`messages`; `res.data.data` (emitted, unused here) | Deleter handling. Only rendered for selected items having `availability_id` |
| B2-2 | inputs/BaseFileMulti.vue:65 | `<Deleter method="delete">` | DELETE | `VITE_GENERAL_URL + deleteUrl + '/' + image.id` → absolute; callers pass `deleteUrl="/general/attachments"` → **`DELETE {host}/api/general/attachments/{id}`** | FormData body `id` | Deleter handling | — |
| B2-3 | cards/NotificationsCard.vue:12 | `<Deleter method="delete">` | DELETE | `notifications/{item.id}` | FormData `id` | message/messages | emits `delete` → NotificationMenu splices list |
| B2-4 | order/OrderTable.vue:235 (reject) | axios | POST (+`_method=PUT`) | `order/{id}/change_status` | FormData `status="admin_rejected"`, `_method="PUT"`, `rejected_reason` (from field `reject_reason`, yup required) | `res.data.message` (toast), `res.data.data.status` → row `status` | error `toast.error(err.response.data.message)` |
| B2-5 | order/OrderTable.vue:258 (accept) | axios | **PUT** (real) | `order/{id}/change_status` | **JSON** `{ status: "admin_accept" }` | `res.data.message`, `res.data.data.status` | error → "Sorry" modal with `err.response.data.message` (3 s) |
| B2-6 | deals/DealsCard.vue:145 (refuse) | axios | POST | `deals/{id}/update-status` | FormData `status="refused"`, `notes` (= reject_reason) | `res.data.data.status` → `deal.status` | error calls `toast.error(...)` but **`toast` is not imported** in this file → ReferenceError (BUG) |
| B2-7 | deals/DealsCard.vue:162 (accept) | axios | POST | `deals/{id}/update-status` | **JSON** `{ status: "accepted" }` | `res.data.data.status` | error modal `err.response.data.message` |
| B2-8 | packages/PackageCard.vue:9 | `<switcher url="test">` | POST+`_method=PUT` | `test` (bogus) | FormData `undefined: 0/1` | — | DEAD/unused component |
| B2-9 | packages/PackageCard.vue:11 | `<Restore>` | POST+PUT | `package/restore/{id}` | `_method=PUT` | message | DEAD/unused |
| B2-10 | packages/PackageCard.vue:12 | `<Deleter>` | POST | `package/force-delete/{id}` | FormData id? (no `:id` passed → Deleter `id` required but absent; nothing appended) | message | DEAD/unused |
| B2-11 | packages/PackageCard.vue:14 | `<action-menu name="package">` | DELETE | `package/{id}` | — | messages/message | DEAD/unused |
| B2-12 | cards/Faq.vue:13 / :23 | `<action-menu name="faq">` | DELETE | `faq/{id}` (archive) | — | messages/message | component unused (no importer) |
| B2-13 | cards/Faq.vue:16 | `<Restore>` | POST+PUT | `faq/restore/{id}` | `_method=PUT` | message | unused |
| B2-14 | cards/Faq.vue:43 | `<global-switcher model="faqs">` | POST+PUT | `is_active/{id}` | `model=faqs`, `is_active` 0/1, `_method=PUT` | — | unused |
| B2-15 | cards/TermsCard.vue:9 | `<action-menu name="pages">` | DELETE | `pages/{id}` | — | messages/message | used by views/settings/about, privacy, terms |
| B2-16 | cards/Categories/Category.vue:55 | `<global-switcher>` | POST + `_method=PATCH` | `categories/{id}/toggle-latest-category` | FormData `_method=PATCH` only | — | toggles `item.is_latest` |
| B2-17 | cards/zones/ZonesCard.vue:13 | `<global-switcher>` | POST + `_method=PATCH` | `features/{id}/toggle-active-item` | `_method=PATCH` | — | toggles `item.is_active` |
| B2-18 | email/CreateMessage.vue:25 | `<base-select :item="item">` (= global inputs/BaseSelect) | GET | **`undefined`** → request goes to the bare base `{host}/api/provider` (no `url`/`options` prop passed; `item.url="dashboard/all_country"` is ignored by inputs/BaseSelect) | — | `res.data.data.map` | component unused (DEAD) — bogus call if ever mounted |
| B2-19 | deals/DealsProductCard.vue:78 | `useNuxtApp().$axios` | POST | `delete_product_deal/{id}` | — | `res.data.message` / `e.response.data.message` | **DEAD — Nuxt code (useNuxtApp, nuxt-icon, nuxt-link, useLocalePath, vue-toastification); never imported; would not compile/run in this Vite app** |
| B2-20 | Map1.vue:72 | `fetch` (external) | GET | `https://maps.googleapis.com/maps/api/geocode/json?latlng={lat},{lng}&key=<REDACTED>` | — | `res.results[0].formatted_address` or `res.plus_code.compound_code` | Not backend. Hard-coded Google API key (REDACTED). Used by views/company/wholesalers/Form.vue |

#### B.3 Caller-supplied URL pass-throughs inside cards (URL fully determined by the parent screen)
These cards take `url` (resource name for ActionMenu → `DELETE {url}/{item.id}`) and `activate` (GlobalSwitcher `url` → `POST {activate}` with `_method=PATCH`, or `POST is_active/{id}` with `model` when `activate` is empty/undefined) from the parent view:

| path:line | ActionMenu (`DELETE {url}/{id}`) | GlobalSwitcher | fields read from `item` |
|---|---|---|---|
| cards/DetailsCard.vue:12 / :29 | `:name="url"`, edit/remove gated by `checkPermission(permissionKey,'update'/'destroy')` | `:url="activate"`, shown if `showAcivate`, v-model `item.is_active` | `image, name, desc, tag, parent.name, type, is_active, created_at, id` |
| cards/SliderCard.vue:11 / :22 | `:name="url"`; perm `sliders` | `:url="activate"`, `item.is_active` | `name, image, is_active, created_at` |
| cards/Categories/Category.vue:12 / :50 | `:name="url"`; perm `categories` | `:url="activate"` (`is_active`) + fixed B2-16 (`is_latest`) | `image, name, facility_type.name, parent.name, numb_children, created_at, is_active, is_latest, id` (router link to `sub-categories` route with `id`) |
| cards/brands/BrandCard.vue:17 / :15 | `:name="url"` | `:url="activate"` | `image, name, created_at, is_active, categories[].{id,name}` (**`item.categories.length` accessed unguarded → must be an array**) |
| cards/ShippingCard.vue:11 / :20 | `:name="url"` (remove=false → delete hidden) | `:url="activate"` | `name, image, is_active` |
| cards/ThemeCard.vue:11 / :21 | `:name="url"` | `:url="activate"` | `name, image, is_active, created_at` |
| cards/zones/ZonesCard.vue:15 | `:name="url"` | fixed B2-17 | `name, is_active, city.name, district.name, postal_code` |
| cards/BlogCard.vue:19 | `:name="url"` | (commented out) | `image.media` (object!), `item[locale].title`, `item[locale].desc` (translations keyed `en`/`ar` on the resource) |
| cards/EventCard.vue:19 | `:name="url"` | (commented out) | `main_image.media`, `item[locale].title/desc` |
| cards/ServicesCard.vue:19 | `:name="url"` | (commented out) | `image.media`, `item[locale].title/desc`, `name` |
| cards/StructureCard.vue:31 | `:name="url"` | (commented out) | `item[locale].name`, `parent[locale].name` |
| cards/StoryCard.vue:11 | `:name="url"` | — | `name, image, created_at` (unused component) |
| cards/CategoryCard.vue | (action-menu commented out) | (commented out) | `image, name` — **no HTTP** |

---

### C. Per-component summary

**global/**
- `AddNew` — header with title + "+" button + optional router link. No HTTP.
- `BasePagination` — `v-pagination` driven by prop `item` = **the API `meta` object**: reads `item.last_page` (renders only if `> 1`); current page from `route.query.page`. Pushes `?page=N` to the URL (screens re-fetch on query change). Bug: `changePage` pushes the `page` ref object instead of its value (l.34) — harmless only because `update:modelValue` also fires `pushQuery`.
- `BreadCrumbs` — title/back/icon + `items[]{path,name,imgIcon}`. No HTTP.
- `ConfirmModal` — confirm/cancel modal. No HTTP.
- `Deleter` — B1-1. `Restore` — B1-2. `MultiArchive` — B1-3. `NormalDelete` — B1-4 (unused).
- `Modal`, `NotificationModal` (registered as `notify`), `SuccessModal` — presentational.
- `MultiSelect` (registered globally as `MultiSelect`) — "print" confirm button; emits `print`. No HTTP.

**inputs/**
- `GlobalSwitcher` B1-5; `Switcher` B1-6; `BaseSelect` B1-8; `BaseTreeSelect` B1-9; `BaseCheckbox` B1-12; `BasePhone` B1-13; `BaseFile` B1-14; `BaseFileMulti` B1-15/B2-2; `AvailabilitySelect` (local option chips + B2-1 Deleter for persisted availabilities; option identity = `id`+`name`+`type`; selected items carry `availability_id` when already saved; displays `item.name || item.full_name`).
- `Select` (global `SingleSelect`) — local multi-pick chips; displays `item.image || item.avatar`, `item.name || item.full_name`; special-case `name=="availabilities"` dedupe by `name`+`type`. No HTTP.
- `NoramlSelect` — local dropdown, emits `change`. No HTTP.
- `BaseDate` (global) — VueDatePicker, value format `yyyy-MM-dd`, or `hh:mm` / `hh:mm aa` when `timePicker` (12h with am/pm unless `is24`). Emits strings → these are the date/time formats screens send.
- `SelectDateTime` — emits `{ date: "yyyy-MM-dd", time: Date.toLocaleTimeString() }` (locale-dependent string!). Prefill reads `cart.order_date`, `cart.order_time`. No HTTP.
- `BaseInput`, `BaseInputColor`, `BasePassword`, `BaseButton`, `BaseQuantity` (reads `item.name`, `item.price.price`, `item.price.currency`), `BaseChoices` (reads `option.name`, `option.price`, `option.size`; emits `option.name`), `Quill` (HTML string v-model), `BaseEditor` (demo, no v-model output; console logs), `BaseSelect copy` (dead), `SelectItems` (stub). No HTTP.

**filters/**
- `BaseFilter` (global `base-filter`) — builds the **list-endpoint query string** via the router (screens copy `route.query` into their GET params). See D.1 for exact encoding. Children: filters/BaseSelect (B1-10), filters/BaseTreeSelect (B1-11), filters/BaseDate.
- `BaseSideFilter` — slide-in filter; options are **local** (`item.options`) for `select`/`tree` (radio/checkbox lists, tree via element-plus `el-tree-v2` with `value`/`name`/`children` props) and `dropdown` (global inputs/BaseSelect with `:options` → no HTTP, but if a `dropdown` item lacks `options` it would GET `undefined` → base URL), `date`, `time` (global inputs/BaseDate). Encoding in D.1.
- `filters/BaseDate` — VueDatePicker `yyyy-MM-dd`, default `maxDate = new Date()`.

**menus/**
- `ActionMenu` B1-7. `Menu`, `SideMenu` (reads `posStore.getPosStore` → `store.image`, `store.name`; unused), presentational.
- `NotificationMenu` — mounted from `src/layouts/default/Navbar.vue`; lists `appStore.notifications` (store-owned fetch: `appStore.getNotifications("next")` on scroll-bottom — the actual HTTP lives in `src/store/app`, out of this scope). Uses `NotificationsCard` (B1-16, B2-3). Template reads `item.notify_type`, `item.notify_id` (for path prop, which NotificationsCard ignores) and `item.id`; dblclick → `/notifications/show/{id}`.

**cards/** — see B.3. Others: `BaseCard`, `BaseCard1`, `SettingCard` (`item.path/image/name`, local config), `SmallDetailsCard` (props `image,title,text,...`; `title` rendered with HTML stripped via `.replace` → **`title` must be a string or number**; `title === null` renders "Not Exist"), `StateCard` (`item.image/title/subTitle/number/measure/width`), `StaticsCard` (prop `data`: reads `data.title`, and `handleValues(data)` uses `data.past_week`, `data.this_week`; displays `item.count` which `handleValues` never sets → always shows 0 — BUG; used by views/Home.vue and views/company/reports), `items.vue` (unused).

**charts/**
- `Bar` — prop `data[]`: label = `item.title || item.name || item.time`; value = `parseFloat(item.avg || item.rate_avg || item.values) || 0`. Highlights max. Used by views/company/reports/index.vue (and HourlySalesReport with no data).
- `Doughnut` — prop `data` Number (percentage 0-100).
- `Line`, `OrderRate` — hard-coded static demo data (no props for data).

**home/**
- `Products` (used by views/Home.vue, "Products awaiting confirmation"): rows read `item.id`, `item.product.main_image`, `item.product.name`, `item.product.main_category?.name`, `item.product.sub_category?.name`, `item.provider.full_name`, `item.quantity`, `item.price`. Link `/stories/show/{id}`.
- `Stories` (views/Home.vue): same as above + `item.provider?.facility_type?.name`, `item.discount`. Note `toRef([...props.products])` → not reactive to later prop changes (rows frozen at mount).
- `MostProducts` (unused): `main_image, name, id, main_category?.name, sub_category?.name, price, quantity, minimum_stock_notification`. Template uses `locale` which is not defined in setup (only `t` destructured) → undefined.
- `Orders` (unused) → `OrderTable`.

**order/**
- `OrderTable` (used via home/Orders, i.e. effectively unused): columns read `id`, `client?.full_name`, `created_at` (parsed by `new Date()` → must be ISO-parsable), `order_type` (i18n `order_type.{value}`), `shipping_company?.name`, `pay_type` (i18n `LABELS.{value}`; accept/reject buttons only when `status=='pending' && pay_type==='cash'`), `status` (i18n `STATUS.{status}` + `getStatusColor`), `total` (**`.toFixed(2)` → must be a number**). Calls B2-4, B2-5.
- `Recept` (invoice; used by views/company/orders/Show.vue, users/Show.vue): prop `invoice` reads `invoice.id`, `invoice.pay_type`, `invoice.items[].{id, product_detail.name, product_detail.price, quantity, total_price}`, `invoice.price_details.{total_price, currency, app_price, app_percentage, total_item_price_before_discount, total_item_price_after_discount, shipping_price, vat_percentage, vat_price, discount_value}`. Reads `localStorage.ewan_provider_user_data` (JSON) → `user.full_name`. Link `/pos/orders/{invoice.id}`. Print/PDF are client-side (html2canvas/jsPDF). No HTTP.

**deals/**
- `DealsCard` (views/company/deals/index.vue): reads `deal.id, products_count, created_at, first_product.{main_image,name}, sub_total, sub_categories[].{id,name}, offers_count, status` (values `pending|refused|accepted` for color; i18n `STATUS.{status}`). Accept/refuse B2-6, B2-7 (only when `status=='pending'`).
- `DealsDetails` (views/company/deals/show/index.vue): reads `deal.serial_number, created_at (Date-parsable), offers_count, total, user.{facility_type.name (unguarded), full_name, email, created_at}, address.{address, lat, lng}, sub_total, shipping_type, date, shipping_price, notes`. Builds Google Maps directions link. No HTTP.
- `DealsOffers` (deals/show/offers/index.vue): `deal.offers[]` (unguarded `.length`) → `DealsOffersCard`: `offer.id, sub_total, order_id, date, user?.full_name, pay_type ('card'|other), is_available_all`. Links `/orders/{order_id}` or `/deals/{route.params.id}/offers/{offer.id}`.
- `DealsProducts` (deals/show/Products.vue): `deal.products[].{id, name, main_category?.name, sub_category?.name, price, quantity, images[].media, main_image}` (via CartImagesSwiper). Import path `@/components/CartImagesSwiper` has no `.vue` extension (works only if Vite resolves it).
- `DealsProductCard` — DEAD Nuxt code (B2-19).

**root**
- `CartImagesSwiper` / `ImagesSwiper` — prop `product`: `product.images[].media` (**`images` must be an array**, unguarded), `product.main_image`, `product.name`. Used by deals screens and views/company/products/Show.vue.
- `Map` — vee fields `location.lat`, `location.lng`, `areas` (array of `{lat,lng}` polygon points); props `location {lat,lng}` (numeric-coercible strings OK), `area[]`. No backend HTTP (Google Maps JS SDK). Used by store-setup/Form, users/Show, wholesalers/Show.
- `Map1` — vee fields `location.lat`, `location.lng`, `locationAddress`; B2-20 external geocode.
- `GlobalError`, `InputIcon`, `SvgIcon`, `Loader`, `SectionLoader`, `SectionTitle` (`title` must be String), `core/BaseForm` (dynamic component renderer), `icons/Check1`, `skelton/FormSkelton`, `store-setup/Popup` — presentational.

**others (no HTTP)**: `customers/*` (FeedbackCard: `item.date, store, feedbacks[].{id,question,answer}, note`; MostOrdered: `items[].{id,image,name,paid_amount}`; ReviewCard: `item.id,date,type,store,items[].{id,image,name,rating}`) — all apparently unused; `email/EmailCard` (`email.title,description,date,time`, unused); `messages/MessageCard` (`message.message,time,date`, unused); `notifications/NotificationCard` (`notification.title,description,day,date,time`, unused); `marketing-reports/card` (`item.image,title,number`, unused); `reports/*` (static/demo; `TopGrossingItems` references undeclared `Items` component and `topSellingItems` variable → broken; `reports/Items` reads `items[].{image,name,item_name,sales,total}` with AED currency format) — all apparently unused.

---

### D. Other observations

#### D.1 Query-string contract produced by the filter components (affects every list endpoint)
`filters/BaseFilter.vue` `setFilter()` (l.149-183) pushes into `route.query` (screens forward these as GET params):
- Always: `page=1` **and** `page_num=1`.
- Keyword: key = prop `keywordQuery` (default **`keyword`**), plain string.
- Any array value (multi-select): `JSON.stringify(value.map(el => el.id))` → e.g. `?brand_ids=[1,2]` (a JSON array string, NOT `ids[]=`).
- key `date`: `JSON.stringify(value)` (only if truthy).
- key `categories`: value is an object `{ "<id>": {checked:true}, ...}` → `JSON.stringify([ids where checked===true] as Numbers)`.
- Everything else: raw value, included if truthy **or equal to ""** (so cleared filters are sent as empty strings, e.g. `status=`). Single filters/BaseSelect "All" option has `id: ""`.
- Date inputs go through `setDateFilter` → `[name]: "yyyy-MM-dd"` raw string (JSON.stringify commented out).
- On mount it re-hydrates from `route.query`, JSON-parsing any value that parses to an object/array.

`filters/BaseSideFilter.vue` `setFilter()` (l.138-163): `page=1` (no `page_num`); arrays → `JSON.stringify(value)` (arrays of raw ids, since checkbox values are ids / tree checked keys); `date` → JSON string; else raw if truthy or `""`. `clearAll` resets query to `{page:1}`. Special re-hydration for `availabilities_tree`.

`global/MultiArchive` / `global/BasePagination` push `page` only.

=> Backend list endpoints must accept: `page`, `page_num`, `keyword` (or screen-specific keyword key), JSON-array-string filter values, empty-string filter values (treat as "no filter"), `yyyy-MM-dd` dates. Response must provide `meta.last_page` (BasePagination prop is the meta object).

#### D.2 Response-envelope variants relied on here
- Success toast text: `res.data.message` (Restore, MultiArchive, Switcher, OrderTable), `res.data.message || res.data.messages` (Deleter), `res.data.messages ?? res.data.message` (ActionMenu), **`res.data.messages` only** (NormalDelete, unused). → Keep returning `message` (string) on mutations; `messages` is a legacy fallback.
- Error text: `err.response.data.message` everywhere (Deleter adds `?.`; GlobalSwitcher falls back to `.messages`). MultiArchive/NormalDelete pass it through `t()`. **No component in this folder reads `err.response.data.errors` (per-field 422 errors).**
- Payload: `res.data.data` — arrays for option lists (selects/tree/phone/checkbox), object for status updates (`res.data.data.status`), notification object, upload result.

#### D.3 Method-spoofing & encoding conventions used here
- `_method=PUT` via POST FormData: Restore, MultiArchive (restore_ids only), GlobalSwitcher mode B, Switcher, OrderTable reject.
- `_method=PATCH` via POST FormData: GlobalSwitcher mode A (default `method` prop). A caller can override with `method="..."`.
- Real HTTP verbs: DELETE (ActionMenu, Deleter with method=delete, NormalDelete), PUT JSON (OrderTable accept), POST JSON (DealsCard accept).
- Booleans sent as `0/1` (`+status`) in GlobalSwitcher / Switcher.
- Arrays: `ids[0]`,`ids[1]` (MultiArchive); `data[i][file|model|attachment_type]` (BaseFileMulti); JSON-string arrays in query (filters).
- DELETE with multipart body (Deleter always attaches FormData `id`/`model`).

#### D.4 localStorage / store / realtime
- `localStorage.ewan_provider_user_data` (JSON user; `full_name`) — order/Recept.vue:283.
- Pinia: `useAppStore()` → `notifications`, `notificationsLoading`, `getNotifications("next")`, `unreadNotification` (NotificationMenu, NotificationsCard); `usePosStore().getPosStore` (SideMenu, unused).
- No pusher/echo/socket/firebase code in this folder. `window` online/offline listeners only (NotificationMenu, SideMenu).

#### D.5 Permissions
`checkPermission(key, action)` from `@/utils/permissions`: DetailsCard (`permissionKey` prop, `update`/`destroy`), SliderCard (`sliders`), Categories/Category (`categories`).

#### D.6 i18n
Heavy `$t` usage; server enum values are used directly as i18n keys: `STATUS.{status}` (orders & deals), `order_type.{order_type}`, `LABELS.{pay_type}`. **Changing enum spellings in .NET breaks labels.** Order statuses used: `pending`, `admin_accept`, `admin_rejected`; deal statuses `pending`, `accepted`, `refused`; pay_type `cash`, `card`.

#### D.7 Dead / suspicious code (DEAD = not imported anywhere outside its own folder per grep)
- DEAD: `global/NormalDelete`, `email/CreateMessage` (+ bogus GET undefined), `email/EmailCard`, `messages/MessageCard`, `notifications/NotificationCard`, `menus/Menu`, `menus/SideMenu`, `packages/PackageCard` (+ `switcher url="test"`, `package/restore`, `package/force-delete`, `package/{id}`), `customers/*`, `reports/*` (HourlySalesReport, Items, OrdersByStore, SalesStats, SalesStore, TopGrossingItems), `marketing-reports/card`, `home/MostProducts`, `home/Orders` (→ OrderTable is effectively dead too), `charts/OrderRate`, `cards/Faq`, `cards/StoryCard`, `cards/items`, `inputs/BaseSelect copy`, `inputs/SelectItems`, `deals/DealsProductCard` (Nuxt).
- Commented-out ActionMenu/GlobalSwitcher in BlogCard, CategoryCard, EventCard, ServicesCard, StructureCard.
- Admin-portal copy-paste: cards for blogs, events, services (UN goals), structure (org chart), sliders, themes, shipping companies, zones, terms/privacy/about pages, FAQ, packages; NotificationsCard routes to `/retailers`, `/wholesalers`, `/support-tickets`; home/Products & Stories show "provider name" and "awaiting approval" (admin moderation concept); OrderTable accept/reject uses `admin_accept`/`admin_rejected` statuses. These suggest an admin dashboard template reused for the provider portal.
- Nuxt copy-paste: `deals/DealsProductCard.vue` (client app code).

#### D.8 Bugs affecting the contract
1. `DealsCard.vue:154` uses `toast` without importing it → refuse-error path throws.
2. `GlobalSwitcher` mode A sends **no new value** — endpoints given via `url`/`activate` must toggle server-side.
3. `ActionMenu` "archive" == DELETE `{name}/{id}` (no distinct archive endpoint).
4. `Deleter` default method is POST, so `<Deleter url="delete_availability">` hits `POST delete_availability` with FormData `id`, `model`.
5. `BaseTreeSelect` (inputs) fetches twice on mount (immediate url watcher + onMounted).
6. `StaticsCard` always displays 0 (`item.count` never computed) — reads `data.title`, `data.past_week`, `data.this_week` only.
7. `home/Stories` freezes rows at mount (`toRef([...props.products])`); `home/Products` uses `toRef(props.products)` (also non-reactive to prop replacement).
8. `OrderTable` `item.total.toFixed(2)` requires numeric `total`; `CartImagesSwiper`/`ImagesSwiper` require `product.images` array; `BrandCard` requires `item.categories` array; `DealsDetails` requires `deal.user.facility_type` when `deal.user` exists; `DealsOffers` requires `deal.offers` array.
9. `Switcher` without `name` prop posts key `"undefined"`; no error handler.
10. `BasePagination.changePage` pushes the ref object (`page`) rather than `page.value`.
11. `TopGrossingItems` references undefined `Items`/`topSellingItems`.
12. `NotificationsCard` GET uses leading slash `/notifications/{id}` (still resolves under `/api/provider` with axios' combineURLs).

#### D.9 Hard-coded secrets
- `Map1.vue:69` — Google Maps API key hard-coded (`AIza…` value REDACTED). Used client-side for geocoding.

#### D.10 Absolute URLs outside `/api/provider`
- `BaseFile`: default `POST {VITE_GENERAL_URL}/general/attachments` = `{host}/api/general/attachments` (override via `baseUrl`, path via `attachment`).
- `BaseFileMulti`: default `POST {host}/api/general/multi-attachments`; delete `DELETE {VITE_GENERAL_URL}{deleteUrl}/{id}` (callers: `deleteUrl="/general/attachments"` → `{host}/api/general/attachments/{id}`).
- `inputs/BaseSelect` / `inputs/BaseTreeSelect` accept `baseUrl` to escape `/api/provider` (callers decide; e.g. could be `VITE_GENERAL_URL`).
- External: Google geocode (Map1), Google Maps directions link (DealsDetails, anchor only).

---


## II.2 `src/views/company/menu-setup/**` (UNROUTED — dead)

Scope root: `D:\Ewan-Vue-Provider\Ewan-Vue-Provider\src\views\company\menu-setup` (paths below are relative to it).
All calls use the **global `axios`** (`import axios from "axios"`) → baseURL `{host}/api/provider`, Bearer token + `Accept-language` headers. **No `apiV1` / `apiV2` / `fetchData` / `this.axios` usage anywhere in this scope.** Only absolute URLs come from shared upload components (`BaseFile`, `BaseFileMulti`) that use `VITE_GENERAL_URL` (`{host}/api`).

> ### HEADLINE FINDING — this whole folder is ORPHANED (not routed)
> `src/router/index.ts` (1882 lines) contains **no** route for `/menu-setup/**` and no import of any `views/company/menu-setup/*` file; no `import.meta.glob` exists in `src`. The only references to `/menu-setup` outside this folder are breadcrumbs in `views/company/brands/Trashes.vue` and `views/company/store-setup/dine-in-areas/Trashes.vue` (copy-paste). Several files also import components that **do not exist** (`@/components/cards/TaxRate.vue`, `@/components/cards/Surchargers.vue`, `@/components/cards/ModifiersGroup.vue`, `@/components/cards/franchise/FranchiseCard.vue`, `./show/Details.vue|Owner.vue|Subscription.vue`) and assets that do not exist (`@/assets/images/surchargers.png`) — Vite would fail to build them, which only works today because nothing imports them.
> **Consequence for the .NET rewrite:** none of the endpoints below are reachable from the current provider portal UI. They are documented exhaustively anyway (per brief) because they describe the intended Laravel menu/pricing contract and may be re-enabled. Treat every entry as **LOW priority / unreachable unless routes are added**. Endpoints that are ALSO used by routed screens elsewhere (e.g. `availabilities`, `all_category`, `is_active/{id}`, `delete_ids`, `restore_ids`, `delete_availability`, general attachments) must be cross-checked against other notes files.

---

### B. API call inventory

Legend: client = `axios` (global) unless noted; "comp:X" = HTTP made by global component X due to a prop set in this file. URL column is relative to `{host}/api/provider/` unless marked ABS.

#### B.1 food-icons

**#1** `food-icons/index.vue:176` | axios | GET | `food_icon`
- Query: `page = route.query.page || 1`.
- Response: `res.data.data[]` → table rows; `res.data.meta` → paginator (only `meta.total` is mutated on remove; no `<base-pagination>` rendered on this page). Template reads per row: `item.image` (img src, full URL), `item[$i18n.locale].name` and `item[$i18n.locale].desc` (i.e. **`item.ar.name`, `item.en.name`, `item.ar.desc`, `item.en.desc`** — desc is Quill HTML), `item.is_active` (boolean, used as switch v-model), `item.id`.
- Edit prefill (`openEdit` :205-215): `item.ar.name`, `item.en.name`, `item.ar.desc`, `item.en.desc`, `item.image` (preview), `item.id`, `item.is_active`.
- Errors swallowed.

**#2** `food-icons/index.vue:308` | axios | POST | `food_icon` (create) or `` `food_icon/${values.id}` `` (edit, with `_method=PUT`)
- FormData: `_method`="PUT" (edit only), `is_active` = `+initialValues.is_active` (**"1"/"0"**), `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]` (Quill HTML strings; may be `null` → sent as string "null" if untouched? schema requires them), `image` = value from attachment upload (`initialValues.icon` = `res.data.data` of `/general/attachments`, NOT a File) — sent only when a new image was uploaded.
- Response: `res.data.message` → `toast.success(t(res.data.message))` (message is passed through i18n `t()`); `res.data.data` = full food icon object (same shape as list row) → replaces row (edit) or `unshift` (create).
- Error: `toast.error(e.response.data.message)`.

**#3** `food-icons/index.vue:27` | comp:BaseFile | POST ABS `{host}/api/general/attachments` | FormData `file`, `model="food_icons"`, `attachment_type="image"` → `res.data.data` stored as `initialValues.icon` → sent as `image` in #2. (`multiple` attr is passed but BaseFile uploads only `acceptFiles[0]`.)

**#4** `food-icons/index.vue:91` | comp:GlobalSwitcher | POST `is_active/{item.id}` | FormData `model=food_icons`, `is_active` 0/1, `_method=PUT`.

**#5** `food-icons/index.vue:103` | comp:ActionMenu (`name="food_icon"`, edit+archive) | DELETE `food_icon/{item.id}` | toast `res.data.messages ?? res.data.message`.

**#6** `food-icons/Trashes.vue:120` | axios | GET | `food_icon/trashed`
- Query: `page`.
- Response: `res.data.data[]` rows: `image`, `ar|en.name`, `ar|en.desc` (via `item[$i18n.locale]`), `deleted_at` (displayed raw as title — string), `id`. `res.data.meta.total`.

**#7** `food-icons/Trashes.vue:40` | comp:Restore | POST `food_icon/restore/{item.id}` | FormData `_method=PUT`. (BUG: a single `showArchive` flag with the Restore rendered inside every row → all rows' Restore modals open at once; whichever is confirmed restores that row's id.)

#### B.2 item-discount

**#8** `item-discount/index.vue:195` | axios | GET | `item_discount`
- Query: `keyword` (`route.query.keyword || ""`), `is_active` (`route.query.status || ""` — values `1` / `"0"` / `""`), `amount_type` (`route.query.type || ""`: `value|percentage|""`), `page` (`+route.query.page || 1`).
- Response: `res.data.data[]`: `id`, `name` (localized string), `amount_value` (displayed), `amount_type` (`"value"|"percentage"`, passed through `$t()`), `is_active` (bool). `res.data.meta` → `<base-pagination>` (`last_page`), `meta.total` decremented.

**#9** `item-discount/index.vue:19` | comp:MultiArchive | POST `delete_ids` | FormData `model=item_discounts`, `ids[i]` (selected row ids).

**#10** `item-discount/index.vue:65` | comp:GlobalSwitcher | POST `is_active/{id}` | `model=item_discounts`.

**#11** `item-discount/index.vue:69` | comp:ActionMenu (`name="item_discount"`) | DELETE `item_discount/{id}`.

**#12** `item-discount/Form.vue:244` | axios | POST | `item_discount` or `` `item_discount/${route.params.id}` `` (+`_method=PUT`)
- FormData (exact order/keys):
  - `_method`="PUT" (edit)
  - `from_day` (date `yyyy-MM-dd`), `from_time` (`hh:mm AM/PM`), `to_day`, `to_time` — from ScheduleDiscount step
  - `ar[name]`, `en[name]`
  - `is_active` = 0/1, `have_surcharge` = 0/1
  - `amount_type` = `"value"|"percentage"`
  - `amount_value` = value (if type value) or percentage (else)
  - `products[i]` = product id (from FoodItems step checkboxes)
  - `availability[i][availability_type]` = option `.type`, `availability[i][availability_id]` = option `.id`, `availability[i][id]` = existing pivot id (edit only, when present)
  - `order_type` = **JSON string** object `{ "<orderTypeName>": true|false, ... }` (keys = keys returned by `GET order_types`)
  - `order_type_aggregators` = **JSON string** object `{ "<aggregatorName>": bool }` (keys from `GET order_type_aggregators`)
- Response: `res.data.message` (toast after 300ms) → redirect `/menu-setup/item-discount`. Error `e.response.data.message`.

**#13** `item-discount/Form.vue:279` | axios | GET | `` `item_discount/${route.params.id}` ``
- Reads `res.data.data`: `ar.name`, `en.name`, `is_active`, `have_surcharge`, `amount_type`, `amount_value`, `products[].id`, `from_day`, `to_day`, `from_time`, `to_time` (all nullable → `""`), `availability[]` → `{ id: el.availability.id (NOT optional-chained: availability must be non-null), type: el.availability_type, name: el.availability?.complete_name ?? el.availability?.name, availability_id: el.id }`.
- No `.catch` → on error the skeleton loader spins forever.

**#14** `item-discount/Trashes.vue:172` | axios | GET | `item_discount/trashed`
- Query: `keyword`, `is_active` (`route.query.status` — no status filter input on this page), `amount_type`, `page`.
- Rows: `name`, `amount_value`, `amount_type`, `deleted_at` (column header "Date"; no slot → raw value), `added_by.full_name` (optional), `id`. `meta.total`. (Note: no `<base-pagination>` rendered.)

**#15** `item-discount/Trashes.vue:9` | comp:MultiArchive | POST `restore_ids` | `model=item_discounts`, `ids[i]`, `_method=PUT`.

**#16** `item-discount/Trashes.vue:57` | comp:Restore | POST `item_discount/restore/{id}` | `_method=PUT`.

**#17** `item-discount/steps/Availability.vue:79` | axios | GET | `availabilities`
- Response `res.data.data[]` → AvailabilitySelect options: each `{id, name (or full_name), type}`. `type` is echoed back as `availability_type`. Option label default `name`.

**#18** `item-discount/steps/Availability.vue:5` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | FormData `id=<availability pivot id>`, `model=discount_availability` (only for chips that came from the server, i.e. have `availability_id`).

**#19** `item-discount/steps/FoodItems.vue:86` | axios | GET | `all_category` → `res.data.data[]` `{id, name}` → BaseCheckbox groups.

**#20** `item-discount/steps/FoodItems.vue:8` | comp:BaseCheckbox | GET `products?category_id={categoryId}` → `res.data.data[]` `{id, name, image}`; selected ids collected into `products[]`.

**#21** `item-discount/steps/OrderTypes.vue:78` | axios | GET | `order_types`
- Query: `id = route.params.id || ""`, `type = "item_discounts"`.
- Response `res.data.data` = **object map** `{ "<orderTypeKey>": bool }` → rendered as switches labelled `$t(key)`; submitted back as `order_type` JSON.

**#22** `item-discount/steps/OrderTypes.vue:103` | axios | GET | `order_type_aggregators` | params `id`, `type="item_discounts"` | `res.data.data` = map `{aggregatorKey: bool}` → `order_type_aggregators` JSON.

#### B.3 item-modifiers

**#23** `item-modifiers/index.vue:171` | axios | GET | `item_modifier` | params `keyword`, `page` (`+route.query.page||1`)
- Rows: `id`, `name`, `modifier.name` (header key `"modifier.name"`, Vuetify nested key → plain text), `sub_modifier.name`, `is_active`. `res.data.meta` → pagination (`last_page`, `total`).

**#24** `item-modifiers/index.vue:241` | axios | POST | `item_modifier/excel-import` | FormData `file` = raw File (BaseFile `return-file`; accept csv/xlsx/xls) | toast `res.data.message`; error `e.response.data.message`; then re-fetch.

**#25** `item-modifiers/index.vue:255` | axios | GET | `item_modifier/excel-template` | `responseType: "blob"` → Blob download (uses `res.data.type` as MIME; no filename set).

**#26** `item-modifiers/index.vue:271` | axios | GET | `item_modifier/excel-export` | blob download. (No query params — export ignores current keyword filter.)

**#27** `item-modifiers/index.vue:34` | comp:MultiArchive | POST `delete_ids` | `model=item_modifiers`.

**#28** `item-modifiers/index.vue:75` | comp:GlobalSwitcher | `model=item_modifiers`.

**#29** `item-modifiers/index.vue:79` | comp:ActionMenu `name="item_modifier"` | DELETE `item_modifier/{id}`.

**#30** `item-modifiers/Form.vue:102` | axios | POST | `item_modifier` or `item_modifier/{route.params.id}` (+`_method=PUT`)
- FormData:
  - `is_mandatory_price` 0/1, `is_active` 0/1
  - `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]` (plain textarea; may be "" )
  - `visibility` = JSON string `{key: bool}` (keys from `GET visibility`)
  - `aggregators_visibility` = JSON string `{key: bool}` (keys from `GET aggregators_visibility`)
  - `modifier_id` (selected modifier group id), `sub_modifier_id`
  - `prices[i][type]` = price channel enum **`rule_based_value | online | dine_in | carhop | delivery | take_away`**; `prices[i][availability_type]` = availability `.type`; `prices[i][availability_id]` = availability `.id`; `prices[i][id]` = existing price row id (edit only); `prices[i][price]` sent if truthy **or == 0**.
  - `aggregators_prices[i][type]` = aggregator key (from aggregators_visibility map key); `[availability_type]`, `[availability_id]`, `[id]` (edit), `[price]` (if truthy or 0).
- Response: `res.data.message` toast → redirect `/menu-setup/item-modifiers`. Error `e.response.data.message`.

**#31** `item-modifiers/Form.vue:143` | axios | GET | `item_modifier/{id}`
- Reads: `aggregators_prices[]` `{id, type (aggregator key), availability_type, price, availability{id, complete_name|name}}` (grouped by `type`); `prices[]` `{id, type (channel enum), availability_type, price, availability{...}}` — grouped into keys `RuleBasedValue|Online|DineIn|Carhop|Delivery|TakeAway` via `getComponentName(el.type)` (snake → PascalCase); `ar.name`, `en.name`, `ar.desc`, `en.desc`, `modifier?.id`, `sub_modifier?.id`, `is_active`, `is_mandatory_price`.
- BUG (contract-affecting): grouping for `prices` uses `Object.keys(prices).find(key => prices[key] === getComponentName(el.type))` → never matches, and if it did `found` is a string (`found.push` would throw). Effect: **only the last price per channel survives** (each subsequent price of the same channel overwrites `prices[Channel]`). Backend returning several prices for the same channel will lose data in the UI and on re-save. No `.catch`.

**#32** `item-modifiers/Trashes.vue:154` | axios | GET | `item_modifier/trashed` | params `page`, `keyword` | rows: `name`, `modifier.name`, `sub_modifier.name`, `deleted_at`, `added_by.full_name`, `id`; `meta.total`.

**#33** `item-modifiers/Trashes.vue:10` | comp:MultiArchive | POST `restore_ids` | `model=item_modifiers`, `_method=PUT`.

**#34** `item-modifiers/Trashes.vue:63` | comp:Restore | POST `item_modifier/restore/{id}`.

**#35** `item-modifiers/steps/Form.vue:19` | comp:BaseSelect `url="all_modifier"` | GET `all_modifier` → `[{id, name}]`; `@change` → #36.

**#36** `item-modifiers/steps/Form.vue:810` | axios | GET | `` `modifier/${id}/sub_modifier` `` → `res.data.data[]` `{id, name}` options for sub-group select. No catch.

**#37** `item-modifiers/steps/Form.vue:820` | axios | GET | `availabilities` → `[{id, name, type}]` used as option list for all 6 price channels and for every aggregator; then triggers #39.

**#38** `item-modifiers/steps/Form.vue:843` | axios | GET | `visibility` | params `id=route.params.id||""`, `type="item_modifiers"` | `res.data.data` = map `{key: bool}` → switches labelled `$t('LABELS.availableOn', {name: $t(key)})`.

**#39** `item-modifiers/steps/Form.vue:867` | axios | GET | `aggregators_visibility` | params `id`, `type="item_modifiers"` | map `{aggregatorKey: bool}` → both the visibility switches AND the list of aggregator pricing sections (one FieldArray per key; heading `$t(key)`).

**#40** `item-modifiers/steps/Form.vue:90,142,188,238,285,332,389` | comp:Deleter (7 sites) | POST `delete_availability` | FormData `id=<price row id>`, `model="item_modifier_pricing"` (for rows loaded from server).

#### B.4 menu-items (products)

**#41** `menu-items/index.vue:280` | axios | GET | `product` (params via `URLSearchParams`)
- Query: `keyword`; `type` (`regular|combo|scale|""`); `page` = **`route.query.type || +route.query.page || 1`** (BUG: when a type filter is set, `page` is sent as the type string, e.g. `page=combo`); `is_active` (`0|1|""`); `category_id[i]` = each id in `JSON.parse(route.query.subcategory)` (sub-category filter is sent under **category_id[]**); `category[i]` = each id in `JSON.parse(route.query.category)`.
- Rows: `id`, `image` (URL), `name`, `category?.name`, `sub_category?.name`, `type` (translated with `$t`), `is_active`. `res.data.meta` → pagination.

**#42** `menu-items/index.vue:298` | axios | GET | `all_category` → `res.data` used as `{data: [...]}`; `data[]` `{id, name}` → category filter options; `data[0].id` used for #43.

**#43** `menu-items/index.vue:306` | axios | GET | `` `all_sub_category/${category.data[0].id}` `` → `res.data.data[]` `{id, name}` → sub-category filter options (only sub-categories of the FIRST category).

**#44** `menu-items/index.vue:370` | axios | POST | `product/excel-import` | FormData `file` (raw File).

**#45** `menu-items/index.vue:385` | axios | GET | `product/excel-template` | blob.

**#46** `menu-items/index.vue:401` | axios | GET | `product/excel-export` | blob (no filters).

**#47** `menu-items/index.vue:37` | comp:MultiArchive | POST `delete_ids` | `model=products`.

**#48** `menu-items/index.vue:83` | comp:GlobalSwitcher | `model=products`.

**#49** `menu-items/index.vue:86` | comp:ActionMenu `name="product"` | DELETE `product/{id}`.

**#50** `menu-items/Form.vue:177` | axios | POST | `product` or `product/{route.params.id}` (+`_method=PUT`) — **the most complex payload in scope**
- FormData keys (exact):
  - `_method`="PUT" (edit)
  - `is_active` 0/1
  - `type` = `regular|combo|scale`
  - if `type=="scale"`: `unit_num` (number from input), `unit_id` (from `all_unit` select)
  - if `type=="regular"`: `upselling_items[i]` = upselling product id
  - `barcode` (required string)
  - `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`
  - `ar[slug]`, `en[slug]`, `ar[seo_url]`, `en[seo_url]`, `ar[meta_keywords]`, `en[meta_keywords]`, `ar[meta_desc]`, `en[meta_desc]` (optional strings; untouched → "" )
  - `category_id`, `sub_category_id`
  - (`tax_rate_id` — commented out, DEAD)
  - `images[i]` = each element of the `/general/multi-attachments` response array (`res.data.data`) — only when new images were uploaded in this session; existing images are not re-sent. If elements are objects they would serialize as "[object Object]" — backend contract must return scalars (ids/paths) from multi-attachments.
  - `food_icon[i]` = selected food icon `.id`
  - `availability_days[available_at]` = **JSON string** array of day codes, e.g. `["sat","sun","mon"]` (codes: `sat sun mon tue wed thu fri`)
  - `availability_days[is_available_24h]` 0/1
  - if NOT 24h: `availability_days[from_time]`, `availability_days[to_time]` (`hh:mm AM/PM`)
  - `availability_days[from_day]`, `availability_days[to_day]` (`yyyy-MM-dd`)
  - `visibility` = JSON string `{key: bool}` (keys from `item_lists` → `visibility`)
  - `aggregators_visibility` = JSON string `{key: bool}` (keys from `item_lists` → `aggregator_visibility`)
  - `combo_items[i][id]` (only when truthy — see bug note), `combo_items[i][ar][name]`, `combo_items[i][en][name]`, `combo_items[i][selection_num]`, `combo_items[i][productIDs][j]` (**camelCase key `productIDs`**), `combo_items[i][prices][k][availability_type]`, `combo_items[i][prices][k][availability_id]`, `combo_items[i][prices][k][price]`, `combo_items[i][prices][k][id]` (existing combo price id). Combos are sent whenever the in-memory list is non-empty, regardless of `type` (switching away from combo still sends them).
  - `prices[i][type]` (channel enum `rule_based_value|online|dine_in|carhop|delivery|take_away`), `prices[i][availability_type]`, `prices[i][availability_id]`, `prices[i][price]` **only if truthy (price 0 is omitted here, unlike item-modifiers)**, `prices[i][id]` (existing)
  - `aggregators_prices[i][type]` (aggregator key), `[availability_type]`, `[availability_id]`, `[id]` (existing), `[price]` (only if truthy)
- Response: `res.data.message` toast → redirect `/menu-setup/menu-items`. Error `e.response.data.message` (no per-field 422 handling).

**#51** `menu-items/Form.vue:230` | axios | GET | `product/{id}` — fields read from `res.data.data`:
  - `aggregators_prices[]`: `{id, type, availability_type, price, availability{id, complete_name, name}}` (note: for the 2nd+ entry of the same aggregator, `el.availability.id` is NOT optional-chained → availability must be non-null)
  - `prices[]`: same shape with `type` = channel enum, grouped by PascalCase channel (this file's grouping works correctly, unlike item-modifiers)
  - `combo[]`: `{id, en.name, ar.name, selection_num, products[] {id, name, image}, prices[] {id, availability_type, price, availability{id, name}}}` (combo price name uses `availability.name` only, no complete_name)
  - `sub_category` (full object, passed to steps form as `subCategory` prop — must contain `availability_days` incl. `available_at` JSON string, see #60)
  - `is_active`, `ar|en.name`, `ar|en.desc`, `type`, `unit_num`, `unit?.id`, `tax_rate?.id`, `barcode`, `sub_category?.id`, `category?.id`
  - `food_icons` (array of food icon objects used directly as selected chips: needs `id`, `name`, optionally `image`)
  - `availability_days?.{is_available_24h, from_day, to_day, from_time, to_time, available_at}` — `available_at` is expected to be a **JSON-encoded string** (parsed with `JSON.parse` if it is a valid JSON object/array string, else `[]`)
  - `ar|en.slug`, `ar|en.seo_url`, `ar|en.meta_desc`, `ar|en.meta_keywords`
  - `images[]` `{id, image}` (preview; `id` used for delete)
  - `upselling_products[]` `{id, name, image}`
  - No `.catch`.

**#52** `menu-items/Trashes.vue:150` | axios | GET | `product/trashed` | params `page` only | rows: `image`, `name`, `added_by.full_name`, `category.name`, `sub_category.name`, `type`, `deleted_at`, `id`; `meta.total`.

**#53** `menu-items/Trashes.vue:5` | comp:MultiArchive | POST `restore_ids` | `model=products`, `_method=PUT`.

**#54** `menu-items/Trashes.vue:53` | comp:Restore | POST `product/restore/{id}`.

**#55** `menu-items/steps/Form.vue:81` | comp:BaseSelect `url="all_unit"` (only when type=scale) | GET `all_unit` → `[{id, name}]`.

**#56** `menu-items/steps/Form.vue:89` | comp:BaseFileMulti (`modalName="products"`, `modalType="image"`, `delete-url="product/image"`) |
  - POST ABS `{host}/api/general/multi-attachments` FormData `data[i][attachment_type]=image`, `data[i][file]`, `data[i][model]=products` → `res.data.data` (array) → `images[]` in #50.
  - DELETE ABS `` `${VITE_GENERAL_URL}product/image/${image.id}` `` = **`http://{host}/apiproduct/image/{id}`** (missing slash — BROKEN), FormData body `{id}`. Intended endpoint is probably `{host}/api/product/image/{id}` (note: NOT under `/provider`).

**#57** `menu-items/steps/Form.vue:169,216,261,308,355,403,460` | comp:Deleter (7 sites) | POST `delete_availability` | `id=<price row id>`, `model="product_prices"`.

**#58** `menu-items/steps/Form.vue:597` | comp:BaseCheckbox (upselling modal) | GET `products?category_id={id}` + query `product_id={route.params.id}` when editing (route contains "menu-items") → `[{id, name, image}]`. Selected product objects shown with `product.image`, `product.name`.

**#59** `menu-items/steps/Form.vue:1118` | axios | GET | `item_lists` | params `type="products"`, `id=<route.params.id>` (only when editing)
- Response `res.data.data[]` = array of `{type, value}`:
  - `type:"visibility"` → `value` = map `{key: bool}` (switches)
  - `type:"aggregator_visibility"` → `value` = map `{aggregatorKey: bool}` (switches + one pricing section per key; heading shows raw key, not translated)
  - `type:"categories"` → `value` = `[{id, name}]` (category select options)
  - `type:"foodIcons"` → `value` = `[{id, name, image?}]` (food-icon chips; Select.vue shows `item.image || item.avatar`)
  - `type:"taxRates"` → stored, only used in commented-out template (DEAD)
  - any other `type` stored verbatim in `assetsOptions[type]`.
- Triggered after #61 succeeds; on error loader stops.

**#60** `menu-items/steps/Form.vue:1230` | axios | GET | `` `all_sub_category/${id}` `` → `res.data.data[]` sub-category objects. Required fields: `id`, `name`, **`availability_days.{from_day, to_day, from_time, to_time, is_available_24h, available_at}`** — selecting a sub-category emits the full object (`v-model:item`) and `setAvailabiltyLimit` does `JSON.parse(value.availability_days.available_at)` with **no null guard** (crash if `availability_days` missing/null) and parses `from_time`/`to_time` as `"hh:mm AM|PM"` strings (split on space and ":"). `available_at` must be a JSON string of day codes. No catch.

**#61** `menu-items/steps/Form.vue:1252` | axios | GET | `availabilities` → `[{id, name, type}]` (options for 6 channels, aggregators, and passed to combo modal).

**#62** `menu-items/steps/Form.vue:1414` | axios | GET | `all_category` → `[{id, name}]` (upselling modal + combo modal category trees).

Also read: `useAppStore().getSettings.scale_menu_item` (steps/Form.vue:41/624) — scale radio only shown when the app settings object (loaded elsewhere) has truthy `scale_menu_item`.

**#63** `menu-items/steps/combo/index.vue:30` | comp:BaseCheckbox | GET `products?category_id={id}` (+`product_id` when editing).

**#64** `menu-items/steps/combo/index.vue:69` | comp:Deleter | POST `delete_availability` | `id=<combo price id>`, `model="combo_prices"`.

**#65** `menu-items/steps/combo/ComboCard.vue:10` | comp:ActionMenu `name="product/combo"`, `:remove="true"` | DELETE `product/combo/{item.id}` (only when `item.id` truthy). BUG: a combo created in this session and then edited gets `id = new Date().getTime()` (combo/index.vue:165), so deleting it calls `DELETE product/combo/<timestamp>` (404) and saving sends `combo_items[i][id]=<timestamp>` to the backend (#50).

**#66 (DEAD, copy-paste)** `menu-items/steps/combo/Trashes.vue:78` | axios | GET | `franchise_group/trashed` (no params) — franchise-group trash screen pasted into the combo folder; imports missing `FranchiseCard.vue`; never routed.

**#67 (DEAD, copy-paste)** `menu-items/steps/combo/Trashes.vue:165` | axios | POST | `franchise_group` / `` `franchise_group/${values.id}` `` (+`_method=PUT`) FormData `is_active` 0/1, `ordering`, `ar[name]`, `en[name]`; reads `res.data.data[locale].name` — `toast`, `locale` are not imported/defined (would throw); no modal markup exists so `handleSubmit` is unreachable.

#### B.5 modifiers-group (modifier)

**#68** `modifiers-group/index.vue:125` | axios | GET | `modifier` | params `page` (`route.query.page||1`), `keyword` | `res.data.data[]` passed to missing `ModifiersGroup` card (fields unknown); `res.data.meta` → pagination.

**#69** `modifiers-group/index.vue:175` | axios | POST | `modifier/excel-import` | FormData `file`.

**#70** `modifiers-group/index.vue:189` | axios | GET | `modifier/excel-template` | blob.

**#71** `modifiers-group/index.vue:205` | axios | GET | `modifier/excel-export` | blob.

**#72** `modifiers-group/index.vue:38` + `modifiers-group/Trashes.vue:13` | comp:`ModifiersGroup` card with `url="modifier"` (and `:trashed="true"` in Trashes) — **component file does not exist**; contract unknown (presumably DELETE `modifier/{id}`, restore `modifier/restore/{id}`, switch).

**#73** `modifiers-group/Form.vue:85` | axios | POST | `modifier` or `modifier/{id}` (+`_method=PUT`)
- FormData: `is_active` 0/1; `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]`; `visibility` JSON string map; `aggregators_visibility` JSON string map; `availability[i][availability_type]`, `availability[i][id]` (edit, existing pivot), `availability[i][availability_id]`; `products[i]` = product id.
- Response `res.data.message` → redirect `/menu-setup/modifiers-group`.

**#74** `modifiers-group/Form.vue:120` | axios | GET | `modifier/{id}` | reads `ar.name`, `en.name`, `ar.desc`, `en.desc`, `is_active`, `products[].id`, `availability[]` → `{id: el.availability?.id, type: el.availability_type, name: el.availability?.complete_name (no `name` fallback here), availability_id: el.id}`. (Visibility arrays deliberately empty — the step re-fetches them with `id`.)

**#75** `modifiers-group/Trashes.vue:133` | axios | GET | `modifier/trashed` | params `keyword`, `page` → missing card.

**#76** `modifiers-group/steps/Form.vue:165` | axios | GET | `availabilities`.

**#77** `modifiers-group/steps/Form.vue:181` | axios | GET | `visibility` | `id`, `type="modifiers"` → map.

**#78** `modifiers-group/steps/Form.vue:205` | axios | GET | `aggregators_visibility` | `id`, `type="modifiers"` → map.

**#79** `modifiers-group/steps/Form.vue:238` | axios | GET | `all_category` → `[{id,name}]`.

**#80** `modifiers-group/steps/Form.vue:58` | comp:BaseCheckbox | GET `products?category_id={id}` (no `product_id` param — route is not menu-items).

**#81** `modifiers-group/steps/Form.vue:26` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | `model="modifier_availability"`.

#### B.6 modifiers-sub-group (sub_modifier)

**#82** `modifiers-sub-group/index.vue:194` | axios | GET | `sub_modifier` | params `keyword`, `page` | rows: `id`, `name`, `modifiers_count`, `min_num_of_selection`, `max_num_of_selection` (displayed via SmallDetailsCard title → must be string or number), `is_active`; `meta` → pagination.

**#83** `modifiers-sub-group/index.vue:257` | axios | POST | `sub_modifier/excel-import` | FormData `file`. (`toast` is NOT imported in this file → success toast throws inside setTimeout; error path `toast.error` also throws → user sees nothing.)

**#84** `modifiers-sub-group/index.vue:272` | GET `sub_modifier/excel-template` | blob.

**#85** `modifiers-sub-group/index.vue:288` | GET `sub_modifier/excel-export` | blob.

**#86** `modifiers-sub-group/index.vue:34` | comp:MultiArchive | POST `delete_ids` | `model=sub_modifiers`.

**#87** `modifiers-sub-group/index.vue:80` | comp:GlobalSwitcher | `model=sub_modifiers`.

**#88** `modifiers-sub-group/index.vue:96` | comp:ActionMenu `name="sub_modifier"` | DELETE `sub_modifier/{id}`.

**#89** `modifiers-sub-group/Form.vue:86` | axios | POST | `sub_modifier` or `sub_modifier/{id}` (+`_method=PUT`)
- FormData: `is_active` 0/1; `ar[name]`, `en[name]`; `min_num_of_selection`, `max_num_of_selection`; `ar[desc]`, `en[desc]`; `visibility` JSON map; `aggregators_visibility` JSON map; `availability[i][availability_type]`, `[availability_id]`, `[id]` (edit); `modifiers[i]` = selected modifier-group `.id`.
- Response `res.data.message` → redirect.

**#90** `modifiers-sub-group/Form.vue:121` | axios | GET | `sub_modifier/{id}` | reads `ar|en.name`, `modifiers[] {id, name}`, `min_num_of_selection`, `max_num_of_selection`, `ar|en.desc`, `is_active`, `availability[] {id, availability_type, availability{id, complete_name|name}}`.

**#91** `modifiers-sub-group/Trashes.vue:169` | axios | GET | `sub_modifier/trashed` | `page`, `keyword` | rows `name`, `modifiers_count`, `min_num_of_selection`, `max_num_of_selection`, `deleted_at`, `added_by.full_name`, `id`; `meta.total`.

**#92** `modifiers-sub-group/Trashes.vue:9` | comp:MultiArchive | POST `restore_ids` | `model=sub_modifiers`, `_method=PUT`.

**#93** `modifiers-sub-group/Trashes.vue:60` | comp:Restore | POST `sub_modifier/restore/{id}`.

**#94** `modifiers-sub-group/steps/Form.vue:209` | axios | GET | `all_modifier` → `[{id, name}]` (SingleSelect chips; selected objects → `modifiers[i]=.id`).

**#95** `modifiers-sub-group/steps/Form.vue:225` | axios | GET | `availabilities`.

**#96** `modifiers-sub-group/steps/Form.vue:239` | axios | GET | `visibility` | `id`, `type="sub_modifiers"`.

**#97** `modifiers-sub-group/steps/Form.vue:263` | axios | GET | `aggregators_visibility` | `id`, `type="sub_modifiers"`.

**#98** `modifiers-sub-group/steps/Form.vue:53` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | `model="sub_mod_availability"`.

#### B.7 order-discounts

**#99** `order-discounts/index.vue:198` | axios | GET | `order_discount` | params `keyword`, `is_active` (status `1`/`"0"`/""), `amount_type`, `page`
- Rows: `id`, `name`, `code` (column key, no slot → raw), `amount_value`, `amount_type` (`$t`), `currency` (shown after value when `amount_type=="value"`, `%` otherwise), `is_active`. `meta` → pagination.

**#100** `order-discounts/index.vue:19` | comp:MultiArchive | POST `delete_ids` | `model=order_discounts`.

**#101** `order-discounts/index.vue:63` | comp:GlobalSwitcher | `model=order_discounts`.

**#102** `order-discounts/index.vue:67` | comp:ActionMenu `name="order_discount"` | DELETE `order_discount/{id}`.

**#103** `order-discounts/Form.vue:208` | axios | POST | `order_discount` or `order_discount/{id}` (+`_method=PUT`)
- FormData: `from_day`, `from_time`, `to_day`, `to_time` (`yyyy-MM-dd` / `hh:mm AM|PM`); `ar[name]`, `en[name]`; `code`; `limit_per_user`; `max_number_of_used`; `min_order_cost`; `user_type` (`employee|client`); `is_active` 0/1; `have_surcharge` 0/1; `auto_apply_discount` 0/1; `amount_type` (`value|percentage`); `amount_value`; `max_value` (**only when percentage**); `availability[i][availability_type]`, `[availability_id]`, `[id]` (edit); `has_pos` 0/1; `has_online` 0/1; `pos_order_type` = JSON string `{posKey: bool}`; `online_order_type` = JSON string `{web_*/app_* key: bool}`.
- Response `res.data.message` → redirect `/menu-setup/order-discounts`.

**#104** `order-discounts/Form.vue:243` | axios | GET | `order_discount/{id}` | reads `ar|en.name`, `code`, `limit_per_user`, `max_number_of_used`, `min_order_cost`, `user_type`, `is_active`, `max_value`, `have_surcharge`, `auto_apply_discount`, `amount_type`, `amount_value`, `from_day`, `to_day`, `from_time`, `to_time`, `availability[]` (`el.availability.id` non-optional), `has_pos`, `has_online`. No catch.

**#105** `order-discounts/Trashes.vue:172` | axios | GET | `order_discount/trashed` | `keyword`, `is_active`, `amount_type`, `page` | rows `name`, `code`, `amount_value`, `currency` (always appended, even for percentage), `amount_type`, `deleted_at`, `added_by.full_name`, `id`; `meta.total`.

**#106** `order-discounts/Trashes.vue:9` | comp:MultiArchive | POST `restore_ids` | `model=order_discounts`, `_method=PUT`.

**#107** `order-discounts/Trashes.vue:53` | comp:Restore | POST `order_discount/restore/{id}`.

**#108** `order-discounts/steps/Availability.vue:76` | axios | GET | `availabilities`.

**#109** `order-discounts/steps/Availability.vue:5` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | `model="order_availability"`.

**#110** `order-discounts/steps/OrderTypes.vue:137` | axios | GET | `pos_order_type` | params `id`, `type="order_discounts"` | `res.data.data` map `{posKey: bool}` → checkboxes labelled `$t(key)`.

**#111** `order-discounts/steps/OrderTypes.vue:162` | axios | GET | `online_order_type` | params `id`, `type="order_discounts"` | `res.data.data` map; keys containing `"web_"` grouped under "website", keys containing `"app_"` under "Mobile Application", **other keys silently dropped** (and thus not re-submitted); labels `$t('LABELS.<key>')`.

#### B.8 payment-methods

**#112** `payment-methods/index.vue:235` | axios | GET | `payment_method`
- Response `res.data.data[]`: `id`, `is_active`, `type` (rendered `$t('LABELS.<type>')`), `availability[]` → `{id: item?.availability.id, type: item?.availability_type, name: item?.availability?.complete_name ?? el.availability?.name (wrong fallback — `el` is the payment method), availability_id: item?.id}`. Errors swallowed (loader stays forever on error).

**#113** `payment-methods/index.vue:256` | axios | GET | `aggregator_payment_method` | same shape as #112.

**#114** `payment-methods/index.vue:276` | axios | GET | `availabilities`.

**#115** `payment-methods/index.vue:185` | axios | POST | `` `payment_method/${selectedId}` `` (used for BOTH normal and aggregator payment methods)
- FormData: `_method=PUT`; `is_active` = `+initialValues.is_active` — **always `1`** (initialValues.is_active is never updated) ⇒ saving availability re-activates a deactivated method; `availability[i][availability_type]`, `[availability_id]`, `[id]` (existing).
- Response: `res.data.message` toast; `res.data.data` = updated method `{type, availability[] {id, availability_type, availability{id, complete_name, name}}}` matched by `type` (not id) into both lists. (`setData` fallback references undefined `el` → ReferenceError if `complete_name` is nullish.)

**#116** `payment-methods/index.vue:17` and `:48` | comp:GlobalSwitcher (2 sites) | POST `is_active/{id}` | `model=payment_methods`.

**#117** `payment-methods/index.vue:25` and `:55` | comp:Deleter (2 sites) | POST `delete_availability` | `id=<availability pivot id>`, `model="payment_availability"`. (Line 28: fallback `<button @remove=...>` never fires — dead UI.)

**#118** `payment-methods/index.vue:72` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | `model="payment_availability"`.

#### B.9 surchargers (surcharge)

**#119** `surchargers/index.vue:75` | axios | GET | `surcharge` | `page` → rows passed to missing `Surchargers` card (fields unknown); `meta` → pagination.

**#120** `surchargers/index.vue:23` + `surchargers/Trashes.vue:13` | comp:`Surchargers` card — **component file does not exist** (contract unknown: presumably DELETE `surcharge/{id}`, restore).

**#121** `surchargers/Form.vue:82` | axios | POST | `surcharge` or `surcharge/{id}` (+`_method=PUT`)
- FormData: `is_active` 0/1; `amount_type` (`value|percentage`); `amount_value`; `ar[name]`, `en[name]`; `order_type` JSON map; `order_type_aggregators` JSON map; `availability[i][availability_type]`, `[availability_id]`, `[id]` (edit).
- Response `res.data.message` → redirect `/menu-setup/surchargers`.

**#122** `surchargers/Form.vue:117` | axios | GET | `surcharge/{id}` | reads `is_active`, `ar|en.name`, `amount_type`, `amount_value`, `availability[]` (`el.availability.id` non-optional). No catch.

**#123** `surchargers/Trashes.vue:82` | axios | GET | `surcharge/trashed` | `keyword`, `page`.

**#124** `surchargers/steps/Form.vue:233` | axios | GET | `availabilities`.

**#125** `surchargers/steps/Form.vue:248` | axios | GET | `order_types` | `id`, `type="surcharges"` → map.

**#126** `surchargers/steps/Form.vue:273` | axios | GET | `order_type_aggregators` | `id`, `type="surcharges"` → map.

**#127** `surchargers/steps/Form.vue:63` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | `model="surcharge_availability"`.

#### B.10 tax-rates

**#128** `tax-rates/index.vue:152` | axios | GET | `tax_rate` | `page` → rows to missing `TaxRate` card; edit prefill (`openEdit` :181-199) reads `ar.name`, `en.name`, `percentage`, `is_applied_in_open_item`, `is_applied_in_new_item`, `id`, `is_active`, `availability[] {id, availability_type, availability{id, complete_name|name}}` (`el.availability.id` non-optional). `meta` → pagination.

**#129** `tax-rates/index.vue:295` | axios | POST | `tax_rate` or `` `tax_rate/${values.id}` `` (+`_method=PUT`)
- FormData: `is_active` 0/1, `is_applied_in_open_item` 0/1, `is_applied_in_new_item` 0/1, `ar[name]`, `en[name]`, `percentage` (1..100), `availability[i][availability_type]`, `[availability_id]`, `[id]` (edit). (`ordering` commented out — DEAD.)
- Response `res.data.message`; `res.data.data` = full tax rate (same shape as list row) → replace/unshift.

**#130** `tax-rates/index.vue:325` | axios | GET | `availabilities`.

**#131** `tax-rates/index.vue:76` | comp:AvailabilitySelect→Deleter | POST `delete_availability` | `model="tax_rate_availability"`.

**#132** `tax-rates/index.vue:22` + `tax-rates/Trashes.vue:11` | comp:`TaxRate` card — **component file does not exist**.

**#133** `tax-rates/Trashes.vue:71` | axios | GET | `tax_rate/trashed` | `page`.

**Total: 133 numbered call-site entries** (some entries aggregate several identical component sites: #40 = 7, #57 = 7, #72 = 2, #116 = 2, #117 = 2, #120 = 2, #132 = 2 → **146 individual call sites** if counted per line).

---

### C. Per-screen summary

(Intended routes inferred from `router-link`/breadcrumbs; **none are registered in the router**.)

| Screen | Intended route | Function | Calls |
|---|---|---|---|
| `index.vue` | `/menu-setup` | Tile hub linking to all menu-setup sub-screens (also `/menu-setup/categories`, `/menu-setup/sub-categories` which are outside this folder). No HTTP. | — |
| `Home.vue` / `*/Home.vue` | parent shells | `<router-view/>` only. | — |
| `items/index.vue` | (`/menu/...`) | Static mock category grid (hard-coded "Dolma & Pasta"); no HTTP — DEAD prototype. | — |
| `food-icons/index.vue` | `/menu-setup/food-icons` | List + modal create/edit of food icons (bilingual name/desc HTML, image upload, active). | #1–#5 |
| `food-icons/Trashes.vue` | `/menu-setup/food-icons/archived` | Archived food icons + restore. | #6–#7 |
| `item-discount/index.vue` | `/menu-setup/item-discount` | Item discount list, filters (status/type/keyword), bulk archive, toggle. | #8–#11 |
| `item-discount/Form.vue` + steps | `/menu-setup/item-discount/form[/:id]` | 5-step wizard: details → availability → food items → schedule → order types; single POST at the end. | #12–#13, #17–#22 |
| `item-discount/Trashes.vue` | `.../archived` | Archived discounts, bulk/single restore. | #14–#16 |
| `item-modifiers/index.vue` | `/menu-setup/item-modifiers` | Item modifier list, excel import/template/export, bulk archive, toggle. | #23–#29 |
| `item-modifiers/Form.vue` + `steps/Form.vue` | `.../form[/:id]` | Modifier item with group/sub-group, 6 price channels × availability, aggregator prices, visibility maps. | #30–#31, #35–#40 |
| `item-modifiers/Trashes.vue` | `.../archived` | Archive list + restore. | #32–#34 |
| `menu-items/index.vue` | `/menu-setup/menu-items` | Product list, side filters (status/type/category/subcategory), excel import/template/export, bulk archive, toggle. | #41–#49 |
| `menu-items/Form.vue` + `steps/Form.vue` + `steps/combo/*` | `/menu-setup/menu-items/form[/:id]` | Product create/edit: type regular/combo/scale, images, category/sub-category, prices per channel & aggregator, availability days/dates/times, food icons, visibility, upselling, combos, SEO. | #50–#51, #55–#65 |
| `menu-items/Trashes.vue` | `.../archived` | Archived products + restore. | #52–#54 |
| `menu-items/steps/combo/Trashes.vue` | — | Franchise-group trash copy — DEAD. | #66–#67 |
| `modifiers-group/index.vue` | `/menu-setup/modifiers-group` | Modifier group list (missing card), excel import/template/export. | #68–#72 |
| `modifiers-group/Form.vue` + steps | `.../form[/:id]` | Modifier group: names/desc, availability, visibility maps, product assignment. | #73–#74, #76–#81 |
| `modifiers-group/Trashes.vue` | `.../archived` | Archived groups (missing card). | #72, #75 |
| `modifiers-sub-group/index.vue` | `/menu-setup/modifiers-sub-group` | Sub-group list, excel, bulk archive, toggle. | #82–#88 |
| `modifiers-sub-group/Form.vue` + steps | `.../form[/:id]` | Sub-group: names, modifier groups, min/max selection, desc, availability, visibility. | #89–#90, #94–#98 |
| `modifiers-sub-group/Trashes.vue` | `.../archived` | Archive + restore. | #91–#93 |
| `order-discounts/index.vue` | `/menu-setup/order-discounts` | Order discount (coupon) list, filters, bulk archive, toggle. | #99–#102 |
| `order-discounts/Form.vue` + steps | `.../form[/:id]` | 4-step wizard: details (coupon code, limits, used-by, value/percentage+max) → availability → schedule → POS/online order types. | #103–#104, #108–#111 |
| `order-discounts/Trashes.vue` | `.../archived` | Archive + restore. | #105–#107 |
| `payment-methods/index.vue` | `/menu-setup/payment-methods` | Toggle payment methods & aggregator payment methods; assign availability per method. | #112–#118 |
| `surchargers/index.vue` | `/menu-setup/surchargers` | Surcharge list (missing card). | #119–#120 |
| `surchargers/Form.vue` + steps | `.../form[/:id]` | Surcharge: names, value/percentage, availability, order types & aggregator order types. | #121–#122, #124–#127 |
| `surchargers/Trashes.vue` | `.../archived` | Archived surcharges (missing card). | #120, #123 |
| `tax-rates/index.vue` | `/menu-setup/tax-rates` | Tax rate list (missing card) + modal create/edit (names, %, availability, applied-in flags, active). | #128–#132 |
| `tax-rates/Trashes.vue` | `.../archived` | Archived tax rates (missing card). | #132–#133 |
| `*/Show.vue` (6 copies) | — | Imports non-existent `./show/Details.vue`, `Owner.vue`, `Subscription.vue`; static placeholder — DEAD. | — |

---

### D. Other observations

#### D.1 Realtime / storage / permissions
- No pusher/echo/socket/firebase usage. No `localStorage`/`sessionStorage`/cookie access in scope. No `checkPermission` calls. Reads Pinia `useAppStore().getSettings.scale_menu_item` (menu-items steps/Form.vue:624/41).
- i18n: all labels via `$t`; backend **keys are rendered through i18n** in many places, so the backend must keep the exact key strings: visibility/aggregator/order-type map keys (`$t(item.name)`, `$t('LABELS.availableOn',{name:$t(key)})`), `online_order_type` keys (`$t('LABELS.<key>')`), payment method `type` (`$t('LABELS.<type>')`), product `type` (`$t(item.type)`), `amount_type` (`$t(item.amount_type)`), food-icon success message (`t(res.data.message)`), MultiArchive errors (`t(err.response.data.message)`).
- Localized payloads: lists use pre-localized `name` (server must localize by `Accept-language`), while detail/edit endpoints and food-icon/tax-rate list rows must expose **both** `ar{...}` and `en{...}` sub-objects.

#### D.2 Dead / commented-out / unreachable (marked DEAD)
- DEAD (whole folder): not routed (see headline).
- DEAD: `items/index.vue` (static mock), all six `Show.vue` (missing imports), `menu-items/steps/combo/Trashes.vue` (franchise-group copy, #66–#67, undefined `toast`/`locale`, no modal markup), `menu-items/steps/combo/Home.vue`.
- DEAD (commented): `menu-items/Form.vue:89` `tax_rate_id`; `menu-items/steps/Form.vue:99-137` tax-rate radios (`assetsOptions.taxRates`); `menu-items/index.vue:291-294` Promise.all of `all_category` / `all_sub_category`; `food-icons/index.vue:249-256,275` & `tax-rates/index.vue:64-71,230-237,281` `ordering`; `item-modifiers/steps/Form.vue:38-54` SingleSelect availabilities; `modifiers-sub-group/steps/Form.vue:20-30` BaseSelect `all_modifier` multi; `modifiers-group/Form.vue:124-146` & `modifiers-sub-group/Form.vue:125-146` parsing `result.visibility`/`result.aggregators_visibility` (as JSON arrays of single-key objects) — hint that detail endpoints once returned those fields; `item-discount/steps/Availability.vue:92-112` setData.
- Unused functions: `exportItme()` in four index files.
- Missing components/assets referenced: `components/cards/TaxRate.vue` (food-icons/Trashes, menu-items/Trashes, modifiers-sub-group/Trashes, surchargers/index, tax-rates/index+Trashes), `components/cards/Surchargers.vue`, `components/cards/ModifiersGroup.vue`, `components/cards/franchise/FranchiseCard.vue`, `assets/images/surchargers.png`.

#### D.3 Bugs that affect the contract
1. `menu-items/index.vue:262` — `page` param = `route.query.type || page` → `page=regular|combo|scale` when type filter set.
2. `menu-items/index.vue:267-276` — sub-category filter sent as `category_id[i]`, category filter as `category[i]` (naming inverted vs. intuition; backend must accept exactly these).
3. `menu-items/index.vue:296-311` — sub-category filter options come only from the first category (`all_sub_category/{firstCategoryId}`).
4. `BaseFileMulti` delete for product images → `http://{host}/apiproduct/image/{id}` (missing `/`), method DELETE with FormData `{id}` (#56).
5. `item-modifiers/Form.vue:176-215` — price grouping bug: only the last price per channel is kept when loading.
6. `menu-items/Form.vue:156,171` — `prices[i][price]` / `aggregators_prices[i][price]` omitted when price is `0` (item-modifiers sends 0). Backend should treat missing price as null.
7. `combo/index.vue:165` — fake timestamp ids for unsaved combos leak into `combo_items[i][id]` and into `DELETE product/combo/{timestamp}`.
8. `payment-methods/index.vue:174` — `is_active` always sent as `1` on availability save (re-activates).
9. `payment-methods/index.vue:204,214,244,265` — fallback `el.availability?.name` uses wrong/undefined variable; backend should always supply `availability.complete_name` to avoid crash/blank labels.
10. `DiscountDetails.vue` (item-discount :195-196; order-discounts :392-397) read `nameAr.value`, `nameEn.value`, `couponCode.value`, `maxNum.value`, `limitPerUser.value`, `minCost.value` from **undeclared identifiers** — they resolve to `window[id]` DOM inputs (browser named-access on element ids), i.e. raw input `.value` strings. Works only by accident.
11. `menu-items/steps/Form.vue:1494` — `JSON.parse(value.availability_days.available_at)` without null check → sub-category (and product.sub_category) MUST carry `availability_days.available_at` as a JSON string; `from_time`/`to_time` must be `"hh:mm AM|PM"`.
12. `modifiers-sub-group/index.vue:259,266` — `toast` not imported.
13. `food-icons/Trashes.vue:36-44` — single `showArchive` flag opens Restore for every row.
14. Many detail GETs have no `.catch` (#13, #31, #51, #60, #104, #122) and several map `el.availability.id` without optional chaining → server must never return a null `availability` relation inside `availability[]`/`prices[]`.
15. `order-discounts/steps/OrderTypes.vue:181-196` — online order-type keys not containing `web_`/`app_` are dropped and never re-submitted.
16. Payload booleans: flags are sent as `"1"/"0"` (`+bool`) in FormData; but booleans INSIDE JSON-string fields (`visibility`, `aggregators_visibility`, `order_type`, `order_type_aggregators`, `pos_order_type`, `online_order_type`) are JSON `true/false` (whatever the GET map returned — if backend returns 0/1 in the map, they round-trip as 0/1).

#### D.4 Admin-portal copy-paste
- `menu-items/steps/combo/Trashes.vue` (franchise group, `/brand-settings/franchise-group/*`).
- `items/index.vue` (static categories mock, breadcrumbs to `/menu`, `/settings`).
- `Show.vue` ×6 (company details placeholder: `name`, `country{name,image}`, `time_zone`, `phone`).
- Commented sample data in `modifiers-group/Trashes.vue:69-118` contains a real-looking storage URL on an `aait-d.com` host (not a secret).

#### D.5 Secrets
- None found in scope.

---


## II.3 `src/views/company/{store-setup (UNROUTED), orders, products}/**`

Scope: `src/views/company/store-setup/**`, `src/views/company/orders/**`, `src/views/company/products/**` of D:\Ewan-Vue-Provider\Ewan-Vue-Provider. Every file read in full (cat -n). Base for relative URLs with global axios = `{host}/api/provider/`; apiV2 = `{host}/api/v2/provider/`.

### HEADLINE FINDINGS (read first)

1. **The whole `store-setup/` folder is UNROUTED / dead code.** `src/router/index.ts` has no route importing any `views/company/store-setup/*` file (grep for `store-setup` in router returns nothing; the only references outside the folder are links/breadcrumbs in `views/company/zones/Form.vue:54` and `zones/Trashes.vue`). In addition, store-setup imports components that DO NOT EXIST in the repo: `@/components/cards/store/StoreCard.vue`, `@/components/cards/kot-kitchen/kotCard.vue`, `@/components/cards/printers/printerCard.vue`, `@/components/cards/loyalty/ProgramCardShow.vue`, `@/components/cards/TaxRate.vue` (all verified missing) — so those screens could not even be built if routed. Contract below is recorded anyway (it is what the screens WOULD call), but for the .NET rewrite the store-setup endpoints are **not exercised by the live portal**. Prioritise orders + products.
2. Orders list (`orders/index.vue`): `stats` undeclared -> ReferenceError in the GET `orders` success handler => pagination meta never applied; `btnCancelLoading` undeclared -> reject/cancel (`change_status` with `rejected_reason`) is NEVER sent. Accept/advance status uses JSON `POST change_status/{id} {status}`.
3. Products list/form use **apiV2** (`/api/v2/provider/own_products`) with NO auth header; the Deleter in the same rows calls **V1** `DELETE /api/provider/own_products/{id}` with auth. `products/Show.vue` uses V1 `products/{id}` + `products/{id}/update-status` (admin-style approval screen).
4. Work-time / holiday time formats (from `BaseDate.vue` model-type): times `hh:mm aa` (e.g. `09:30 AM`), dates `yyyy-MM-dd`. `report_schedule` is read from `res.data.report_schedule` (sibling of `data`).

### B. API call inventory

IDs: SS-xx = store-setup, OR-xx = orders, PR-xx = products. Unless stated, client = global `axios` (`import axios from 'axios'`, baseURL `{host}/api/provider`, Bearer token + Accept-language). Success toasts read `res.data.message` unless noted.

#### store-setup (ALL UNROUTED — see headline 1)

##### store-setup (root, show/, list/Home+index)

- **SS-01** `store-setup/index.vue:83-84` | axios global | GET | `store` -> `{host}/api/provider/store`
  - Request: no params (NOTE: no `page` param passed even though `<base-pagination :item="paginator">` is rendered at L54 — pagination via base-pagination likely changes `?page=` in route but fetchData never reads `route.query.page`; page change has no effect unless base-pagination itself refetches).
  - Response: `res.data.data` -> items[] (each passed whole to `StoreCard` (outside scope) as `item`; `item.id` used for key/remove); `res.data.meta` -> paginator (`paginator.total` displayed L10 and decremented L95).
  - Errors: swallowed.
- **SS-02** `store-setup/Trashes.vue:71-72` | axios global | GET | `store/trashed`
  - Request: none. Response: identical to SS-01 (`res.data.data[]`, `res.data.meta.total`). Items passed to `StoreCard` with `:trashed="true"`.
- **SS-03** `store-setup/Form.vue:21` | component-prop (base-phone `url`) | GET | `all_brandCountry` (phone-code list; `v-model:itemValue="phone_country"`, `:phone-code="initialValues.phoneCode"`).
- **SS-04** `store-setup/Form.vue:19` | component-prop (base-select `url`) | GET | `all_franchise_group` (options; v-model franchiseGroup = selected id).
- **SS-05** `store-setup/Form.vue:24` | component-prop (base-select `url`) | GET | `all_brandCountry` (country options, value = id; `@change="getCities"` passes id).
- **SS-06** `store-setup/Form.vue:309` | axios global | GET | `all_brandCity/${id}` (id = brand_country id)
  - Response: `res.data.data` -> `cities` options for base-select (item id/name presumably handled by base-select). No catch (cityLoading stays true on error).
- **SS-07** `store-setup/Form.vue:248-249` | axios global | GET | `store/${route.params.id}` (edit prefill)
  - Response fields: `res.data.data.is_active` (switch, boolean-ish), `.location_description`, `.en.name`, `.ar.name`, `.brand_country.id` (non-null assumed; `.brand_country?.id` also used), `.brand_city.id` (non-null assumed), `.franchise_group?.id` (nullable), `.phone`, `.time_zone` (IANA string e.g. "Africa/Cairo" – matched against Intl.supportedValuesOf ids), `.image` (preview URL), `.lat`, `.lng` (coerced with unary `+` -> may be string or number).
  - NOTE: phone code not prefilled from response (initialValues.phoneCode stays "") — base-phone presumably resolves.
- **SS-08** `store-setup/Form.vue:202-231` | axios global | POST | create `store`; edit `store/${route.params.id}` with FormData `_method=PUT`
  - FormData fields: `_method`="PUT" (edit only), `is_active` = `+is_active` -> "1"/"0", `ar[name]`, `en[name]`, `phone` (string from base-phone), `logo` (single File, only if a new file chosen; base-file has `multiple` attr but value is one), `brand_country_id`, `lng`, `lat` (numbers stringified), `location_description` (only if truthy), `time_zone` (IANA tz id string), `phone_code_id` (= `values.phoneCode?.id`; may append "undefined" if not set), `franchise_group_id` (only if set), `brand_city_id`.
  - Success: `toast.success(res.data.message)` then push `/store-setup`. Error: `toast.error(e.response.data.message)` (no per-field errors).
- **SS-09** `store-setup/list/Home.vue:21-22` | axios global | GET | `store/${route.params.id}` (re-fetched on every route.path change; result passed as `store-data` prop to child routes: list/index.vue, Show.vue, Subscription screens, and probably all store sub-settings).
  - Error: `toast.error(err.response.data.message)`.
  - Fields read by children: list/index.vue: `pageData.image` (breadcrumb icon URL), `pageData[locale].name` (i.e. `en.name`/`ar.name`), `pageData.id`, `pageData.subscription_type` (== "active" hides subscription popup).
  - Show.vue: `storeData.image`, `storeData[locale].name`, `storeData.id`.
  - show/Details.vue: `item.subscription_type` (values compared: 'active' / else; commented code: 'no_subscription'), `item.subscription` (object|null), `item.subscription.id`, `item[locale].name`, `item.brand_country.name`, `item.brand_city.name`, `item.time_zone`, `item.phone_code_data?.image|name|phone_code` (phone_code shown with "+" prefix -> without plus in data), `item.phone`, `item.lat`, `item.lng`, `item.location_description`, `item.id`.
  - show/Subscription.vue: `item.subscription_type` ('no_subscription' | 'active' | other e.g. expired), `item.subscription_status` (display string, localized by backend), `item.subscription.package.name`, `item.subscription.price` (shown with "$" suffix), `item.subscription.start_date`, `item.subscription.end_date` (parsed by `new Date()` -> must be ISO/parseable), `item.subscription.id`.
- **SS-10** `store-setup/show/Details.vue:136` | `axios` (NOT imported in this file — relies on a global `axios`; in `<script setup>` this would throw ReferenceError unless window.axios exists — BUG) | POST | `cancel_subscription/${id}` (id = `item.subscription.id`), no body.
  - Response: `res.data.data` emitted as `reload` payload. Button only rendered when `subscription_type=='active'` but whole card is v-if `!= 'active'` -> button is unreachable (DEAD in practice).
- **SS-11** `store-setup/show/Subscription.vue:146` | axios global | POST | `cancel_subscription/${id}` (id=`item.subscription.id`), no body.
  - Response: `res.data.data` emitted via `reload`; `emitter.emit("reload")`; `toast.success(res.data.message)`. No catch.
##### store-setup/list (Subscription, subscriptions) + available-order-types

- **SS-12** `store-setup/list/Subscription.vue:66-69` | component-prop (base-select `url`) | GET | `packages` — options; `:custom-name="`${subscription_type}ly_price`"` => each package object must expose `monthly_price` and `yearly_price` (label rendered with custom-icon " $ "); value = package id.
- **SS-13** `store-setup/list/Subscription.vue:184-191` | axios global | POST | `subscribe`
  - FormData: `package_id` (id), `store_id` (`props.storeData.id`), `type` ("month" | "year").
  - Card fields (cardName, cardNumber, expDate (monthPicker), cvv) are validated but NOT sent.
  - Response: `res.data.data.id` (subscription id) -> passed to SS-14. Error: `toast.error(e.response.data.message)`.
- **SS-14** `store-setup/list/Subscription.vue:204-210` | axios global | POST | `subscribe_confirm`
  - FormData: `subscription_id` (= res.data.data.id from SS-13), `transaction_id` = HARD-CODED `"231231521522"` (fake payment — bug/placeholder).
  - Success: `toast.success(res.data.message)` (after 500ms) then push `/store-setup/${storeData.id}/show`. Error: `toast.error(e.response.data.message)`.
  - Uses `storeData` prop (`.image`, `[locale].name`, `.id`) from list/Home.vue (SS-09).
  - DEAD (L222-236): `GET subscriptions/${route.params.id}` reading `.package.id`, `.type`.
- **SS-15** `store-setup/list/subscriptions.vue:6` | component-prop (base-filter `name="subscriptions"`, `:keyword="true"`, inputs = select `status`) — base-filter pushes `status`, `keyword` (and probably resets `page`) into route.query; no URL prop.
- **SS-16** `store-setup/list/subscriptions.vue:186-195` | axios global | GET | `subscriptions?status=&page=&store_id=&brand_id=&keyword=`
  - Query: `status` (one of "", "paid", "expired", "cancelled", "unpaid", "pending"), `page` (default 1), `store_id` (from route.query.store_id, set by link in show/Subscription.vue L9), `brand_id` (route.query.brand_id), `keyword`. Empty strings sent when absent. Refetched on any `route.query` change.
  - Response: `res.data.data[]` rows: `id` (shown as `#id`, "Invoice Number"), `start_date` (new Date()-parsable), `package.name`, `price` (number/string + "$"), `status` (used as CSS class AND i18n key `STATUS.${status}` -> must be one of known keys: paid/expired/cancelled/unpaid/pending/...), `name` (slot `item.barnd` – typo, no header => unused). "method" column hard-coded `LABELS.cash`. `res.data.meta` -> base-pagination.
  - Row action-menu: `<action-menu :edit :archive :item name="brand_country">` (L74-76) — copy-paste from admin countries screen: archive would call action-menu's internal endpoint for `brand_country` (component outside scope) and edit pushes `/scope-settings/countries/form/${id}` (admin route). BUT `headers` has no `actions` key, so slot never renders -> DEAD.
- **SS-17** `store-setup/list/subscriptions.vue:234-238` | axios global (axios({url})) | GET | `store/${route.query.store_id}/subscribes-excel-sheet` with `responseType: "blob"`.
  - Response: binary; `res.data.type` used as Blob MIME; downloaded via anchor click (no filename). Error: `toast.error(err.response.status)`.
  - DEAD (L255-270): `GET report/${route.params.id}/client-feedbacks-excel-sheet` blob.
- **SS-18** `store-setup/available-order-types/Form.vue:253-254` | axios global | GET | `available_order_type/${route.params.id}` (route id = store id)
  - Response: `res.data.data.has_pos` (bool for v-switch), `.has_online` (bool), `.id` (record id used for SS-19/SS-20).
- **SS-19** `available-order-types/Form.vue:156-162` | axios global | GET | `pos_order_type?id=${result.id}&type=store_settings`
  - Response: `res.data.data` is an OBJECT map `{ <type_name>: <bool> }` (iterated with Object.entries); key names shown via `$t(item.name)` (raw i18n key, e.g. `dine_in`, `takeaway`… exact keys from backend).
- **SS-20** `available-order-types/Form.vue:181-187` | axios global | GET | `online_order_type?id=${result.id}&type=store_settings`
  - Response: `res.data.data` OBJECT map `{ <key>: <bool> }`; keys containing `web_` grouped under "website", keys containing `app_` grouped under "Mobile Application"; labels `$t(`LABELS.${key}`)`. Values compared `== true` (so 1/true both OK).
- **SS-21** `available-order-types/Form.vue:136-145` | axios global | POST | `available_order_type`
  - FormData: `has_pos` ("1"/"0"), `has_online` ("1"/"0"), `pos_order_type` = JSON.stringify({name: bool,...}) (values are booleans true/false from v-checkbox, or original API values), `online_order_type` = JSON.stringify({web_xxx: bool, app_xxx: bool}), `store_id` (route.params.id).
  - No `_method`; acts as upsert. Success: `toast.success(res.data.message)`. Error: `toast.error(e.response.data.message)`.
  - Prop `data` (optional) can also seed has_pos/has_online (watch L275).
##### store-setup/central-kitchen, dine-in-areas, dine-in-tables

- **SS-22** `central-kitchen/index.vue:110-111` | axios global | GET | `central_kitchen/${route.params.id}` (store id)
  - Response: `res.data.data` may be null (handled); `.store_as_central_kitchen` (bool -> v-switch).
- **SS-23** `central-kitchen/index.vue:87-95` | axios global | POST | `central_kitchen`
  - FormData: `store_as_central_kitchen` ("1"/"0"), `store_id` (route.params.id). Upsert, no `_method`.
  - Response: `res.data.data.store_as_central_kitchen` (re-applied), `toast.success(res.data.message)`. Error `toast.error(e.response.data.message)`.
  - Uses `storeData[locale].name` prop.
- **SS-24** `dine-in-areas/index.vue:359-364` | axios global | GET | `all_area?store_id=${route.params.id}`
  - Response: `res.data.data[]` mapped to `{id: el.id, name: el.name}` (area tabs + select options). `name` is a plain (non-translatable) string.
- **SS-25** `dine-in-areas/index.vue:378-385` | axios global | GET | `table?store_id=&page=&area_id=`
  - Query: `store_id` (route.params.id), `page` (route.query.page||1), `area_id` (route.query.area_id||""). Refetched on any route.query change. If no area_id in URL, auto-selects first area (router push -> refetch).
  - Response: `res.data.data[]` table objects: `id`, `type` ('square'|'circle'|'rectangle' — drives which component renders), `num_of_chairs` (number, iterated `v-for chair in item.num_of_chairs` -> MUST be a number, a string would iterate chars), `table_num`, `area.id` (non-null; used for edit prefill). `res.data.meta` -> paginator (stored but no base-pagination rendered).
- **SS-26** `dine-in-areas/index.vue:287-304` | axios global | POST | create `table`; edit `table/${initialValues.id}` + `_method=PUT`
  - FormData: `num_of_chairs` (1..10, from number input as string), `table_num` (>0), `type` ("circle"|"square"|"rectangle"), `area_id`, `is_active` = 1 (always), `store_id` (route.params.id), `_method`="PUT" (edit).
  - Success: `toast.success(res.data.message)`, refetch. Error: `toast.error(e.response.data.message)`. No delete for tables in this screen.
- **SS-27** `dine-in-areas/index.vue:318-328` | axios global | POST | `area`
  - FormData: `name` (single, non-translatable; `en[name]` commented out L325), `is_active`=1, `store_id`.
  - Success: `toast.success(res.data.message)`, refetch areas. Error `toast.error(e.response.data.message)`.
- `dine-in-areas/index.vue:126` base-filter `name="taxRate"` `:inputs="[]"` — no keyword prop; name looks copy-pasted (taxRate). No URL call implied.
- `dine-in-areas/tables/{Circle,Square,Rectangle}.vue` — presentational; read `item.num_of_chairs` (numeric comparisons <=2, <=4, <=6, <=8, else 10-layout) and `item.table_num`.
- **SS-28** `dine-in-areas/Trashes.vue:119-124` | axios global | GET | `food_icon/trashed?page=` — COPY-PASTED from menu-setup food icons screen (breadcrumbs `/menu-setup/food-icons`). Rows: `image`, `[locale].name`, `[locale].desc`, `deleted_at` (displayed raw). Probably not routed for dine-in areas (verify router).
- **SS-29** `dine-in-areas/Trashes.vue:36` | component-prop (action-menu `name="food_icon"`, `:restore="true"`) — action-menu internal endpoints for food_icon (outside scope).
- **SS-30** `dine-in-areas/Trashes.vue:40` | component-prop (Restore `:url`) | (Restore component's method, likely POST/GET) | `food_icon/restore/${item.id}`.
- **SS-31** `dine-in-tables/index.vue:116-123` | axios global | GET | `table?store_id=&page=&keyword=`
  - Query: `store_id` (route.params.id), `page`, `keyword` (base-filter name="table" keyword=true L23-24). Refetched on route.query change.
  - Response: `res.data.data[]`: `id` (selection), `qr_code` (FULL image URL — used as <img src> and opened in a print window), `table_num`. `res.data.meta` -> base-pagination.
  - MultiSelect component (L19) used only for local print confirm (emits `print`), no URL prop.
##### store-setup/integration-settings, kot-kitchen

- **SS-32** `integration-settings/index.vue:194-195` | axios global | GET | `store/${route.params.id}/aggregators-integration-setting`
  - Response: `res.data.data[]` (one per aggregator): `is_active` (bool -> v-switch), `brand_id`, `vendor_branch_id`, `branch_id` (numbers or null; inputs type=number), `type` (aggregator code string, displayed via `$t(type)` -> raw i18n key e.g. "talabat"/"jahez"... backend-defined), `id` (setting id, nullable).
- **SS-33** `integration-settings/index.vue:164-181` | axios global | POST | `integration_setting`
  - FormData nested array: for each row index i and every key in the row object (`is_active`, `brand_id`, `vendor_branch_id`, `branch_id`, `type`, `id`):
    - `integration_setting[i][is_active]` = "1"/"0" (always sent)
    - other keys appended only if truthy: `integration_setting[i][brand_id]`, `[vendor_branch_id]`, `[branch_id]`, `[type]`, `[id]` (id omitted for rows never saved -> create; present -> update).
  - Plus `store_id` (route.params.id). Success `toast.success(res.data.message)`; error `toast.error(e.response.data.message)`.
- **SS-34** `kot-kitchen/index.vue:150-151` | axios global | GET | `kot`
  - NO params at all (no store_id, page, status, availabilities_tree, keyword) even though BaseSideFilter (status 1/0/"" + availabilities_tree) would set route.query and route.query change re-triggers fetch -> filters ignored by request (BUG: backend must scope by store or this lists all KOTs of the provider). BaseSideFilter `v-if="!filterLoader"` and filterLoader never set false -> side filter never rendered (DEAD).
  - Response: `res.data.data[]` passed to `kotCard` (component outside scope, `url="kot"` prop -> kotCard internal calls e.g. delete/active toggle on `kot/...`); `res.data.meta` -> base-pagination (`total` decremented).
- **SS-35** `kot-kitchen/index.vue:29` / `Trashes.vue:24` | component-prop (kotCard `url="kot"`, `:trashed` in Trashes) — kotCard internal endpoints (archive/restore/force-delete) use base `kot`.
- **SS-36** `kot-kitchen/Trashes.vue:94-101` | axios global | GET | `kot/trashed?page=&keyword=`
  - Response: `res.data.data[]` -> kotCard; `res.data.meta`. Edit route in trashes uses `/kot-kitchen/form/` (singular, likely broken route) — FE bug, not contract.
- **SS-37** `kot-kitchen/Form.vue:154-155` | axios global | GET | `kot/${route.params.kot_id}`
  - Response: `res.data.data.ar.name`, `.en.name`, `.ar.desc`, `.en.desc`, `.printer.id` (non-null assumed), `.is_active` (bool), `.products[]` (objects with `.id`; whole array passed to FoodItems as `data`). No catch (loader stuck on error).
- **SS-38** `kot-kitchen/Form.vue:97-121` | axios global | POST | create `kot`; edit `kot/${route.params.kot_id}` + `_method=PUT`
  - FormData: `_method`="PUT" (edit), `is_active` ("1"/"0"), `ar[name]`, `en[name]`, `ar[desc]`, `en[desc]` (may be "" or "undefined"? -> initial "" so empty string), `printer_id` (from printer select), `store_id` (route.params.id), `products[${index}]` = product id per selected product (indexed array).
  - Success: `toast.success(res.data.message)`, push `/store-setup/${id}/kot-kitchens`. Error: `toast.error(e.response.data.message)`.
  - NOTE: on edit, if user doesn't re-check products, FoodItems emits `selectedProduct` which only fills on base-checkbox @change -> may submit an empty products list (FE bug; backend must accept empty -> detaches all?).
- **SS-39** `kot-kitchen/steps/GeneralDetails.vue:16` | component-prop (base-select `url`) | GET | `printer/all` — options (id/name) for printer_related_to.
- **SS-40** `kot-kitchen/steps/FoodItems.vue:75-76` | axios global | GET | `all_category`
  - Response: `res.data.data[]` categories, each passed as `item` to `base-checkbox` (reads `category.id`, and presumably name/title inside component).
- **SS-41** `kot-kitchen/steps/FoodItems.vue:10` | component-prop (base-checkbox `secondUrl="products?category_id="`) | GET | `products?category_id=${category.id}` (built by base-checkbox, outside scope) — returns products of category; selected ids emitted via @change.
- **SS-42** `kot-kitchen/Show.vue:139-145` | axios global | GET | `loyal_program/${route.params.id}?keyword=&page=` — COPY-PASTED loyalty program show screen (breadcrumbs `/brand-settings/loyalty-program`, ProgramCardShow). Reads `res.data.data.id`, `res.data.data[locale].name`, whole object -> ProgramCardShow; `res.data.meta`. Table items never populated (commented L166). Action-menu `name="product"` show-only. Almost certainly not a real KOT screen (verify router) — treat as DEAD/misplaced.
##### store-setup/POS-waiting-time, printers

- **SS-43** `POS-waiting-time/index.vue:91-92` | axios global | GET | `pos_waiting_time/${route.params.id}` (store id)
  - Response: `res.data.data` nullable; `.pos_waiting_time` (prefill). Field is rendered by base-input with `:time-picker="true" :is24="true"` BUT validated as yup `.number().integer()` and labelled "minutes" -> expected an INTEGER number of minutes (if base-input really renders a time picker it would emit "HH:mm" and fail validation; treat contract as integer minutes, e.g. 15).
- **SS-44** `POS-waiting-time/index.vue:70-77` | axios global | POST | `pos_waiting_time`
  - FormData: `pos_waiting_time` (integer minutes), `store_id`. Upsert. Response `res.data.data.pos_waiting_time` re-applied, `toast.success(res.data.message)`; error `toast.error(e.response.data.message)`.
- **SS-45** `printers/index.vue:138-139` | axios global | GET | `printer`
  - NO params (no store_id, no page) — base-pagination rendered but page ignored; backend must scope (store-scoping not passed -> lists all provider printers; BUG vs store context).
  - Response: `res.data.data[]` -> printerCard (component outside scope, `url="printer"`), `res.data.meta` (`total`).
- **SS-46** `printers/index.vue:63` / `printers/Trashes.vue:20` | component-prop (printerCard `url="printer"`, `:trashed`) — printerCard internal archive/restore/delete endpoints based on `printer`.
- **SS-47** `printers/index.vue:226-227` | axios global | GET | `printer/${printerId}` (on edit)
  - Response: `res.data.data.name`, `.ip` (dotted IPv4 string), `.port` (string/number).
- **SS-48** `printers/index.vue:184-200` | axios global | POST | create `printer`; edit `printer/${printerId}` + `_method=PUT`
  - FormData: `name`, `ip` (IPv4 regex `^(\d{1,3}\.){3}\d{1,3}$`), `port` (string), `store_id` (route.params.id), `_method`="PUT" (edit).
  - Success `toast.success(res.data.message)`, refetch. Error `toast.error(e.response.data.message)`.
- **SS-49** `printers/Trashes.vue:90-97` | axios global | GET | `printer/trashed?page=&keyword=` -> `res.data.data[]` (printerCard), `res.data.meta`.
##### store-setup/table-available, token-screen

- **SS-50** `table-available/index.vue:119-120` | axios global | GET | `table_available/${route.params.id}` (store id)
  - Response: `res.data.data` nullable; `.time_available` (integer minutes, input type=number).
- **SS-51** `table-available/index.vue:98-105` | axios global | POST | `table_available`
  - FormData: `time_available` (integer > 0, minutes; NOTE FE form field is `time_remain` but sent key is `time_available`), `store_id`. Upsert.
  - Response `res.data.data.time_available` re-applied; `toast.success(res.data.message)`; error `toast.error(e.response.data.message)`.
- **SS-52** `token-screen/index.vue:134-135` | axios global | GET | `token_screen?store_id=${route.params.id}` (query param, NOT path param — differs from sibling settings)
  - Response: `res.data.data` nullable; `.is_active` (bool -> v-switch), `.id`, `.reset_start_num_daily` (bool -> checkbox v-model; must be boolean true/false, 0/1 would still be truthy/falsy but checkbox v-model expects bool), `.token_number` (number).
- **SS-53** `token-screen/index.vue:108-120` | axios global | POST | `token_screen`
  - FormData: `token_number` (only if truthy -> 0 not sent), `store_id`, `is_active` ("1"/"0"), `reset_start_num_daily` ("1"/"0"). No id / no `_method` -> upsert keyed by store_id.
  - Response `res.data.data` (same fields) re-applied; `toast.success(res.data.message)`; error `toast.error(e.response.data.message)`.
##### store-setup/work-times (+ annual-holidays, indexcopy)

TIME FORMAT NOTE (verified in `src/components/inputs/BaseDate.vue:10`, outside scope): BaseDate uses `@vuepic/vue-datepicker` with `model-type = timePicker ? (is24 ? 'hh:mm' : 'hh:mm aa') : 'yyyy-MM-dd'`. All time pickers in work-times use `:is24="false"` -> values are strings like `"09:30 AM"` / `"11:00 PM"` (12-hour, zero-padded, space, AM/PM). The API must RETURN the same `hh:mm aa` string for prefill to parse. Date pickers (holidays) -> `"yyyy-MM-dd"`. Note `BaseInput` has no timePicker prop (the `:time-picker` attr on base-input in POS/table-available/token/integration screens is ignored -> plain inputs).

- **SS-54** `work-times/index.vue:353-362` | axios global | GET | `work_time?store_id=${route.params.id}`
  - Response: `res.data.data[]` rows `{ id, available_at, is_active, from_time, to_time }` matched to the 7 FE days by `available_at`; ALSO top-level `res.data.report_schedule` (SIBLING of `data`, not inside it!) -> "hh:mm aa" string.
  - Day codes used by FE (index.vue L168-216): `sat`, `sun`, `mon`, `tues`, `wed`, `thurs`, `fri` (NOTE inconsistency: the unused `items` array L256-313 and indexcopy.vue use `tue` instead of `tues`; the live form uses `tues`). Backend must return exactly these codes for matching.
  - No catch: loader stuck on error.
- **SS-55** `work-times/index.vue:315-341` | axios global | POST | `work_time`
  - FormData: `report_schedule` ("hh:mm aa"), `store_id`, and for each of 7 days index i (0=sat..6=fri):
    - `work_times[i][available_at]` (sat|sun|mon|tues|wed|thurs|fri)
    - `work_times[i][is_active]` "1"/"0"
    - `work_times[i][id]` only if the day row already has an id
    - `work_times[i][from_time]`, `work_times[i][to_time]` — "hh:mm aa" when active; when inactive sent as existing value or "" (empty string).
  - Response: `res.data.data[]` (same row shape) re-applied via setData; `toast.success(res.data.message)`; error `toast.error(e.response.data.message)`.
  - Cancel button (L73) re-calls getData (and, being inside the form without type="button", may also submit — FE bug).
- **SS-56** `work-times/annual-holidays/holidays.vue:175-181` | axios global | GET | `holiday?store_id=&page=`
  - Response: `res.data.data[]`: `id`, `ar.name`, `en.name` (`item[locale].name` shown), `from_day`, `to_day` ("yyyy-MM-dd", parsed by new Date and shown day+month; also re-fed to BaseDate for edit), `is_active` (bool for GlobalSwitcher). `res.data.meta` stored (no pagination UI).
- **SS-57** `holidays.vue:190-192` | axios global | DELETE | `holiday/${id}`
  - Response: `toast.success(t(res.data.messages))` — reads `messages` (PLURAL, likely typo -> undefined; t(undefined)). Backend should probably also return `messages`? Recommend returning both `message` and `messages`.
- **SS-58** `holidays.vue:252-273` | axios global | POST | create `holiday`; edit `holiday/${values.id}` + `_method=PUT`
  - FormData: `_method`="PUT" (edit), `is_active` ("1"/"0"), `ar[name]`, `en[name]`, `from_day` ("yyyy-MM-dd"), `to_day` ("yyyy-MM-dd"), `store_id`.
  - NOTE edit URL uses `values.id` (vee form values; `id` is in initialValues so present).
  - Response: `res.data.data` = full holiday object (same shape as list row) inserted/replaced in table; `toast.success(t(res.data.message))`; error `toast.error(e.response.data.message)`.
- **SS-59** `holidays.vue:120` | component-prop (GlobalSwitcher `:id="item.id" model="holidays" :holiday="true"`, no url) | POST | `is_active/${item.id}` FormData `model=holidays`, `is_active` 1/0, `_method=PUT` (resolved from `src/components/inputs/GlobalSwitcher.vue:74-87`, outside scope).
- **SS-60 (indexcopy.vue — likely DEAD/unrouted backup)** `work-times/indexcopy.vue:263-266` GET `work_time?store_id=` (reads `res.data.data` as object/array keyed by index and `res.data.report_schedule`); `:232-250` POST `work_time` FormData: `report_schedule`, `store_id`, `work_times[i][is_active]`, `work_times[i][id]` (if id), `work_times[i][available_at]` + `[from_time]` (only if from_time), `[to_time]` (only if to_time); day codes `sat,sun,mon,tue,wed,thurs,fri`. Embeds holidays component too.

#### orders

ORDER STATUS VALUES used in this scope (exact strings):
- Workflow (orders/index.vue + show/ChangeStatus.vue): `pending` -> `preparing` -> `in_the_way` -> `delivered` -> `finished`.
- Rejection/cancel: `provider_reject` (from pending), `provider_cancel` (from in_the_way / delivered; and intended for preparing), `client_cancel` (filter only).
- Filter options (index.vue L336-367): pending, preparing (label "accepted"), in_the_way, delivered, finished, provider_reject, provider_cancel, client_cancel.
- `getStatusColor` (src/utils/getStatusColor.ts, outside scope) additionally knows: client_cancel, admin_rejected, admin_cancel, refused, rejected, cancelled, canceled, returned, admin_in_progress, accepted, ready_to_finish, admin_shipping, admin_accept, completed, admin_delivered.
- Payment: `pay_type` in {`cash`, `card`, `online`} (wallet commented out); `is_payment` in {`not_paid`, ... (other value presumably `paid`)}.

- **OR-01** `orders/index.vue:8` | component-prop (base-filter `name="Order"`, `:keyword="false"`, inputs) — inputs[0] select `name="user"` with `url: "provider_clients"` -> base-filter calls GET `provider_clients` for client options (value id stored in route.query.user). Other inputs: `status` (select, options above), `pay_type` (cash|card), `from_date`, `to_date` (type date -> BaseDate 'yyyy-MM-dd' presumably via base-filter).
- **OR-02** `orders/index.vue:458-471` | axios global | GET | `orders` with URLSearchParams
  - Query (always all sent, empty string when absent): `from_date`, `pay_type`, `user_id` (from route.query.user), `provider_id` (from route.query.provider — admin leftover), `to_date`, `status`, `page` (number, default 1).
  - Response: `res.data.data[]` rows; `res.data.meta` -> paginator.
    - BUG: L474-477 write to `stats.*` but `stats` is never declared -> ReferenceError thrown inside `.then` after `items` is set -> jumps to `.catch` -> `paginator` is NEVER set and `loading` set false. So pagination never renders. (Reads `res.data.data.canceled_orders|delivered_orders|shipping_orders|pending_orders` — would be undefined on an array anyway.)
  - Row fields read (rendered columns = headers keys `id`, `client.full_name`, `price_details.total_price`, `pay_type`, `is_payment_trans`, `status_trans`):
    - `id` (link `/orders/show/${id}`, shown as `# id`)
    - `client.avatar` (image URL), `client.full_name`, `client.id` (optional-chained, nullable)
    - `price_details.total_price`, `price_details.currency` (shown "`total_price currency`")
    - `pay_type` (raw string displayed: cash/card/online)
    - `is_payment_trans` (no slot -> raw translated string shown)
    - `status` (drives action buttons; compared to 'pending'|'preparing'|'in_the_way'|'delivered'), `status_trans` column key (cell replaced by action buttons; text of `status_trans` itself only used in the unused `item.status` slot L64-68)
    - `is_payment` ('not_paid' compared) + `pay_type` ('card'|'online'|'cash') -> choose confirmation message.
    - Slots defined but with NO header (not rendered): `provider.{id,avatar,full_name}`, `order_type`, `shipping_company.name`, `user_cancel_reason`, `status`(color via getStatusColor + `status_trans`), `price_detail` (`item.total.toFixed(2)` -> `total` must be NUMBER if ever rendered), `created_at`.
- **OR-03** `orders/index.vue:526-532` | axios global | POST | `change_status/${id}` — JSON body `{ "status": "<status>" }` (NOT FormData)
  - Status values sent: `preparing` (from pending, L98), `in_the_way` (from preparing, L132), `delivered` (from in_the_way, L164), `finished` (from delivered, L197).
  - Response: `res.data.data.status` (new status string written into the row), `toast.success(res.data.message || res.data.messages)`.
  - Error: shows notify modal with `err.response.data.message` for 3s (business rule failures e.g. unpaid).
- **OR-04** `orders/index.vue:499-508` | axios global | POST | `change_status/${id}` — FormData `status`, `rejected_reason` (textarea; FE field `reject_reason` mapped to `rejected_reason`). `_method=PUT` commented out.
  - Status values: `provider_reject` (from pending, L104), `provider_cancel` (from in_the_way L170, delivered L203), and from `preparing` L137 NO status passed -> FormData `status="undefined"` (BUG).
  - BUG (blocking): L500 `btnCancelLoading.value = true` — `btnCancelLoading` is never declared -> ReferenceError, so the request is NEVER sent from this screen. The contract still matters for ChangeStatus.vue-like flows.
  - Response (if it ran): `res.data.data.status`, `toast.success(res.data.message)`; error `toast.error(err.response.data.message)`.
- **OR-05** `orders/Show.vue:65-66` | axios global | GET | `orders/${route.params.id}` (refetched when route id changes)
  - Response `res.data.data` = order object consumed by OrderStatus, OrderDetails, CustomerDetails, OrderSummary and `@/components/order/Recept.vue` (outside scope; gets the whole order as `invoice`). Error swallowed.
  - Fields read:
    - Show.vue: `id`.
    - show/OrderStatus.vue: `status` (getStatusColor), `desc_status_trans` (display text), `is_payment` ('not_paid' -> red; label `$t('LABELS.'+is_payment)`), `pay_type` (label `$t('LABELS.'+pay_type)`), `order_status[]` timeline: each `{ key, icon (image URL), status }` where `status` in {'done','waiting', other(=current, yellow)} and `key` -> `$t('STATUS.'+key)`.
    - show/OrderDetails.vue: `status` (`$t('STATUS.'+status)` + color), `id`, `distance` (displayed raw), `price_details.total_price`, `price_details.currency`, `provider_reject_reason` (nullable string), `client.avatar`, `client.full_name` (client NON-null assumed here), `client.email` (optional), `client.phone` (string; `.slice(-5)` -> must be string), `client.country?.name`.
    - show/CustomerDetails.vue: only checks `item.client` (renders empty div) — effectively no-op.
    - show/OrderSummary.vue: `items[]`: `id`, `product_detail.media[0].image`, `product_detail.name`, `price` (NUMBER — `.toFixed(2)` without ?.), `product_detail.quantity` (shown as quantity!), `total_price` (number, `?.toFixed`), `product_detail.currency`; `price_details.app_price` (number), `price_details.app_percentage`, `price_details.total_item_price_before_discount` (number), `price_details.total_item_price_after_discount` (number), `price_details.shipping_price` (number), `price_details.vat_price`, `price_details.vat_percentage`, `price_details.discount_value` (number), `price_details.total_price` (number, `order.price_details` must be NON-null), `price_details.currency`, `note` (nullable).
  - Print: local modal, no HTTP.
- **OR-06 (DEAD — component not imported by Show.vue)** `orders/show/ChangeStatus.vue:71-74` | axios global | PUT | `order/${route.params.id}/change_status` JSON `{ status }` with status in {`admin_processing`, `admin_shipping`, `admin_delivered`} — admin-portal copy-paste. Response `res.data.message`, `res.data.data` emitted `update-status`; error `err.response.data.message` in notify modal.
- `orders/show/Items.vue` — DEAD/broken: imports `./ItemsDetails/receipt.vue` and `./ItemsDetails/OrderStatus.vue` which do not exist under `orders/show/` (they live under products/show/ItemsDetails, and OrderStatus there doesn't exist at all). Not imported anywhere in scope. No HTTP.

#### products

`apiV2` = axios.create({baseURL: VITE_BASE_URL_V2}) -> `{host}/api/v2/provider` (verified `src/plugins/api.ts`). It is created at module load with NO Authorization / Accept-language headers and NO interceptors; none of the product files set headers manually -> all `own_products` V2 calls go out UNAUTHENTICATED and without language (backend must either accept that or this is a live bug). `apiV1` = `{host}/api/provider`, same caveat.

- **PR-01** `products/index.vue:5` / `pendingProducts.vue:5` / `rejectedProducts.vue:5` | component-prop (base-filter `name="Products"`, `:keyword="true"`, input `{name:"categories", url:"categories", type:"tree-select", multiple:true}`) — base-filter loads GET `categories` (global axios -> `{host}/api/provider/categories`, tree data) and writes `route.query.categories` as a JSON string array of ids, plus `keyword`.
- **PR-02** `products/index.vue:184-201` | apiV2 | GET | `{v2}/own_products` (URLSearchParams)
  - Query: `keyword` ("" if none), `category_ids[0..n]` (only when route.query.categories present; parsed via JSON.parse(route.query.categories)), `verification_status=verified`, `page` (default 1).
  - Response: `res.data.data[]`, `res.data.meta` (base-pagination).
  - Rendered columns (headers keys): `name` -> slot uses `media[0]?.image` (media must be an ARRAY, `item.media[0]` without ?. on media), `name` (single localized string), `id`; `product_details[0].quantity`, `product_details[0].price`, `product_details[0].offer_price` (Vuetify nested key access, raw values); `code` (nullable -> "notFound"); `verification_status` (`$t('STATUS.'+v)`: verified|pending|rejected) and `has_pending_update` (bool -> "PendingEdit" badge, index.vue only); `actions`.
  - Slots without headers (not rendered): `main_category.name`, `sub_category.name`, `provider.id`, `add_by.full_name`, `add_by.facility_type.name`, `price` (`.toFixed`), `price_after` (`.toFixed`), `percentage`.
- **PR-03** `pendingProducts.vue:160-177` | apiV2 | GET | `{v2}/own_products` same as PR-02 but `verification_status=pending`. Same row fields (no has_pending_update badge).
- **PR-04** `rejectedProducts.vue:164-181` | apiV2 | GET | `{v2}/own_products` same but `verification_status=rejected`.
- **PR-05** `products/index.vue:77`, `pendingProducts.vue:68`, `rejectedProducts.vue:72` | component-prop (Deleter `:url="own_products/${item.id}"`, `method="DELETE"`) -> Deleter (`src/components/global/Deleter.vue:118-124`, outside scope) uses GLOBAL axios: DELETE `{host}/api/provider/own_products/{id}` (V1 base!, NOT V2 like the list) — CONTRACT MISMATCH: backend must expose DELETE on `/api/provider/own_products/{id}` too. Deleter toasts `res.data.message ?? res.data.messages`; error `err.response.data?.message`. `@remove="items.splice(index,1)"` uses undefined `index` (removes first row; UI bug).
- **PR-06** `products/Form.vue:29-31` | component-prop (base-tree-select `url="categories"`, multiple) -> GET `categories` (global axios presumably). Value shape = PrimeVue TreeSelect selection object `{ "<categoryId>": {checked: bool, partialChecked: bool}, ... }`.
- **PR-07** `products/Form.vue:11-16` | component-prop (base-file-multi `deleteUrl="/general/attachments"`, `:returnFile="true"`) — base-file-multi may call DELETE on `/general/attachments...` (leading slash -> absolute path on host root? with axios baseURL `{host}/api/provider` a leading "/" path is still appended to baseURL by axios (axios combines baseURL + url unless url is absolute URL) -> `{host}/api/provider/general/attachments...`). Here deletion is instead tracked locally via `@deleted-image-id` -> `deleted_image_ids[]`. Verify inside component (outside scope).
- **PR-08** `products/Form.vue:364-366` | apiV2 | GET | `{v2}/own_products/${route.params.id}`
  - Response `res.data.data`: `product_details[0].quantity|price|limit_num|offer_price` (falsy -> null; so 0 becomes null), `name_ar`, `name_en`, `desc_ar`, `desc_en` (FLAT translatable fields, unlike request which uses ar[]/en[]), `media[].image` (full URLs; image id is derived from URL filename without extension: `.../123.jpg` -> "123" — so the image URL's basename MUST be `<attachmentId>.<ext>` for deletion to work), `code`, `categories[].id`, `id`, `product_details[].{id,size_id,color_id}`.
  - Error: `toast.error(t('ERRORS.fetchDataFailed'))` and redirect `/products`.
- **PR-09** `products/Form.vue:258-271` | apiV2 | PATCH | `{v2}/own_products/${id}` — JSON (used when EDITING and no image added/removed)
  - Body: `{ category_ids: number[], ar: {desc, name}, en: {desc, name}, quantity, limit_num, price, code, offer_price (omitted if falsy) }` — quantity/limit_num are numbers (yup number cast), price string (yup string).
- **PR-10** `products/Form.vue:273-300` | apiV2 | POST | create `{v2}/own_products`; edit-with-image-changes `{v2}/own_products/${id}` with FormData `_method=PATCH`
  - FormData: `_method`="PATCH" (edit only), `images[i]` (File objects, multiple), `deleted_image_ids[i]` (ids as strings), `category_ids[i]` (numbers), `ar[desc]`, `en[desc]`, `ar[name]`, `en[name]`, `quantity`, `limit_num`, `price`, `code` (8-char random base36 by default), `offer_price` (only if not null/"").
  - Success: if `res.data.data.verification_status === "pending"` toast `ERRORS.reverifyConfirmation` else `res.data.message` (fallback local); always redirect `/products/pending`. Error: `toast.error(e.response.data.message)`.
- **PR-11 (DEAD — function never called)** `products/Form.vue:322-336` | apiV1 | GET | `{host}/api/provider/get_categories_features?category_ids[0]=..` -> `res.data.data.sizes[]{id,name}`, `res.data.data.colors[]{id,name}` (details UI commented out L51-76).
- **PR-12** `products/Show.vue:241-242` | axios global | GET | `products/${route.params.id}` (V1 `{host}/api/provider/products/{id}` — NOT own_products)
  - Response `res.data.data`: `name`, `id`, `status` ('pending' shows accept/refuse; 'refused' shows notes; colored via getStatusColor), `notes`, `desc`, `features[]{id,name,value}`, `intelligence_prices[]` (MUST be an array; `.length` without ?.) `{id, price_per_unit, min_qty, max_qty}`, `price` (NUMBER, `.toFixed(2)` when intelligence_prices non-empty), `discount` (percent, nullable), `price_before_discount`, `minimum_stock_notification` (number), `quantity` (number), `show_in_all_zones` (bool), `zones[]{id,name}`; whole object to ImagesSwiper (outside scope, no HTTP).
  - Error: `error.value = err.response` -> `status == 404` NotFound component, `500` BackError.
  - This screen looks like an ADMIN product-approval screen copied into provider portal (no list links to `/products/show/:id`; index links go to /products/form/:id). Route `show/:id` IS registered (router/index.ts:1135-1143).
- **PR-13** `products/Show.vue:314-320` | axios global | POST | `products/${id}/update-status` JSON `{ status: "accepted" }`
  - Response: `res.data.data.status`, toast `res.data.message || res.data.messages`; error: notify modal `err.response.data.message` 3s.
- **PR-14** `products/Show.vue:293-300` | axios global | POST | `products/${id}/update-status` FormData `status=refused`, `notes` (= reject reason)
  - Response: `res.data.data.status`, toast `res.data.message || res.data.messages`; error `toast.error(err.response.data.message)`.
- `products/show/{Items,OrderDetails,ProviderDetails}.vue` and `show/ItemsDetails/{history,modifications,payment,receipt}.vue`: NOT imported by products/Show.vue nor routed (only Items.vue imports the ItemsDetails files) -> DEAD. They are POS order-detail components (copy-paste) with no HTTP; they read `usePosStore().getPosStore.currency` (Pinia). Field expectations if ever revived: order `{ item[] {id,image,name,combo[]{id,qty,name},sub_modifiers[]{id,item_modifiers[]{id,qty,name}},note,sub_total,item_price(number),qty,total_price(number), order_date, order_time, user.full_name, status}, open_items[]{id,name,price(number)}, modifications[], pay_type: [{<method>: amount}], price_detail{total_item_price_after_discount,tax_rate_value,reservation_deposit,surcharge_value,tips_amount,total_price,currency}, note, employee.full_name, created_at, location, status, status_trans }`; provider `{ full_name, phone, country{image,name,phone_code}, store }`. Status palette in OrderDetails: pending, placed, customer_cancel, employee_cancel, progress, in_progress, collected, ready_to_finish, ready, finished, completed.

### C. Per-screen summary

Intended routes for store-setup are inferred from in-file links/breadcrumbs (NOT registered in router).

| Screen (file) | Business function | Route | Calls |
|---|---|---|---|
| store-setup/index.vue | List stores (branches) as cards | /store-setup (unrouted) | SS-01 |
| store-setup/Trashes.vue | Archived stores | /store-setup/all-trashes (unrouted) | SS-02 |
| store-setup/Form.vue | Create/edit store: names ar/en, franchise group, phone+code, country, city, IANA timezone, logo, map lat/lng, location description, active | /store-setup/form[/:id] | SS-03..SS-08 |
| store-setup/list/Home.vue | Loads store by id and passes `store-data` to child routes | /store-setup/:id/* | SS-09 |
| store-setup/list/index.vue | Settings hub (tiles) for a store; subscription popup if not active | /store-setup/:id | (uses SS-09) |
| store-setup/Show.vue + show/Details.vue + show/Subscription.vue | Store details + current subscription, cancel subscription | /store-setup/:id/show | SS-09 data, SS-10, SS-11 |
| store-setup/list/Subscription.vue | Subscribe store to package (month/year) + fake payment confirm | /store-setup/:id/subscription | SS-12, SS-13, SS-14 |
| store-setup/list/subscriptions.vue | Subscription history table + Excel export | /store-setup/:id/subscriptions?store_id= | SS-15, SS-16, SS-17 |
| available-order-types/Form.vue | Enable POS/online and per-channel order types | /store-setup/:id/available-order-types | SS-18..SS-21 |
| central-kitchen/index.vue | Flag store as central kitchen | /store-setup/:id/central-kitchen | SS-22, SS-23 |
| dine-in-areas/index.vue (+tables/*) | Areas (tabs) and tables (circle/square/rectangle, chairs 1..10) | /store-setup/:id/dine-in-areas | SS-24..SS-27 |
| dine-in-areas/Trashes.vue | COPY of menu-setup food-icon trash list (wrong module) | — | SS-28..SS-30 |
| dine-in-tables/index.vue | Table QR codes list, print | /store-setup/:id/dine-in-tables | SS-31 |
| integration-settings/index.vue | Aggregator integration ids per store | /store-setup/:id/integration-settings | SS-32, SS-33 |
| kot-kitchen/index.vue, Trashes.vue | KOT kitchens list / trash | /store-setup/:id/kot-kitchens[/all-trashes] | SS-34..SS-36 |
| kot-kitchen/Form.vue (+steps) | Create/edit KOT: names/desc ar/en, printer, products by category | /store-setup/:id/kot-kitchens/form[/:kot_id] | SS-37..SS-41 |
| kot-kitchen/Show.vue | COPY of loyalty-program show screen | — | SS-42 |
| POS-waiting-time/index.vue | POS order waiting minutes | /store-setup/:id/POS-waiting-time | SS-43, SS-44 |
| printers/index.vue, Trashes.vue | Printers CRUD (name, IP, port) | /store-setup/:id/printers[/all-trashes] | SS-45..SS-49 |
| table-available/index.vue | Minutes until a freed table is available | /store-setup/:id/table-available | SS-50, SS-51 |
| token-screen/index.vue | Token screen on/off, start number, daily reset | /store-setup/:id/token-screen | SS-52, SS-53 |
| work-times/index.vue | Weekly hours (7 days) + report schedule time | /store-setup/:id/work-times | SS-54, SS-55 (+ holidays) |
| work-times/annual-holidays/holidays.vue | Annual holidays CRUD + active switch (embedded) | (child component) | SS-56..SS-59 |
| work-times/indexcopy.vue | Older backup of work-times | — | SS-60 |
| orders/index.vue | Provider orders table with filters; status advance / reject / cancel | /orders (router L1299-1314, permission order.index) | OR-01..OR-04 |
| orders/Show.vue (+show/OrderStatus, OrderDetails, CustomerDetails, OrderSummary) | Order details, timeline, totals, print receipt | /orders/show/:id (permission order.show) | OR-05 |
| orders/show/ChangeStatus.vue, show/Items.vue | Not imported (DEAD) | — | OR-06 |
| products/index.vue | Verified own products | /products (permission products.index) | PR-01, PR-02, PR-05 |
| products/pendingProducts.vue | Pending-verification products | /products/pending | PR-01, PR-03, PR-05 |
| products/rejectedProducts.vue | Rejected products | /products/rejected | PR-01, PR-04, PR-05 |
| products/Form.vue | Create/edit own product (images, names/desc ar/en, categories tree, qty, limit, price, offer, code) | /products/form[/:id] | PR-06..PR-11 |
| products/Show.vue | Product detail + accept/refuse (admin-style) | /products/show/:id | PR-12..PR-14 |
| products/show/** | POS order detail components, not imported (DEAD) | — | none |

### D. Other observations

**Realtime**: none in scope (no pusher/echo/socket/firebase).

**Storage**: none read/written directly in scope. `usePosStore().getPosStore.currency` (Pinia) read in dead products/show/ItemsDetails files.

**Permissions**: no `checkPermission` calls in scope; route meta permissions: `["products","index"|"show"|"update"|"store"]`, `["order","index"|"show"]` (router/index.ts). pending/rejected product routes have NO auth/permission meta.

**i18n**: Request/response values used as i18n keys (backend must keep these exact strings): `STATUS.${subscription.status}`, `STATUS.${order.status}`, `STATUS.${order_status[].key}`, `LABELS.${order.pay_type}`, `LABELS.${order.is_payment}`, `STATUS.${product.verification_status}`, `STATUS.${product.status}`, `$t(posTypeKey)`, `LABELS.${onlineTypeKey}`, `$t(integration.type)`. Backend-provided display strings: `status_trans`, `desc_status_trans`, `is_payment_trans`, `subscription_status`.

**Copy-pasted / admin-looking code**:
- `dine-in-areas/Trashes.vue` = menu-setup food icons trash (`food_icon/trashed`, `food_icon/restore/{id}`).
- `kot-kitchen/Show.vue` = loyalty program show (`loyal_program/{id}`).
- `list/subscriptions.vue` action-menu `name="brand_country"` editing `/scope-settings/countries/form/{id}` (admin), slot not rendered.
- `orders/show/ChangeStatus.vue` (admin statuses `admin_processing|admin_shipping|admin_delivered`, `PUT order/{id}/change_status`).
- `orders/index.vue` filter `provider_id` / provider column (admin leftover).
- `products/Show.vue` accept/refuse product (admin moderation) against `products/{id}/update-status`.
- `products/show/**` POS order components.

**Hard-coded secrets / fake data**: `store-setup/list/Subscription.vue:207` sends `transaction_id = "231231521522"` (placeholder payment), card `**** 4244` displayed static. No API keys in scope.

**Bugs affecting the contract**:
- `store-setup/show/Details.vue:136` uses `axios` without import (would throw) and the cancel button is unreachable.
- `store-setup/index.vue`, `kot-kitchen/index.vue`, `printers/index.vue`: list GETs send NO `store_id`/`page` (store-scoped data not filtered; pagination inert). Compare `dine-in-*`, `holiday`, `work_time`, `token_screen` which DO send `store_id`.
- `store-setup/Form.vue:224` may send `phone_code_id=undefined` (string) if base-phone did not set `phoneCode`.
- `kot-kitchen/Form.vue`: breadcrumbs title uses `route.params.id` (store id) to decide Edit/Add; submit uses `route.params.kot_id`.
- `kot-kitchen/Trashes.vue:22` edit link `/kot-kitchen/form/` (singular) — broken route.
- `work-times`: day code mismatch `tues` (live form) vs `tue` (dead arrays/indexcopy).
- `holidays.vue:194` toasts `res.data.messages` (plural) on DELETE.
- `POS-waiting-time`, `table-available`, `token-screen`, `integration-settings` pass `:time-picker` to base-input which ignores it (plain inputs; values are integers).
- `orders/index.vue:474-477` `stats` undeclared (meta lost); `:500` `btnCancelLoading` undeclared (reject/cancel never sent); `:137` cancel from `preparing` passes no status (would send "undefined").
- `orders/show/OrderSummary.vue`: shows `product_detail.quantity` as line quantity (likely should be item qty); `.toFixed` on `item.price` / price_details numbers -> backend must return JSON NUMBERS, not strings.
- `products/*`: Deleter V1 vs list V2 base mismatch; `items.splice(index,1)` with undefined index.
- `products/Form.vue:370-373` `|| null` turns 0 quantity/price into empty field.
- `products/Form.vue:240-241` derives attachment id from image URL filename — URL format is part of contract.
- `products/index.vue:189` mutates `route.query.categories` (JSON.parse) — base-filter must store it as JSON string e.g. `?categories=[1,2]`.

**DEAD calls (commented or unreachable)**:
- DEAD `store-setup/list/Subscription.vue:222-236` GET `subscriptions/{id}`.
- DEAD `store-setup/list/subscriptions.vue:255-270` GET `report/{id}/client-feedbacks-excel-sheet` (blob).
- DEAD `store-setup/list/subscriptions.vue:74` action-menu `brand_country` (no `actions` header).
- DEAD `store-setup/show/Details.vue:136` POST `cancel_subscription/{id}` (unreachable button).
- DEAD `store-setup/kot-kitchen/index.vue:15` BaseSideFilter (filterLoader never false).
- DEAD `store-setup/work-times/indexcopy.vue` (SS-60).
- DEAD `orders/show/ChangeStatus.vue` PUT `order/{id}/change_status`.
- DEAD `products/Form.vue:322-336` GET `get_categories_features` (apiV1).
- Entire `store-setup/**` unrouted.


## II.4 `src/views/company/` part A (about … members)

Scope: D:\Ewan-Vue-Provider\Ewan-Vue-Provider\src\views\company\{about, admins, banks, blogs, blogsPage, brands, cancel-reasons, categories, categories1, contacts, deals, events, eventsPage, facility, features, governance, home, joins, members} (all subfolders). Repo was read only; nothing modified.

Totals: 78 files, 9,475 lines (all text: .vue + 1 .ts; no binary assets in scope). 121 call-site entries (B1–B121), of which 90 are on live code paths and 31 are DEAD (B18, B23, B32, B37, B39, B46, B47, B52–B59, B63–B66, B79, B80, B108–B116, B118: unrouted files, unrendered slots, never-called functions).

Shared components read to resolve prop-driven calls (outside scope, read only for the relevant parts): components/inputs/BaseFile.vue, BaseFileMulti.vue, BasePhone.vue, BaseSelect.vue, BaseTreeSelect.vue; components/global/Deleter.vue, Restore.vue, BasePagination.vue, MultiArchive.vue; components/inputs/GlobalSwitcher.vue, Switcher.vue; components/menus/ActionMenu.vue; components/filters/BaseFilter.vue, BaseSelect.vue; components/cards/DetailsCard.vue, BlogCard.vue, EventCard.vue, CategoryCard.vue, brands/BrandCard.vue, Categories/Category.vue; utils/permissions.ts; layouts/default/Sidebar.vue; router/index.ts. components/deals/* only grepped.

### B. API call inventory

Unless stated otherwise: client = global `axios` (baseURL `{host}/api/provider`, Bearer + Accept-language default headers), so a URL written as `banks` means `{host}/api/provider/banks`.

#### about/ (routes /about/hero-form, /about/values-form, /about/content-form — routed, no permission meta; CMS / landing-page content, looks copy-pasted from an admin/website-CMS portal)

- B1 `about/content/Form.vue:148` | axios global | GET | `about-content` -> `{host}/api/provider/about-content`
  - Request: no params.
  - Response read: `res.data.data` treated as ARRAY indexed by position: `[0].ar.desc`, `[0].en.desc` -> vision; `[1].ar.desc`, `[1].en.desc` -> goals; `[2].ar.desc`, `[2].en.desc` -> strategies. Also `res.data.data.id` (L160, reads `.id` on the array -> always undefined; harmless). Order of array is load-bearing (0=visions,1=goals,2=strategies). `ar`/`en` objects must be non-null when element exists (`result[1]?.ar.desc` - no `?.` after ar).
  - No .catch -> on error the skeleton stays forever.
- B2 `about/content/Form.vue:132-133` | axios global | POST | `about-content`
  - Request: FormData: `data[visions][ar][desc]`, `data[visions][en][desc]`, `data[goals][ar][desc]`, `data[goals][en][desc]`, `data[strategies][ar][desc]`, `data[strategies][en][desc]` (all strings, required client-side).
  - Response: `res.data.message` -> toast.success; then re-GET B1. Error: `e.response.data.message` toast.
- B3 `about/hero/Form.vue:109` | axios global | GET | `about-hero-content`
  - Response: `res.data.data[0].ar.desc`, `res.data.data[0].en.desc`, `res.data.data[0].id` (array; first element used).
  - No catch.
- B4 `about/hero/Form.vue:93-94` | axios global | POST | `about-hero-content`
  - Request FormData: `ar[desc]`, `en[desc]`.
  - Response `res.data.message` toast; error `e.response.data.message`.
- B5 `about/values/Form.vue:280` | axios global | GET | `about-values`
  - Response: `res.data.data[0..3]` each: `.ar.title`, `.en.title`, `.image.media` (image preview URL; must be full absolute URL since used directly as img src via base-file itemValue), `[0].id`.
  - No catch.
- B6 `about/values/Form.vue:264-265` | axios global | POST | `about-values`
  - Request FormData: `data[0][image]`..`data[3][image]` (value = whatever base-file emitted: the attachment response `res.data.data` from upload — string token/filename; if user didn't re-upload, initialValues.imageN is "" so empty string is sent), `data[i][ar][title]`, `data[i][en][title]` for i=0..3. (descAr/descEn fields exist in initialValues but are never rendered or sent.)
  - Response `res.data.message`; error `e.response.data.message`.
- B7 `about/values/Form.vue:12,31,50,69` | component-prop (base-file x4) | POST | `{VITE_GENERAL_URL}/general/attachments` = `{host}/api/general/attachments` (global axios, so Bearer header IS sent)
  - Request FormData: `file` (single File), `model`=`contents`, `attachment_type`=`image`.
  - Response: `res.data.data` (stored as image value and sent later as `data[i][image]`). Error: `err.response?.data.message` toast.

#### admins/ (routes /admins, /admins/form, /admins/form/:id — routed, permission meta commented out; provider sub-users management)

- B8 `admins/index.vue:128-133` | axios global | GET | `admins`
  - Query: `keyword` (route.query.keyword || ""). No `page` param sent (pagination component shown but page not forwarded here — base-pagination presumably pushes `?page` to route query, which re-triggers fetch via watch, but `page` is NOT included in params -> BUG: pagination never changes page).
  - Response: `res.data.data[]` items: `id`, `full_name`, `image` (img src, full URL), `email`, `phone_complete_form` (rendered as `+{value}`, so must NOT include leading +), `is_admin_active_user` (boolean-ish, bound to GlobalSwitcher v-model; negated with `!`); `res.data.meta` -> base-pagination `:item` (expects meta pagination object: last_page/current_page...).
- B9 `admins/index.vue:49-50` | component-prop (GlobalSwitcher) | POST (with `_method=PATCH` default) | `admins/${item.id}/toggle-active-user`
  - Request FormData: `_method`=`PATCH` only (no status field sent when url prop is given).
  - Response: none read; toast uses local i18n text. Error `err.response.data.message ?? err.response.data.messages`.
- B10 `admins/index.vue:57` | component-prop (Deleter) | DELETE (axios method DELETE with FormData body) | `admins/${item.id}`
  - Request body FormData: `id`.
  - Response: `res.data.message` (fallback `res.data.messages`), `res.data.data` emitted. Error `err.response.data?.message` shown in modal.
- B11 `admins/Form.vue:200` | axios global | GET | `admins/${route.params.id}`
  - Response `res.data.data`: `full_name`, `email`, `phone`, `country` (object; used as phoneCode value -> needs `phone_code`, `phone_number_limit`, `id`), `role.id` (nullable), `image` ?? `logo` (preview URL), `id`.
  - No catch.
- B12 `admins/Form.vue:164-165` | axios global | POST | `admins` (create) or `admins/${values.id}` with `_method=PUT` (update)
  - Request FormData: `_method`=`PUT` (edit only), `image` (only if a new upload: attachment token from B14), `full_name`, `phone`, `phone_code` (= selected country `.phone_code`), `email`, `role_id` (only if set), `password` (only if filled). Note cPassword is NOT sent (no password_confirmation).
  - Note: on update uses `values.id` - VeeForm initial-values includes `id` set at L212 so works.
  - Response: `res.data.message` toast; redirect `/admins`. Error: `e.response.data.message` only (no per-field errors).
- B13 `admins/Form.vue:28` | component-prop (base-phone url="countries") | GET | `countries` -> `{host}/api/provider/countries`
  - Response `res.data.data[]`: `id`, `phone_code`, `phone_number_limit` (number, used for exact-length validation). First item auto-selected if no value.
- B14 `admins/Form.vue:12` | component-prop (base-file modalName="users") | POST | `{host}/api/general/attachments` FormData `file`, `model`=`users`, `attachment_type`=`image`; response `res.data.data`.
- B15 `admins/Form.vue:31-32` | component-prop (base-select url="role-names") | GET | `role-names` -> `{host}/api/provider/role-names`
  - Response `res.data.data[]`: `id` (option value), `name` (label).

#### banks/ (routes /banks [perm banks.index], /banks/form [banks.store], /banks/form/:id [banks.update] — routed; a lookup list of bank names with ar/en/urd translations — looks like an admin-side lookup copied in)

- B16 `banks/index.vue:73-78` | axios global | GET | `banks`
  - Query: `page` (route.query.page || 1). No keyword.
  - Response: `res.data.data[]` -> DetailsCard (see component reads below); `res.data.meta` -> base-pagination (`last_page`). Error: `err.response.status` 404 -> NotFound, 500 -> GlobalError.
  - DetailsCard template reads per item: `image` (img src, optional), `name` (localized string), `desc` || `tag`, `parent.name`, `type`, `is_active` (only if showAcivate - false here), `created_at` (displayed raw string), `id`.
- B17 `banks/index.vue:20-22` -> DetailsCard -> ActionMenu (`components/menus/ActionMenu.vue:148-151`) | component-prop | DELETE | `banks/${item.id}` (built as `${url}/${item.id}` with url="banks")
  - No body. Response `res.data.messages ?? res.data.message` toast. Error `err.response.data.message`.
  - Shown only when `checkPermission('banks','destroy')`; edit when `checkPermission('banks','update')`.
- B18 `banks/index.vue:22` DetailsCard `:activate="banks/${item.id}/toggle-active-item"` -> GlobalSwitcher | would be POST `_method=PATCH` to `banks/{id}/toggle-active-item` — NOT rendered because `:show-acivate="false"`. Mark DEAD/unreachable.
- B19 `banks/Form.vue:133` | axios global | GET | `banks/${route.params.id}`
  - Response `res.data.data`: `ar.name`, `en.name`, `urd.name` (all three objects required non-null — no optional chaining), `id`.
  - No catch.
- B20 `banks/Form.vue:97-98` | axios global | POST | `banks` or `banks/${values.id}` + `_method=PUT`
  - Request FormData: `ar[name]`, `en[name]`, `urd[name]` (Urdu key is `urd`, all required).
  - Response `res.data.message`; redirect /banks. Error `e.response.data.message`.

#### blogs/ (routes /blogs, /blogs/form, /blogs/form/:id — routed, permission meta commented out; public website blog CMS — admin/website-content feature copied into provider portal)

- B21 `blogs/index.vue:72-78` | axios global | GET | `blogs`
  - Query: `page` (|| 1), `keyword` (|| "").
  - Response: `res.data.data[]` rendered by `components/cards/BlogCard.vue`: `item.image.media` (img src — note: OBJECT with `.media` here), `item.name` (alt), `item[locale].title`, `item[locale].desc` where locale = `en`|`ar` (so list items must carry full `ar` and `en` translation objects), `id`. `res.data.meta` -> pagination. Errors: `err.response.status` 404/500.
- B22 BlogCard -> ActionMenu (`components/cards/BlogCard.vue:19`, ActionMenu L148-151) | component-prop | DELETE | `blogs/${item.id}`; response `res.data.messages ?? res.data.message`; error `err.response.data.message`. (edit/remove always shown, no permission check.)
- B23 `blogs/index.vue:21` `:activate="blogs/${item.id}/toggle-active-item"` — BlogCard's switcher is commented out -> DEAD.
- B24 `blogs/Form.vue:232` | axios global | GET | `blogs/${route.params.id}`
  - Response `res.data.data`: `ar.title`, `en.title`, `ar.sub_title`, `en.sub_title`, `ar.desc`, `en.desc`, `image` (used DIRECTLY as preview URL string — inconsistent with list where `image.media` is used; if show returns `{media}` object the preview breaks), `id`.
  - DEAD (commented) reads: `author`, `date`, `sections[].{ar,en,urd}.{title,desc}`, `sections[].image`, `sections[].id`.
  - No catch.
- B25 `blogs/Form.vue:215-216` | axios global | POST | `blogs` or `blogs/${route.params.id}` + `_method=PUT`
  - Request FormData: `ar[title]`, `en[title]`, `ar[sub_title]`, `en[sub_title]`, `ar[desc]`, `en[desc]`, `image` (only if a new upload; value = attachment token from B26). DEAD (commented): `author`, `date`.
  - Response `res.data.message`; redirect /blogs. Error `e.response.data.message`.
- B26 `blogs/Form.vue:12` | component-prop (base-file) | POST | `{host}/api/general/attachments` FormData `file`, `model`=`blogs`, `attachment_type`=`image`; response `res.data.data`.

#### blogsPage/ (route /blogs/hero-form name blogs-hero-form — routed; website CMS hero text)

- B27 `blogsPage/hero/Form.vue:109` | axios global | GET | `blog-hero-content`
  - Response `res.data.data[0]`: `.ar.desc`, `.en.desc`, `.id`. No catch.
- B28 `blogsPage/hero/Form.vue:93-94` | axios global | POST | `blog-hero-content`
  - Request FormData `ar[desc]`, `en[desc]`. Response `res.data.message`; error `e.response.data.message`.

#### brands/ (routes /brands [brands.index], /brands/form [brands.store], /brands/form/:id [brands.update] — routed; Show.vue and Trashes.vue NOT routed)

- B29 `brands/index.vue:151-158` | axios global | GET | `brands`
  - Query: `category_id` (route.query.category ?? null -> axios omits null), `keyword` (|| ""), `page` (+query.page || 1).
  - Response `res.data.data[]` rendered by `components/cards/brands/BrandCard.vue`: `image` (img src string URL), `name`, `id`, `is_active` (GlobalSwitcher v-model, toggled via `!`), `created_at` (raw string), `categories[]` (REQUIRED array — `item.categories.length` without `?.`) each `.id`, `.name`. `res.data.meta` -> pagination; also `paginator.total` decremented on remove (meta must have `total`). Error: `err.response.status` 404/500.
- B30 BrandCard GlobalSwitcher (`components/cards/brands/BrandCard.vue:15`; url from `brands/index.vue:65`) | component-prop | POST + `_method=PATCH` | `brands/${item.id}/toggle-active-item`; FormData only `_method`. Error `err.response.data.message ?? .messages`.
- B31 BrandCard -> ActionMenu | component-prop | DELETE | `brands/${item.id}`; response `res.data.messages ?? res.data.message`.
- B32 `brands/index.vue:206-207` | axios global | POST | `import_sub_category` — FormData `subCategory_file` (raw File, base-file with return-file). Modal is only opened by `exportItme()` which is never called (the button template is commented out) -> DEAD/unreachable. Response `res.data.message`.
  - DEAD (commented) links: `axios.defaults.baseURL + 'export_sub_category?lang=' + locale`, `... 'export_sample_sub_category_data?lang=' + locale` (L21-46).
- B33 `brands/Form.vue:52` | axios global | GET | `brands/${route.params.id}`
  - Response `res.data.data`: `ar.name`, `en.name`, `urd.name`, `image` (preview URL string), `categories[0].parent.id` (REQUIRED: at least 1 category with a non-null `parent` object, else TypeError), `categories[].id`, `is_active` (boolean, bound to v-switch and later sent as `+value`). No catch.
- B34 `brands/steps/CategoryDetails.vue:161-162` | axios global | POST | `brands` or `brands/${route.params.id}` + `_method=PUT`
  - Request FormData: `_method` (edit), `is_active` (0/1 via `+bool`), `ar[name]`, `en[name]`, `urd[name]`, `categories[${i}][category_id]` (sub-category ids; from base-select multi objects `.id`), `image` (only if newly uploaded; attachment token). main_category itself is NOT sent.
  - Response `res.data.message`; redirect name `brands`. Error `e.response.data.message`.
- B35 `brands/steps/CategoryDetails.vue:23-25` | component-prop (base-select) | GET | `categories-without-paginated` -> `res.data.data[]` `{id, name}`.
- B36 `brands/steps/CategoryDetails.vue:26-28` | component-prop (base-select, multiple) | GET | `categories-without-paginated?category_id=${values.main_category}` (query string inline; when main_category is null it literally sends `category_id=null`) -> `res.data.data[]` `{id, name}`.
- B37 `brands/steps/CategoryDetails.vue:184-189` | axios global | GET | `categories-without-paginated` params `{category_id: id}` — function `getSubCategory` is never called -> DEAD.
- B38 `brands/steps/CategoryDetails.vue:32` | component-prop base-file | POST `{host}/api/general/attachments` FormData `file`, `model`=`brands`, `attachment_type`=`image`.
- B39 `brands/Trashes.vue:99-104` (NOT ROUTED -> DEAD) | axios global | GET | `sub_category/trashed` params `keyword`, `page`; response `res.data.data[]`, `res.data.meta`. Renders `components/cards/Categories/Category.vue` with `url="sub_category"` (ActionMenu DELETE `sub_category/{id}`), `activate="sub_categories"` (GlobalSwitcher POST `_method=PATCH` to literally `sub_categories`), and fixed GlobalSwitcher `categories/${item.id}/toggle-latest-category`. Category card reads `image`, `name`, `facility_type.name`, `parent.name`, `numb_children`, `created_at`, `is_active`, `is_latest`. All DEAD (unrouted).
- `brands/Show.vue` — NOT routed; imports `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue` which do NOT exist in brands/ (would fail to compile if ever imported). No API calls. DEAD.

#### cancel-reasons/ (routes /cancel-reasons [cancel_reasons.index], /cancel-reasons/form/:id [perm cancel_reasons.STORE], /cancel-reasons/form [perm cancel_reasons.UPDATE] — store/update swapped in router meta; Show.vue NOT routed)

- B40 `cancel-reasons/index.vue:101-108` | axios global | GET | `cancel_reasons`
  - Query: `keyword` (|| ""), `type` (|| ""; filter options "", `deal`, `story`, `order` via base-filter select input name `type`), `page` (+|| 1).
  - Response `res.data.data[]` mapped: `title` -> name, `type` (enum string `deal|story|order`, translated via i18n key `order_type.{type}`), plus DetailsCard reads: `id`, `image` (optional), `desc`/`tag` (optional), `parent.name` (optional), `is_active` (switcher shown: showAcivate=true), `created_at`. `res.data.meta` (needs `last_page`, `total`). No error UI.
  - DetailsCard has no `permission-key` -> `checkPermission(undefined, ...)` -> false for non-super users (edit/delete menu & switcher disabled unless getRoles is null).
- B41 DetailsCard GlobalSwitcher | component-prop | POST + `_method=PATCH` | `cancel_reasons/${item.id}/toggle-active-item`.
- B42 DetailsCard -> ActionMenu | component-prop | DELETE | `cancel_reasons/${item.id}`.
- B43 `cancel-reasons/Form.vue:54-55` | axios global | GET | `cancel_reasons/${route.params.id}`
  - Response `res.data.data`: `ar.title`, `en.title`, `urd.title` (all required non-null), `type` (enum string, must match option ids `order|story|deal`), `is_active` (boolean for v-switch). Error: `err.response.status` 404/500 -> NotFound/GlobalError.
- B44 `cancel-reasons/steps/FacilityDetails.vue:139-140` | axios global | POST | `cancel_reasons` or `cancel_reasons/${route.params.id}` + `_method=PUT`
  - Request FormData: `is_active` (0/1), `ar[title]`, `en[title]`, `urd[title]`, `type` (`order|story|deal`).
  - Response `res.data.message`; redirect /cancel-reasons. Error `e.response.data.message`.
  - Select options static (no HTTP).
- `cancel-reasons/Show.vue` — NOT routed; imports non-existent `./show/Details.vue` etc. No calls. DEAD (identical copy of brands/Show.vue).

#### categories/ (routes /categories [categories.index] — IN SIDEBAR (Sidebar.vue:206, the only scope screen in the sidebar), /categories/form & /categories/form/:id [categories.store/update] — routed but Form.vue is actually a copy-pasted USERS form)

- B45 `categories/index.vue:214-224` | axios global | GET | `categories`
  - Query built with URLSearchParams: `user_type` (route.query.type || "" — leftover from users screen; always "" since no filter UI is rendered), `keyword` (|| ""), `page` (+|| 1).
  - Response `res.data.data[]` rendered via `components/cards/CategoryCard.vue`: `image` (img src URL string), `name` (localized), `id` (key). `res.data.meta` -> pagination. No error UI except loader off (errResponse never set -> NotFound/GlobalError branches unreachable).
  - Read-only screen for provider (no add/edit/delete buttons; ActionMenu & switcher commented out in CategoryCard).
- B46 `categories/index.vue:245-246` | axios global | POST | `change-user-status/${id}` FormData `status`=`refused`, `notes` — function `cancelOrder` never called (no template trigger) -> DEAD. Reads `res.data.data.status`.
- B47 `categories/index.vue:267-270` | axios global | POST | `change-user-status/${id}` JSON `{status:"accepted"}` — `acceptOrder` never called -> DEAD. Reads `res.data.data.status`, error `err.response.data.message`.
- B48 `categories/Form.vue:207` | axios global | GET | `users/${route.params.id}` (copy of a users form — routed under /categories/form/:id but nothing links to it)
  - Response `res.data.data`: `full_name`, `email`, `phone`, `country` (object with `phone_code`, `phone_number_limit`, `id`), `image` ?? `logo`, `id`. DEAD (commented): `user_type.id`.
- B49 `categories/Form.vue:171-172` | axios global | POST | `users` or `users/${values.id}` + `_method=PUT`
  - Request FormData: `_method` (edit), `image` (attachment token if uploaded), `full_name`, `phone`, `phone_code` (country.phone_code), `email`, `user_type`=`"user"` (hard-coded), `password` (optional). Response `res.data.message`; redirect `/users` (a route that does not exist in this router -> NotFound). Error `e.response.data.message`.
- B50 `categories/Form.vue:28` | component-prop base-phone | GET | `countries` -> `res.data.data[]` `{id, phone_code, phone_number_limit}`.
- B51 `categories/Form.vue:12` | component-prop base-file | POST `{host}/api/general/attachments` `file`, `model`=`users`, `attachment_type`=`image`.
- DEAD (commented) `categories/Form.vue:31-38` base-select `url="type-names"`.

#### categories1/ (NOT ROUTED anywhere — no reference in router/index.ts nor any import; the commented-out `main-categories` block in router points to categories/, not categories1/. Entire folder is DEAD admin "main-categories" CRUD. Calls listed for completeness, all DEAD)

- B52 DEAD `categories1/index.vue:83-89` | axios global | GET | `categories` params `keyword`, `page`; reads `res.data.data[]` (via `components/cards/Categories/Category.vue`: `image`, `name`, `facility_type.name`, `parent.name`, `numb_children`, `created_at`, `is_active`, `is_latest`, `id`), `res.data.meta` (+`total`); error `err.response.status` 404/500.
- B53 DEAD Category card GlobalSwitcher | POST + `_method=PATCH` | `categories/${item.id}/toggle-active-item`.
- B54 DEAD Category card GlobalSwitcher | POST + `_method=PATCH` | `categories/${item.id}/toggle-latest-category`.
- B55 DEAD Category card ActionMenu | DELETE | `categories/${item.id}`.
- B56 DEAD `categories1/Form.vue:51` | GET | `categories/${route.params.id}` -> `res.data.data`: `ar.name`, `en.name`, `urd.name`, `facility_type?.id`, `image`, `ordering`, `is_active`.
- B57 DEAD `categories1/steps/CategoryDetails.vue:141-142` | POST | `categories` or `categories/${id}` + `_method=PUT`; FormData `is_active` (0/1), `ar[name]`, `en[name]`, `urd[name]`, `facility_type_id`, `image` (optional attachment token). Response `res.data.message`.
- B58 DEAD `categories1/steps/CategoryDetails.vue:18-20` base-select | GET | `facility-types-without-paginated` -> `res.data.data[]{id,name}`.
- B59 DEAD `categories1/steps/CategoryDetails.vue:24` base-file | POST `{host}/api/general/attachments` `model`=`categories`.
- `categories1/Show.vue` — DEAD, imports non-existent `./show/*.vue`.

#### contacts/ (routes /contacts, /contacts/show/:id — routed, permission meta commented out; not in sidebar/no inbound links -> URL-only. "Contact us" messages inbox — admin-portal feature)

- B60 `contacts/index.vue:177-185` | axios global | GET | `contacts`
  - Query (URLSearchParams): `page` (+query.page || 1), `keyword` (|| "").
  - Response `res.data.data[]`: `image` (avatar URL), `full_name`, `email`, `content` (string), `created_at` (parsed with `new Date()` -> must be ISO-8601 / JS-parseable datetime, rendered as date + time), `read_at` (nullable; ISO datetime; null => "Unread" + red badge), `id` (link to /contacts/show/{id}). `res.data.meta` -> pagination. No error UI.
- B61 `contacts/Show.vue:50-55` | axios global | GET | `contacts/${route.params.id}`
  - Query: `keyword` = `route.params.keyword || ""` (route has no keyword param -> always "" ; harmless bug).
  - Response `res.data.data` (typed `ContactType` in contacts/types.ts: `id:number, status:string, email, full_name, created_at, read_at, content, replies:any[]`). Read in ContactDetails: `created_at` (Date-parsed), `read_at` (nullable, Date-parsed), `full_name`, `email` (optional), `content`, `id`, `status` (only in dead close flow). Read in ContactReplies: `full_name`, `email`, `replies[]` (REQUIRED array — spread `[...value.replies]`) each `id`, `content`, `created_at` (displayed RAW string — so server-formatted string expected here). Commented: `image`, `phone_code`, `phone`, `replies[].image`, `replies[].full_name`.
  - Presumably GET marks as read server-side (FE does not call any mark-read endpoint).
- B62 `contacts/show/ContactReplies.vue:158-159` | axios global | POST | `contacts/${route.params.id}/reply`
  - Request FormData: `reply` (string).
  - Response `res.data.data.replies[]` (full updated contact returned; replaces message list; each `id`, `content`, `created_at`). Error: `e.message` (axios message, not server message).
- B63 `contacts/show/ContactDetails.vue:116-117` | axios global | GET | `close-contact/${props.contact.id}` — only triggered from ConfirmModal whose open button is commented out (L7-15) -> DEAD. Would read `res.data.message`, `res.data.data.status`; error `e.message`.
- B64 `contacts/reasons/index.vue:97-104` | axios global | GET | `ticket-types` — Query `page` (= route.query.page_num || 1). Response `res.data.data[]`: `title`, `send_type` (rendered via `$t(item.send_type)` only if column existed — headers only include `title` & `actions`, so send_type slot unused), `id`, `en.title`, `ar.title`, `urd.title` (for edit); `res.data.meta` (+`total`).
  - REACHABILITY: Reasons modal is opened by base-filter `@action` in contacts/index.vue:6-7, but that base-filter has no `btn-name` so the button (`v-if="btnName && canStore"`) is never rendered -> the whole ticket-types modal is effectively DEAD/unreachable.
- B65 `contacts/reasons/index.vue:33` ActionMenu name="ticket-types" | DELETE | `ticket-types/${item.id}` (DEAD per above).
- B66 `contacts/reasons/index.vue:130-131` | axios global | POST | `ticket-types` or `ticket-types/${id}` + `_method=PUT`; FormData `type`=`about` (hard-coded), `ar[title]`, `en[title]`, `urd[title]` (BUG: sends nameEn as urd). Response `res.data.message`; error `e.response.data.message`. (DEAD per above.)
- `contacts/reasons/Form.vue` — no HTTP; emits values `{id,nameAr,nameEn,nameUr}`. References undefined `arrangedArray` (only if key additionalData).

#### deals/ (routes /deals [deals.index], /deals/:id [deals.show] with children '' / products / offers — routed; linked from NotificationsCard (`/deals/{key_id}`) and DealsCard; NOT in sidebar. Genuine provider feature: incoming "deal" (bulk RFQ) requests that the provider accepts/rejects)

- B67 `deals/index.vue:105-116` | axios global | GET | `deals`
  - Query (URLSearchParams, all always present): `keyword` (|| ""), `status` (|| ""; options `pending|accepted|refused`), `category_id` (= route.query.category || ""), `page` = `route.query.type || +route.query.page || 1` (BUG: if a `type` query exists it is sent as page; no `type` filter exists here so normally page).
  - Response `res.data.data[]` -> `components/deals/DealsCard.vue` (out of my scope; grep-level reads: `id`, `products_count`, `created_at` (raw string), `first_product.main_image`, `first_product.name`, `sub_total`, `sub_categories[].{id,name}`, `offers_count`, `status` (`pending|accepted|refused`)). `res.data.meta` -> pagination. Error `err.response.status` 404 -> not-found, 500 -> back-error.
  - NOTE: DealsCard itself also POSTs `deals/${id}/update-status` (components/deals/DealsCard.vue:145,162) — same contract as B70/B71.
- B68 `deals/index.vue:45-53` | component-prop (base-filter input -> components/filters/BaseSelect.vue:82-84 `axios({url: item.url})`) | GET | `categories-without-paginated` -> `res.data.data[]` `{id, name}`; selected id pushed to route.query.category.
- B69 `deals/Show.vue:191-193` | axios global | GET | `deals/${route.params.id}`
  - Response `res.data.data` stored as `deal` and passed to child routes. Read in Show.vue: `id`, `status` (`pending|accepted|refused`; i18n `STATUS.{status}`; color map). Children (out of scope, grep-level): DealsDetails: `serial_number`, `created_at` (Date-parsed), `offers_count`, `total`, `user.facility_type.name`, `user.full_name`, `user.email`, `user.created_at`, `address.address`, `address.lat`, `address.lng`, `sub_total`, `shipping_type`, `date`, `shipping_price`, `notes`; DealsProducts: `products[].{id,name,main_category.name,sub_category.name,price,quantity}`; DealsOffers: `offers[]` (REQUIRED array, `.length`) each `{id, order_id, sub_total, date, user.full_name, pay_type, is_available_all}`.
  - Error: `err.response.status` 404/500.
- B70 `deals/Show.vue:149-150` | axios global | POST | `deals/${id}/update-status`
  - Request FormData: `status`=`refused`, `notes` (rejection reason text, required).
  - Response `res.data.data.status`. Error: `toast.error(err.response.data.message)` — BUG: `toast` is NOT imported in Show.vue -> ReferenceError on error path.
- B71 `deals/Show.vue:166-169` | axios global | POST | `deals/${id}/update-status`
  - Request: JSON body `{ "status": "accepted" }` (NOT FormData — backend must accept both JSON and multipart on this endpoint).
  - Response `res.data.data.status`. Error: `err.response.data.message` shown in notify modal for 3s.
- `deals/show/index.vue`, `deals/show/Products.vue`, `deals/show/offers/index.vue` — thin wrappers passing `deal` prop to components/deals/*; no HTTP.

#### events/ (routes /events, /events/form, /events/form/:id — routed, permissions commented; website-CMS events/news — admin-portal copy; events/sections/* NOT routed and not imported (only referenced inside commented `<sections-list>` blocks) -> DEAD)

- B72 `events/index.vue:73-79` | axios global | GET | `events`
  - Query: `page` (|| 1), `keyword` (|| "").
  - Response `res.data.data[]` -> `components/cards/EventCard.vue`: `main_image.media` (img src; OBJECT with `media`), `[locale].title`, `[locale].desc` (needs `ar` and `en` translation objects on list items), `id`. `res.data.meta` -> pagination. Error `err.response.status` 404/500.
- B73 EventCard -> ActionMenu | component-prop | DELETE | `events/${item.id}`. (`:activate="events/{id}/toggle-active-item"` passed but EventCard's switcher is commented out -> DEAD.)
- B74 `events/Form.vue:254` | axios global | GET | `events/${route.params.id}`
  - Response `res.data.data`: `ar.title`, `en.title`, `ar.desc`, `en.desc`, `images[]` (each used as preview in BaseFileMulti: `image.media || image` for src, and `image.id` -> enables per-item Deleter), `videos[]` (same shape: `{id, media}` objects or URL strings), `main_image.media` (URL), `id`. DEAD (commented): `author`, `sections[]`.
  - No catch.
- B75 `events/Form.vue:237-238` | axios global | POST | `events` or `events/${route.params.id}` + `_method=PUT`
  - Request FormData: `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`, `main_image` (attachment token, only if newly uploaded), `images[${i}]` (values = whatever multi-upload returned in `res.data.data` array items — on edit without re-upload, `values.images` is `[]`, so nothing sent), `videos[${i}]` (same). DEAD: `author`, `date`.
  - Response `res.data.message`; redirect /events. Error `e.response.data.message`.
- B76 `events/Form.vue:12` | component-prop base-file | POST `{host}/api/general/attachments` `file`, `model`=`events`, `attachment_type`=`image`.
- B77 `events/Form.vue:18,24` | component-prop base-file-multi (components/inputs/BaseFileMulti.vue:188-196) | POST | `{VITE_GENERAL_URL}/general/multi-attachments` = `{host}/api/general/multi-attachments`
  - Request FormData per file i: `data[i][attachment_type]` (`image` for images, `file` for videos), `data[i][file]`, `data[i][model]`=`events`.
  - Response `res.data.data` (array; emitted as the field value, later sent as `images[i]` / `videos[i]`). Error `err.response?.data.message`.
- B78 `events/Form.vue:18,24` deleteUrl="/general/attachments" -> BaseFileMulti renders `<Deleter method="delete" :url="generalUrl + deleteUrl + '/' + image.id">` for existing items having `.id` | DELETE | `{host}/api/general/attachments/${image.id}` (absolute URL from VITE_GENERAL_URL; global axios so Bearer sent). Body FormData `id`. Response `res.data.message ?? messages`.
- B79 DEAD `events/sections/SectionCard.vue:4-5` | Deleter | DELETE | `delete_blog_section/${item.id}` (FormData `id`; `modal-type=""` so no `model`).
- B80 DEAD `events/sections/index.vue:21` base-file | POST `{host}/api/general/attachments` `model`=`blog_sections`.

#### eventsPage/ (route /events/hero-form name events-hero-form — routed; CMS hero text. File is identical to blogsPage/hero/Form.vue except URL & labels)

- B81 `eventsPage/hero/Form.vue:109` | axios global | GET | `event-hero-content` -> `res.data.data[0].ar.desc`, `.en.desc`, `.id`. No catch.
- B82 `eventsPage/hero/Form.vue:93-94` (url set L88) | axios global | POST | `event-hero-content` FormData `ar[desc]`, `en[desc]`; response `res.data.message`; error `e.response.data.message`.

#### facility/ (routes /facility [facility-types.index], /facility/form/:id [facility-types.update], /facility/form [facility-types.store] — routed, URL-only (not in sidebar); admin lookup "facility types" (provider=Wholesaler / wholesale=Retailer); Show.vue NOT routed)

- B83 `facility/index.vue:98-105` | axios global | GET | `facility-types`
  - Query: `keyword` (|| ""), `type` (|| ""; options "", `provider`, `wholesale`), `page` (+|| 1).
  - Response `res.data.data[]`: `type` (enum `provider` | anything-else => label Retailer), plus DetailsCard reads `id`, `image` (URL), `name`, `desc`/`tag`, `parent.name`, `is_active` (switcher shown), `created_at`. `res.data.meta` (+`total`). No error UI.
- B84 DetailsCard GlobalSwitcher | POST + `_method=PATCH` | `facility-types/${item.id}/toggle-active-item` (enabled only with `checkPermission('facility-types','update')`).
- B85 DetailsCard -> ActionMenu | DELETE | `facility-types/${item.id}` (shown if `checkPermission('facility-types','destroy')`).
- B86 `facility/Form.vue:54-55` | axios global | GET | `facility-types/${route.params.id}`
  - Response `res.data.data`: `ar.name`, `en.name`, `urd.name` (required), `type` (`provider|wholesale`), `image` (preview URL), `ordering` (copied into initialValues; unused), `is_active` (boolean). Error `err.response.status` 404/500.
- B87 `facility/steps/FacilityDetails.vue:156-157` | axios global | POST | `facility-types` or `facility-types/${route.params.id}` + `_method=PUT`
  - Request FormData: `is_active` (0/1), `ar[name]`, `en[name]`, `urd[name]`, `type` (`provider|wholesale`), `image` (attachment token, only if newly uploaded).
  - Response `res.data.message`; redirect /facility. Error `e.response.data.message`.
- B88 `facility/steps/FacilityDetails.vue:30` base-file | POST `{host}/api/general/attachments` `file`, `model`=`facility_types`, `attachment_type`=`image`.
- `facility/Show.vue` — DEAD, unrouted, imports non-existent `./show/*.vue`.

#### features/ (routes /features [features.index], /features/form/:id [features.update], /features/form [features.store] — routed, URL-only; "product features" lookup (ar/en/urd names) — admin lookup copy)

- B89 `features/index.vue:113-119` | axios global | GET | `features`
  - Query: `page` (|| 1), `country_id` (route.query.country_id ?? "" — leftover from a cities screen; filter commented out).
  - Response `res.data.data[]` -> DetailsCard (`id`, `name`, `image`, `desc`/`tag`, `parent.name`, `type`, `created_at`; `is_active` switcher NOT shown since showAcivate not passed). `res.data.meta`. Error `err.response.status` 404/500.
- B90 DetailsCard -> ActionMenu | DELETE | `features/${item.id}` (if `checkPermission('features','destroy')`). `:activate="features/{id}/toggle-active-item"` passed but not rendered -> DEAD.
- B91 `features/Form.vue:137` | axios global | GET | `features/${route.params.id}` -> `res.data.data`: `ar.name`, `en.name`, `urd.name` (required), `id`. No catch.
- B92 `features/Form.vue:101-102` | axios global | POST | `features` or `features/${values.id}` + `_method=PUT`; FormData `ar[name]`, `en[name]`, `urd[name]`. Response `res.data.message`; redirect /features. Error `e.response.data.message`.

#### governance/ (routes /governance/disclosure, /governance/regulations — routed, URL-only; corporate-website CMS (governance disclosure PDF + policies) — clearly copied from a public-website admin)

- B93 `governance/disclosure/Form.vue:135` | axios global | GET | `governance-disclosure-and-orality`
  - Response `res.data.data[0]` (REQUIRED to exist: `result.image?.media` dereferences `result` without `?.` -> TypeError on empty array): `.image.media` (image URL preview), `.file.media` (PDF URL, stored into the `file` field value itself), `.id`. No catch.
- B94 `governance/disclosure/Form.vue:119-120` | axios global | POST | `governance-disclosure-and-orality`
  - Request FormData: `image` (attachment token, only if newly uploaded), `file` (EITHER new attachment token from base-file upload OR — if not re-uploaded — the existing `file.media` URL string that was prefilled; backend must tolerate a URL echo).
  - Response `res.data.message`; re-GET. Error `e.response.data.message`.
- B95 `governance/disclosure/Form.vue:15,28` base-file x2 | POST `{host}/api/general/attachments` — (1) `model`=`contents`, `attachment_type`=`image`; (2) `model`=`contents`, `attachment_type`=`file` (PDF).
- B96 `governance/regulations/Form.vue:155` | axios global | GET | `governance-policies-and-regulations`
  - Response `res.data.data[0]`: `.ar.desc`, `.en.desc` (via `result?.ar.desc`), `.image.media` (no `?.` on result -> TypeError if empty), `.file.media`, `.id`. No catch.
- B97 `governance/regulations/Form.vue:139-140` | axios global | POST | `governance-policies-and-regulations`
  - Request FormData: `image` (if new token), `file` (token or echoed URL as above), `ar[desc]`, `en[desc]`.
  - Response `res.data.message`; error `e.response.data.message`.
- B98 `governance/regulations/Form.vue:15,28` base-file x2 | POST `{host}/api/general/attachments` (`contents`/`image`, `contents`/`file`).

#### home/ (routes /home/hero-form, /home/points-form, /home/un-form — routed, URL-only; public-website landing-page CMS — admin-portal copy)

- B99 `home/hero/Form.vue:148` | axios global | GET | `home-hero-section` -> `res.data.data[0]`: `.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image.media` (URL), `.id`. No catch.
- B100 `home/hero/Form.vue:132-133` | axios global | POST | `home-hero-section` FormData: `image` (token, only if newly uploaded), `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`. Response `res.data.message`; error `e.response.data.message`.
- B101 `home/hero/Form.vue:11` base-file | POST `{host}/api/general/attachments` `model`=`contents`, `attachment_type`=`image`.
- B102 `home/points/Form.vue:283` | axios global | GET | `home-hero-point` -> `res.data.data[0..2]` each `.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image.media`; `[0].id`. No catch.
- B103 `home/points/Form.vue:267-268` (url L245) | axios global | POST | `home-hero-point`
  - FormData: `data[i][image]` (i=0..2; ALWAYS appended — token if uploaded, else "" empty string), `data[i][ar][title]`, `data[i][en][title]`, `data[i][ar][desc]`, `data[i][en][desc]`.
  - BUG: image validators (L166,199,232) test `initialValues.preview` (non-existent; should be previewN) -> user must re-upload all 3 images on every save, so in practice `data[i][image]` is always a fresh token.
  - Response `res.data.message`; error `e.response.data.message`.
- B104 `home/points/Form.vue:12,35,58` base-file x3 | POST `{host}/api/general/attachments` `model`=`contents`, `attachment_type`=`image`.
- B105 `home/un/Form.vue:109` | axios global | GET | `home-united-nations-goals-content` -> `res.data.data[0].ar.desc`, `.en.desc`, `.id`. No catch.
- B106 `home/un/Form.vue:93-94` (url L88) | axios global | POST | `home-united-nations-goals-content` FormData `ar[desc]`, `en[desc]`; response `res.data.message`; error `e.response.data.message`.

#### joins/ (route /joins only (no form/show child routes) — routed, URL-only; "join requests" (membership applications to an association — fields like id_card_number, annual_subscription_amount) — clearly copied from an unrelated admin portal)

- B107 `joins/index.vue:311-321` | axios global | GET | `join-request`
  - Query (URLSearchParams): `user_type` (route.query.type || ""; filter UI commented so always ""), `keyword` (|| ""), `page` (+|| 1).
  - Response `res.data.data[]` — ONLY columns whose `key` is in `headers` render. Rendered: `name` (raw, column key "name", no slot), `email` (slot: mailto + text), `phone` (slot: tel link + text), `work_place`, `id_card_number`, `id_card_resource`, `d_o_b`, `residence_place`, `annual_subscription_amount`, `created_at` (all raw strings). `id` as item-key. `res.data.meta` -> pagination.
  - Slots defined but NOT rendered (no matching header) -> DEAD reads: `full_name`, `image`, `company.name`, `is_admin_active_user`, `is_ban`, `status` (`pending` etc.), `account_verification`.
- B108 DEAD `joins/index.vue:61-62` GlobalSwitcher | POST `_method=PATCH` | `joins/${item.id}/toggle-active-user` (slot `item.is_admin_active_user` not rendered).
- B109 DEAD `joins/index.vue:66` GlobalSwitcher | POST `_method=PATCH` | `joins/${item.id}/toggle-ban-user`.
- B110 DEAD `joins/index.vue:130` Deleter | DELETE | `joins/${item.id}` FormData `id` (slot `item.actions` not rendered).
- B111 DEAD (UI not rendered) `joins/index.vue:342-343` | POST | `change-user-status/${id}` FormData `status`=`refused`, `notes`; reads `res.data.data.status`; error `err.response.data.message`.
- B112 DEAD (UI not rendered) `joins/index.vue:364-366` | POST | `change-user-status/${id}` JSON `{status:"accepted"}`; reads `res.data.data.status`; error `err.response.data.message` in notify modal.
- Links to `/joins/form`, `/joins/form/{id}`, `/joins/show/{id}` point to routes that do not exist.
- `joins/Form.vue` — NOT ROUTED (router has only `joins` index) -> entire file DEAD. It is a byte-for-byte copy of categories/Form.vue (users form): DEAD calls B113 `joins/Form.vue:207` GET `users/${id}` (reads `full_name`, `email`, `phone`, `country`, `image`??`logo`, `id`); B114 `joins/Form.vue:171-172` POST `users` / `users/${id}`+`_method=PUT` (FormData `image`, `full_name`, `phone`, `phone_code`, `email`, `user_type`="user", `password`); B115 `joins/Form.vue:28` base-phone GET `countries`; B116 `joins/Form.vue:12` base-file POST general/attachments `model`=`users`.

#### members/ (routes /members, /members/form, /members/form/:id — routed, permissions commented, URL-only; "board members" list for a public website (name + job title) — admin/website-CMS copy)

- B117 `members/index.vue:118-123` | axios global | GET | `members`
  - Query: `keyword` (|| ""). No `page` param sent (BUG: pagination shown but page never forwarded — same as admins).
  - Response `res.data.data[]`: rendered columns use Vuetify nested keys `${locale}.name` and `${locale}.job_title` -> each item needs `ar.name`, `en.name`, `ar.job_title`, `en.job_title`; `id`. `res.data.meta` -> pagination.
  - Slots defined but NOT rendered (no matching header) -> DEAD reads: `full_name`, `image`, `email`, `phone_complete_form`, `is_member_active_user`; and DEAD GlobalSwitcher B118 `members/index.vue:50` POST `_method=PATCH` `members/${item.id}/toggle-active-user`.
- B119 `members/index.vue:58` | component-prop Deleter (in rendered `actions` slot) | DELETE | `members/${item.id}`; body FormData `id`; response `res.data.message ?? messages`; error `err.response.data?.message`.
- B120 `members/Form.vue:144` | axios global | GET | `members/${route.params.id}` -> `res.data.data`: `ar.name`, `en.name`, `ar.job_title`, `en.job_title`, `id`. No catch.
- B121 `members/Form.vue:127-128` | axios global | POST | `members` or `members/${route.params.id}` + `_method=PUT`; FormData `ar[name]`, `en[name]`, `ar[job_title]`, `en[job_title]`. Response `res.data.message`; redirect /members. Error `e.response.data.message`.

### C. Per-screen summary

Reachability legend: SIDEBAR = in layouts/default/Sidebar.vue; LINKED = some other in-app link points to it; URL-ONLY = routed in router/index.ts but nothing in the UI navigates to it; UNROUTED = not in router at all (dead file).
Sidebar (layouts/default/Sidebar.vue) only contains: dashboard, wallet/*, products/*, `categories`, orders, notifications. So in this scope only `/categories` is in the sidebar and `/deals` is linked (from notifications + DealsCard). Everything else is URL-ONLY or UNROUTED — and nearly all of it is admin/website-CMS code copy-pasted into the provider portal.

| Screen (file) | Route / name / perm meta | Reachability | Business function | Calls |
|---|---|---|---|---|
| about/content/Form.vue | /about/content-form `content-form` (no perm) | URL-ONLY (breadcrumb in transactions forms wrongly points to it) | Website "About" vision/goals/strategies text CMS | B1, B2 |
| about/hero/Form.vue | /about/hero-form `about-hero-form` | URL-ONLY | Website About hero text | B3, B4 |
| about/values/Form.vue | /about/values-form `values-form` | URL-ONLY | Website About 4 value cards (image+title) | B5, B6, B7 |
| admins/index.vue | /admins `admins` (perm commented) | URL-ONLY (wholesalers/Form cancel link -> /admins) | Provider sub-admin users list, activate, delete | B8, B9, B10 |
| admins/Form.vue | /admins/form `add-admin`, /admins/form/:id `edit-admin` | URL-ONLY | Create/edit sub-admin (name, email, phone, role, password, avatar) | B11–B15 |
| banks/index.vue | /banks `banks` [banks.index] | URL-ONLY | Bank lookup list | B16, B17, (B18 dead) |
| banks/Form.vue | /banks/form(/:id) [banks.store/update] | URL-ONLY | Bank name ar/en/urd | B19, B20 |
| blogs/index.vue | /blogs `blogs` | URL-ONLY | Website blog list | B21, B22, (B23 dead) |
| blogs/Form.vue | /blogs/form(/:id) `blogs-form`/`blogs-edit` | URL-ONLY | Blog create/edit | B24, B25, B26 |
| blogsPage/hero/Form.vue | /blogs/hero-form `blogs-hero-form` | URL-ONLY | Blog page hero text | B27, B28 |
| brands/index.vue | /brands `brands` [brands.index] | URL-ONLY | Brand list w/ categories, toggle active, delete | B29, B30, B31, (B32 dead) |
| brands/Form.vue + steps/CategoryDetails.vue | /brands/form(/:id) [brands.store/update] | URL-ONLY; NOTE brands/index edit pushes `{name:'add-brand', params:{id}}` (route has no :id) so "edit" actually opens the CREATE form | Brand create/edit (names, main+sub categories, image, active) | B33–B38, (B37 dead) |
| brands/Trashes.vue, brands/Show.vue | — | UNROUTED | dead | B39 (dead) |
| cancel-reasons/index.vue | /cancel-reasons [cancel_reasons.index] | URL-ONLY (rating-questions form cancel link) | Cancel reasons list by type (order/story/deal) | B40, B41, B42 |
| cancel-reasons/Form.vue + steps/FacilityDetails.vue | /cancel-reasons/form(/:id) (store/update perms swapped) | URL-ONLY | Cancel reason create/edit | B43, B44 |
| cancel-reasons/Show.vue | — | UNROUTED | dead | — |
| categories/index.vue | /categories `categories` [categories.index] | SIDEBAR + products screens breadcrumb (name 'categories') | Read-only grid of platform categories (image + name) | B45, (B46, B47 dead) |
| categories/Form.vue | /categories/form(/:id) [categories.store/update] | URL-ONLY (no link) | Mislabeled: actually a USERS create/edit form posting to `users` | B48–B51 |
| categories1/* | — | UNROUTED | dead admin main-categories CRUD | B52–B59 (dead) |
| contacts/index.vue | /contacts `contacts` | URL-ONLY | Contact-us messages inbox | B60, (B64–B66 dead modal) |
| contacts/Show.vue (+show/ContactDetails, show/ContactReplies) | /contacts/show/:id `show-contact` | URL-ONLY (from contacts list) | View message & reply thread | B61, B62, (B63 dead) |
| contacts/reasons/index.vue, Form.vue | modal inside contacts/index | effectively DEAD (open button never rendered) | ticket-types CRUD | B64–B66 |
| deals/index.vue | /deals `deals` [deals.index] | LINKED (notifications, DealsCard) | Provider deal (RFQ) list with status/category filters | B67, B68 |
| deals/Show.vue (+show/index, show/Products, show/offers/index) | /deals/:id (`show-deal`, `show-deal-products`, `show-deal-offers`) [deals.show] | LINKED | Deal detail tabs + accept/reject | B69, B70, B71 |
| events/index.vue | /events `events` | URL-ONLY | Website events list | B72, B73 |
| events/Form.vue | /events/form(/:id) `events-form`/`events-edit` | URL-ONLY | Event create/edit with main image, image gallery, videos | B74–B78 |
| events/sections/* | — | UNROUTED/unused | dead | B79, B80 (dead) |
| eventsPage/hero/Form.vue | /events/hero-form `events-hero-form` | URL-ONLY | Events page hero text | B81, B82 |
| facility/index.vue | /facility `facility` [facility-types.index] | URL-ONLY | Facility types lookup list | B83, B84, B85 |
| facility/Form.vue + steps/FacilityDetails.vue | /facility/form(/:id) [facility-types.store/update] | URL-ONLY | Facility type create/edit | B86, B87, B88 |
| facility/Show.vue | — | UNROUTED | dead | — |
| features/index.vue | /features `features` [features.index] | URL-ONLY | Product features lookup list | B89, B90 |
| features/Form.vue | /features/form(/:id) [features.store/update] | URL-ONLY | Feature create/edit | B91, B92 |
| governance/disclosure/Form.vue | /governance/disclosure `governance-disclosure` | URL-ONLY | Website governance disclosure (image + PDF) | B93, B94, B95 |
| governance/regulations/Form.vue | /governance/regulations `governance-regulations` | URL-ONLY | Website policies & regulations (image + PDF + desc) | B96, B97, B98 |
| home/hero/Form.vue | /home/hero-form `hero-form` | URL-ONLY | Website home hero | B99–B101 |
| home/points/Form.vue | /home/points-form `points-form` | URL-ONLY | Website home 3 points | B102–B104 |
| home/un/Form.vue | /home/un-form `un-form` | URL-ONLY | Website UN goals text | B105, B106 |
| joins/index.vue | /joins `joins` | URL-ONLY | Membership join requests list (association-style) | B107, (B108–B112 dead) |
| joins/Form.vue | — | UNROUTED | dead users form copy | B113–B116 (dead) |
| members/index.vue | /members `members` | URL-ONLY | Website board members list | B117, B119, (B118 dead) |
| members/Form.vue | /members/form(/:id) `members-form`/`members-edit` | URL-ONLY | Member create/edit | B120, B121 |
| */Home.vue (19 files) | parent route shells | — | `<router-view/>` only, no logic | — |

### D. Other observations

#### Clients used
- Every call in scope uses the GLOBAL `axios` (imported `import axios from "axios"`) -> baseURL `{host}/api/provider`, Bearer + Accept-language headers from defaults. NO use of `apiV1`, `apiV2`, `fetchData`, or `this.axios` anywhere in this scope.
- Absolute URLs built from `VITE_GENERAL_URL` (= `{host}/api`) — via global components only:
  - `components/inputs/BaseFile.vue:181-187` -> `POST {host}/api/general/attachments` (used by base-file in about/values, admins/Form, blogs/Form, brands/steps, categories/Form, categories1/steps, events/Form, events/sections, facility/steps, governance/*, home/hero, home/points, joins/Form).
  - `components/inputs/BaseFileMulti.vue:188-196` -> `POST {host}/api/general/multi-attachments` (events/Form).
  - `BaseFileMulti.vue:65` Deleter `generalUrl + deleteUrl + '/' + image.id` -> `DELETE {host}/api/general/attachments/{id}` (events/Form, deleteUrl="/general/attachments").
  These go through the global axios instance so the Bearer token IS attached even though the path is outside `/provider`.
- Upload pattern contract (important for .NET): forms never send raw files to their resource endpoints; they first upload to `/api/general/attachments` (FormData `file`, `model`, `attachment_type`) and get back `res.data.data` (opaque value — string token/filename), then send that value as `image` / `main_image` / `file` / `data[i][image]` / `images[i]` / `videos[i]` on the resource POST. Exception: brands/index import (dead) uses `return-file` raw File as `subCategory_file`.

#### HTTP conventions observed in scope
- Create/update: always `POST` with FormData; update adds `_method=PUT` and posts to `{resource}/{id}` (Laravel method spoofing). The .NET backend must honor `_method` in multipart bodies (and on `PATCH` from GlobalSwitcher).
- Translatable fields: nested bracket keys `ar[name]`, `en[name]`, `urd[name]` (Urdu key is `urd`, NOT `ur`); also `ar[title]`, `ar[desc]`, `ar[sub_title]`, `ar[job_title]`. Show endpoints must return the matching nested objects `ar:{...}, en:{...}, urd:{...}`; list endpoints return the localized flat `name`/`title` (per Accept-language) — except blogs/events/members lists, which read `item[locale].title|desc|name|job_title`, so lists there must include the per-locale objects too.
- Arrays: `categories[i][category_id]`, `data[i][...]`, `images[i]`, `videos[i]`, multi-upload `data[i][file]`; ActionMenu/Deleter none.
- Booleans sent as `0/1` (`+bool`) for `is_active`; read back as boolean-ish (v-switch / GlobalSwitcher toggles with `!`).
- GlobalSwitcher with url prop: `POST {url}` FormData `_method=PATCH` ONLY (no value sent; server must toggle). Success toast is a local i18n string; error reads `err.response.data.message ?? err.response.data.messages`.
- Deleter: `axios({method: 'DELETE', url, data: FormData{id}})` -> DELETE with multipart body. Reads `res.data.message ?? res.data.messages`, emits `res.data.data`; error `err.response.data?.message`.
- ActionMenu delete: `axios.delete(`${name}/${item.id}`)` no body; reads `res.data.messages ?? res.data.message`; error `err.response.data.message`.
- Toasts: success `res.data.message`; error `e.response.data.message`. No screen in scope reads `err.response.data.errors` (no per-field 422 mapping). contacts ContactReplies/ContactDetails use `e.message` (axios message) instead.
- Pagination: `res.data.meta` passed to base-pagination (needs `last_page`; `current_page` synced from route); several screens also mutate `meta.total` on delete (brands, cancel-reasons, facility, categories1, contacts/reasons) -> meta must include `total`.
- Error pages: many list/show screens branch on `err.response.status` 404 / 500.
- Dates: contacts screens parse `created_at`/`read_at` with `new Date()` (need ISO-8601); everywhere else `created_at` is displayed raw (server-formatted string). Mixed expectations: contacts list/detail need ISO, contacts replies `created_at` displayed raw.

#### Permissions
- checkPermission(group, action) used: `banks.store` (banks/index), DetailsCard `permissionKey` -> `banks.update/destroy`, `facility-types.store/update/destroy`, `features.update/destroy`; `categories.store` (categories1, dead); Category card `categories.update/destroy`.
- cancel-reasons DetailsCard has NO permission-key -> `checkPermission(undefined, ...)` false for any user with roles (edit/delete/switch hidden/disabled) — only works when `appAuth.getRoles` is null.
- Router meta for cancel-reasons edit/add has store/update swapped (router/index.ts ~L107 & L118).
- Router `permission` meta values in scope: facility-types.*, cancel_reasons.*, features.*, banks.*, categories.*, brands.*, deals.index/show. Others commented out.

#### Realtime / storage
- None in scope (no pusher/echo/socket/firebase, no localStorage/sessionStorage/cookies).

#### i18n
- `useI18n` everywhere; `locale` used to pick `item[locale]` (blogs/events cards via `$i18n.locale`, members headers `${locale}.name`) and for date formatting in contacts. Status/type labels via `STATUS.{status}`, `order_type.{type}`.

#### Admin-portal copy-paste evidence
- about/*, home/*, blogs*, events*, governance/*, members/* = public-website CMS (hero texts, UN goals, board members, governance PDFs) — not provider features.
- admins (sub-admins with `role-names`), banks, features, facility, cancel-reasons, brands = platform lookup management normally owned by super-admin.
- joins = association membership requests (`id_card_number`, `annual_subscription_amount`, `residence_place`) — unrelated domain.
- categories/Form.vue and joins/Form.vue = identical USERS form (posts `users`, redirects `/users` which is not a route).
- brands/Show.vue, cancel-reasons/Show.vue, facility/Show.vue, categories1/Show.vue = identical stubs importing non-existent `./show/Details.vue`, `Owner.vue`, `Subscription.vue` (would break compile if ever imported).
- Breadcrumbs reference `/menu`, `/menu-setup/...`, `/main-categories`, `/settings`, `/users`, `/regulations/disclosure` — none of these are routes here.

#### DEAD / unreachable call list
- B18 banks toggle-active-item (switcher hidden) · B23 blogs toggle-active-item · B32 `import_sub_category` (+ commented `export_sub_category`, `export_sample_sub_category_data` links) · B37 brands getSubCategory · B39 `sub_category/trashed` (+ `sub_category/{id}` delete, `sub_categories` toggle, `categories/{id}/toggle-latest-category`) · B46/B47 categories `change-user-status/{id}` · B52–B59 categories1 (GET/POST/DELETE `categories`, toggle-active-item, toggle-latest-category, `facility-types-without-paginated`) · B63 `close-contact/{id}` · B64–B66 `ticket-types` CRUD (modal never openable) · B73 events toggle-active-item · B79 `delete_blog_section/{id}` · B80 events/sections upload · B90 features toggle-active-item · B108–B112 joins toggle-active-user / toggle-ban-user / DELETE joins/{id} / change-user-status · B113–B116 joins/Form users CRUD · B118 members toggle-active-user · commented base-select `type-names` (categories/Form, joins/Form).

#### Bugs that affect the contract
1. admins/index.vue:129-133 & members/index.vue:119-123 never send `page` -> server always returns page 1 although pagination UI is shown.
2. deals/index.vue:110 `page = route.query.type || +route.query.page || 1`.
3. deals/Show.vue:159 uses `toast` without importing it -> ReferenceError on reject error.
4. deals/Show.vue:166-169 (and DealsCard) accept sends JSON body while reject sends multipart to the SAME endpoint `deals/{id}/update-status` -> backend must accept both content types.
5. brands/CategoryDetails.vue:27 sub-category select URL embeds `category_id=${values.main_category}` -> literal `category_id=null` when unset; backend must treat "null" string gracefully.
6. brands/Form.vue:61 requires `categories[0].parent.id` (non-empty `categories` with non-null `parent`), else edit form crashes.
7. brands/index.vue:66-70 edit navigates to `add-brand` with params -> opens create form (edit unreachable from UI; only via typing /brands/form/:id).
8. blogs: list reads `image.media` (object) but form show reads `image` as URL string — backend shapes for list vs show must differ (or preview breaks).
9. home/points/Form.vue:166,199,232 validators reference `initialValues.preview` (undefined) -> must re-upload all images on every save.
10. about/values/Form.vue:249-252 always appends `data[i][image]` — empty string "" when not re-uploaded (backend must treat "" as "keep existing").
11. governance/*: `file` field prefilled with the existing file URL and re-sent as `file` if not changed (backend must accept an echoed URL or ignore it); GET must return at least one element in `data` (`result.image?.media` without `?.` on result).
12. contacts/reasons/index.vue:128 sends `urd[title]` = English value.
13. contacts/Show.vue:53 sends `keyword` from `route.params.keyword` (always "").
14. categories/index.vue:216 sends leftover `user_type` param on `GET categories`; features/index.vue:117 sends leftover `country_id`.
15. Show/GET calls without `.catch` (about/*, admins/Form, banks/Form, blogs/Form, brands/Form, events/Form, features/Form, governance/*, home/*, members/Form, blogsPage/eventsPage hero) leave the skeleton spinning forever on error.

#### Secrets
- None found in scope.


## II.5 `src/views/company/` part B (notifications … zones)

Scope: `D:\Ewan-Vue-Provider\Ewan-Vue-Provider\src\views\company\{notifications, rating-questions, reports, roles, services, servicesPage, shipping, sizes, sliders, stories (+show, show/ItemsDetails), structure, sub-categories, themes, tickets (+reasons, show), transactions (+charge, withdrawals), un-goals, users (+show), wholesalers (+show), zones}`.
All files were read in full (cat -n). Routing verified against `src/router/index.ts`.

Conventions used below: unless stated otherwise every call uses the GLOBAL `axios` (`import axios from "axios"`) => baseURL `{host}/api/provider`, headers `Authorization: Bearer <token_ewan_provider>`, `Accept-language: en|ar`. **No file in this scope uses `apiV1`, `apiV2`, `@/utils/fetchData`, localStorage, or sets headers manually — except `wholesalers/show/ProviderDetails.vue` (B115) which overrides `Authorization`.** Absolute URLs built from `VITE_GENERAL_URL` occur via `<base-file>` (every image upload -> `{host}/api/general/attachments`) and `wholesalers/Form.vue` (facility types/categories).

Shared component behaviour referenced by many entries (verified by reading the components):
- `<Deleter :url method>` (`components/global/Deleter.vue:104-127`): `axios({method, url, data: FormData{id?, model?}})`; toast `res.data.message ?? res.data.messages`; error modal `err.response.data?.message`. Default method `post`.
- `ActionMenu` (`components/menus/ActionMenu.vue:144-160`, used inside DetailsCard/ServicesCard/ShippingCard/SliderCard/StructureCard/ThemeCard/ZonesCard/Category card with `:name="url"`): `axios.delete(`${name}/${item.id}`)` — no body; toast `res.data.messages ?? res.data.message`; error toast `err.response.data.message`.
- `GlobalSwitcher` (`components/inputs/GlobalSwitcher.vue:70-97`): with `url` prop -> `axios.post(url, FormData{_method: <method prop, default "PATCH">})` (no value sent; server must toggle); without url -> `POST is_active/{id}` with `model`, `is_active` (1/0), `_method=PUT`. Success toast is local i18n; error toast `err.response.data.message ?? .messages`. All uses in this scope pass `url` => PATCH-spoofed toggle.
- `<base-file>` (`components/inputs/BaseFile.vue:161-210`): when not `returnFile`, uploads immediately: `POST {VITE_GENERAL_URL}/general/attachments` (= `{host}/api/general/attachments`) FormData `file`, `model` (= modalName), `attachment_type` (= modalType); `res.data.data` (opaque token/path) becomes the form value later sent as `image`/`image[media]`. Error toast `err.response?.data.message`.
- `<base-select url>` (`components/inputs/BaseSelect.vue:136-183`): `GET url` (global axios; absolute URL wins over baseURL); `res.data.data[]` mapped with label `el[optionLabel] ?? el.name`, value `id`.
- Filter select in `<base-filter :inputs>` (`components/filters/BaseSelect.vue:82-90`): `GET item.url`; options `{...item, name: item.name ?? item.full_name}` plus "All" (`id:""`). BaseFilter pushes the chosen value to the route query plus `page=1&page_num=1`.
- `<base-phone url="countries">` (`components/inputs/BasePhone.vue:113-127`): `GET countries` -> `res.data.data[]` with `phone_code`, `phone_number_limit`, `id`.
- `<base-pagination :item="res.data.meta">`: needs `meta.current_page`, `meta.last_page` (several screens also do `meta.total--`).

### B. API call inventory

(B-numbers are referenced from C and E. "UNROUTED"/"DEAD" calls are included but flagged.)

##### notifications/ (ROUTED: `/notifications` name `notifications` -> index.vue; `/notifications/show/:id` name `notification-show` -> Show.vue; Home.vue NOT routed — plain `<router-view/>`)

- **B1** `notifications/index.vue:219-224` | axios global | GET | `notifications` -> `{host}/api/provider/notifications`
  - Query: `page` = `route.query.page || 1` (string or number). No keyword/filter (base-filter commented out).
  - Response: `res.data.data` -> array `items`; `res.data.meta` -> paginator (passed to `<base-pagination :item>`; expects meta w/ `last_page`, `current_page`).
  - Row fields (template): `item.id`, `item.sender_data?.avatar` (image URL, nullable obj), `item.sender_data?.full_name`, `item.title`, `item.body`, `item.is_readed` (truthy boolean; mapped to status color finished/refused + yes/no), `item.created_at` (displayed raw string — backend-formatted). Also slot templates for `item.start_at`, `item.end_at` (parsed by `new Date()`), `item.amount_value`, `item.amount_type` (`'value'` vs other), `item.currency` exist but have NO matching header -> never rendered (copy-paste leftovers).
  - Error: `errResponse = err.response` (not displayed). No toast.
- **B2** `notifications/index.vue:120` | component-prop `<Deleter>` | DELETE (method="DELETE") | `notifications/${item.id}` -> `{host}/api/provider/notifications/{id}`
  - Deleter sends `axios({method:'DELETE', url, data: FormData{id: item.id}})` (FormData body on DELETE: `id`). No `model` (modalType not passed).
  - Success: toast `res.data.message ?? res.data.messages`; emits remove -> `items.splice(index,1)`. Error: modal shows `err.response.data?.message`.
- **B3** `notifications/Show.vue:104-105` | axios global | GET | `notifications/${route.params.id}` -> `{host}/api/provider/notifications/{id}`
  - Response: `res.data.data` -> `notification`. Template reads: `sender_data?.avatar` (img src), `sender_data?.full_name`, `created_time` (string), `created_at` (string), `title`, `body`, `notify_type` (displayed raw), `notify_id`, `is_readed` (boolean, colors green/red), `read_at` (parsed `new Date(read_at)` -> toLocaleDateString; null => 1970 date or "Invalid Date"). NOTE: Show does not mark as read itself; presumably backend marks read on GET show (FE assumes nothing).
  - Error: swallowed `.catch(()=>{})`. BUG: if request fails, `loading=false` and `notification` is null -> template `notification.sender_data` throws.

##### rating-questions/ (ROUTED: `rating-questions` -> Home.vue; `""` name `rating-questions` perm `review_questions.index` -> index.vue; `form/:id` name `update-rating-question` perm `review_questions.update` -> Form.vue; `form` name `add-rating-question` perm `review_questions.store` -> Form.vue. Show.vue NOT routed and BROKEN: imports `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue` which do not exist in rating-questions/ — dead copy-paste from categories; no API calls.)

- **B4** `rating-questions/index.vue:97-104` | axios global | GET | `review_questions` -> `{host}/api/provider/review_questions`
  - Query: `keyword` (`route.query.keyword || ""`), `type` (`route.query.type || ""`; values `""|provider|website`), `page` (`+route.query.page || 1`). The base-filter writes query keys `keyword` and `type` into the route.
  - Response: `res.data.data[]` mapped `{...item, name: item.title, type: t('rate.'+item.type)}` => needs `item.title` (string, localized) and `item.type` in `provider|website`; `res.data.meta` paginator; on remove FE does `paginator.total--` => meta must include `total`.
  - Passed to `<details-card>`: reads `item.id`, `item.image` (optional), `item.name`, `item.desc`/`item.tag`, `item.parent?.name`, `item.type`, `item.is_active` (v-model of switcher -> boolean/0-1), `item.created_at` (string displayed).
- **B5** `rating-questions/index.vue:14` -> DetailsCard -> ActionMenu (`components/menus/ActionMenu.vue:148-151`) | component-prop `url="review_questions"` | DELETE | `review_questions/${item.id}` -> `{host}/api/provider/review_questions/{id}`. No body. Toast `res.data.messages ?? res.data.message`; error toast `err.response.data.message`.
- **B6** `rating-questions/index.vue:15` -> DetailsCard -> GlobalSwitcher | component-prop `:activate="review_questions/${item.id}/toggle-active-item"` | POST with `_method=PATCH` (GlobalSwitcher default method "PATCH" when url given) | `review_questions/{id}/toggle-active-item`. Body FormData: `_method=PATCH` (+ whatever GlobalSwitcher appends; status flips locally on success).
- **B7** `rating-questions/Form.vue:55-56` | axios global | GET | `review_questions/${route.params.id}`
  - Response: `res.data.data.ar.name`, `.en.name`, `.urd.name` (translation objects keyed by locale `ar`/`en`/`urd`, with property **name**), `.type` (provider|website), `.is_active` (bool/0-1 into v-switch).
  - Error: `errResponse = err.response`; 404 -> NotFound, 500 -> GlobalError. NOTE loading never reset on error (FormSkelton hidden only by error branch).
  - CONTRACT MISMATCH: GET reads `ar.name` but the POST writes `ar[title]` — backend must expose the translatable field under `name` in show response (or both). See B8.
- **B8** `rating-questions/steps/FacilityDetails.vue:123-136` | axios global | POST | create: `review_questions`; edit: `review_questions/${route.params.id}` with `_method=PUT`
  - FormData: `_method`=`PUT` (edit only), `is_active` = `+values.is_active` (1/0), `ar[title]`, `en[title]`, `urd[title]` (strings), `type` (`provider|website`).
  - Success: toast `res.data.message`; redirect `/rating-questions`. Error: toast `e.response.data.message` (no per-field errors).
##### reports/ (ROUTED: `reports` -> Home.vue; `""` name `reports` -> index.vue)

- **B9** `reports/index.vue:121-122` | axios global | GET | `reports` -> `{host}/api/provider/reports`
  - Query: NONE sent. The date picker (`dateFilter`) only pushes `?date=<value>` into the browser route (line 139-141) and re-calls `getStatistics()` — but `date` is NOT passed to the API (bug: filter is a no-op server-side). `base-date` has `:min-date="new Date()"` (only future dates selectable — suspicious).
  - Response: `res.data.data` object. For keys `revenues`, `orders`, `wholesale_users`, `providers`, `stories`, `deals`, `joining_requests`, `contacts` FE reads `value.past_week` and `value.this_week` (numbers) -> StaticsCard (computes count/value/percentage/level client-side).
  - Also `res.data.data.total_sales_count` (array) and `res.data.data.total_sales_values` (array) passed to `<Bar :data>`; Bar maps each element: label = `item.title || item.name || item.time`; value = `parseFloat(item.avg || item.rate_avg || item.values) || 0`. Bar will throw if these keys are missing (`props.data.map`), so backend must return arrays (may be empty). "Total app download times" chart reuses `total_sales_values` (copy-paste). Doughnut given constant "0".
  - "Export" button has no handler (no call).
  - Error: silently stops loader.
  - Looks admin-portal flavoured (wholesale_users, providers, joining_requests, contacts counts).

##### roles/ (ROUTED: `roles` -> Home.vue; `""` name `roles` -> index.vue; `form/:id` name `edit-role` -> Form.vue; `form` name `add-role` -> Form.vue. Permissions meta all commented out. Row.vue is a child component of Form.vue, no calls.)

- **B10** `roles/index.vue:89-90` | axios global | GET | `role` -> `{host}/api/provider/role`
  - Query: NONE (no page param even though base-pagination is shown — pagination links change `?page` but fetchData is only onMounted, no watcher => pagination broken).
  - Response: `res.data.data[]` rows: `item.id`, `item.name` (header key `name`, string localized); `res.data.meta` paginator.
- **B11** `roles/index.vue:38` | component-prop `<Deleter>` | DELETE | `role/${item.id}` -> `{host}/api/provider/role/{id}`; FormData body `id`. Toast `res.data.message ?? res.data.messages`; error modal `err.response.data?.message`.
- **B12** `roles/Form.vue:223` | axios global | GET | `role/${route.params.id}`
  - Response: `res.data.data.ar.name`, `.en.name`, `.permission[]` (array of objects; FE maps `.id`) — NOTE singular key `permission`, `.id`.
  - No catch: on error loading stays true forever.
- **B13** `roles/Form.vue:238-239` | axios global | GET | `permission_not_paginated` -> `{host}/api/provider/permission_not_paginated`
  - Response: `res.data.data` = OBJECT/map `{ [groupName: string]: Array<{id:number, title:string}> }` — iterated `v-for="(value,key) of permissions"`; Row.vue shows `key` as group label and each `item.title` with checkbox value `item.id`.
- **B14** `roles/Form.vue:172-187` | axios global | POST | create `role`; edit `role/${values.id}` + `_method=PUT` (values.id comes from initialValues.id set from GET `result.id`)
  - FormData: `_method` (edit), `ar[name]`, `en[name]`, `permission_ids[${index}]` (indexed array of permission ids, at least 1 required client-side).
  - Success: toast `res.data.message`; redirect `/roles`. Error: toast `e.response.data.message`.
##### services/ + servicesPage/ (ROUTED: `services` -> services/Home.vue; `""` name `services` -> services/index.vue; `hero-form` name `services-hero-form` -> servicesPage/hero/Form.vue; `form/:id` name `services-edit` and `form` name `services-form` -> services/Form.vue. servicesPage/Home.vue NOT routed. All permission meta commented out. Strongly admin-portal flavoured: "goals & services" / "our service hero content" are marketing-website CMS content.)

- **B15** `services/index.vue:106-111` | axios global | GET | `goals-and-service` -> `{host}/api/provider/goals-and-service`
  - Query: `keyword` (`route.query.keyword || ""`). No `page` sent even though base-pagination rendered (pagination effectively broken; watcher refetches without page).
  - Response: `res.data.data[]`, `res.data.meta`. ServicesCard reads `item.id`, `item.image?.media` (image object with `media` full URL), `item.name` (alt), `item[locale]?.title`, `item[locale]?.desc` (locale = `ar`/`en` — i.e. response must include translation objects `ar:{title,desc}`, `en:{title,desc}`). headers array (`${locale}.title`, `background`) is unused (cards, not table).
  - Error: loader stops; `errResponse` is never assigned (NotFound/GlobalError branches dead).
- **B16** `services/index.vue:20` -> ServicesCard -> ActionMenu | component-prop `url="services"` | DELETE | `services/${item.id}` -> `{host}/api/provider/services/{id}`. NOTE: inconsistent — list/CRUD uses `goals-and-service` but delete hits `services/{id}`. `:activate="services/${item.id}/toggle-active-item"` passed but the switcher in ServicesCard is commented out (DEAD).
- **B17** `services/Form.vue:11-13` | component-prop `<base-file modalName="goals" modalType="image">` | POST | BaseFile default `attachment="attachments"` with `baseURL = VITE_GENERAL_URL + "/general"` => **`{host}/api/general/attachments`** (absolute, NOT under /provider; uses global axios so Bearer + Accept-language headers are sent).
  - FormData: `file` (single File), `model`=`goals`, `attachment_type`=`image`.
  - Response: `res.data.data` -> emitted as `image` value (opaque token/id/path string that is later sent back as `image` in B19). Error toast `err.response?.data.message`.
- **B18** `services/Form.vue:164` | axios global | GET | `goals-and-service/${route.params.id}`
  - Response: `res.data.data.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image?.media` (preview URL), `.id`. No catch.
- **B19** `services/Form.vue:132-148` | axios global | POST | create `goals-and-service`; edit `goals-and-service/${route.params.id}` + `_method=PUT`
  - FormData: `_method` (edit), `image` (only if a new upload happened — value is the token from B17 `res.data.data`, not a File), `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`.
  - Success toast `res.data.message`, redirect `/services`. Error toast `e.response.data.message`.
- **B20** `servicesPage/hero/Form.vue:109` | axios global | GET | `our-service-hero-content` -> `{host}/api/provider/our-service-hero-content`
  - Response: `res.data.data` is an ARRAY; FE takes `[0]` and reads `result?.ar.desc`, `result?.en.desc`, `result?.id` (note `result?.ar.desc` throws if result exists without `ar`). No catch.
- **B21** `servicesPage/hero/Form.vue:88-94` | axios global | POST | `our-service-hero-content` (no `_method`; always POST, acts as upsert)
  - FormData: `ar[desc]`, `en[desc]`. Success toast `res.data.message` then re-GET (B20). Error toast `e.response.data.message`.
##### shipping/ (ROUTED: `shipping-companies` -> Home.vue; `""` name `shipping-companies` perm `shipping_companies.index` -> index.vue; `form/:id` name `edit-shipping-company` perm `shipping_companies.update`; `form` name `add-shipping-company` perm `shipping_companies.store` -> Form.vue)

- **B22** `shipping/index.vue:73-78` | axios global | GET | `shipping_companies` -> `{host}/api/provider/shipping_companies`
  - Query: `page` (`route.query.page || 1`). base-filter with empty inputs & keyword=false.
  - Response: `res.data.data[]`, `res.data.meta`. ShippingCard reads `item.id`, `item.name` (localized string), `item.image` (FULL URL STRING, used directly as img src — contrast with Form prefill), `item.is_active` (switcher v-model).
  - Error: `errResponse = err.response` -> 404 NotFound / 500 GlobalError.
- **B23** `shipping/index.vue:20` -> ShippingCard -> ActionMenu | component-prop `url="shipping_companies"` | DELETE `shipping_companies/{id}` — but ShippingCard passes `:remove="false"`, so delete option hidden (effectively unused).
- **B24** `shipping/index.vue:21` -> ShippingCard -> GlobalSwitcher | component-prop `:activate="shipping_companies/${item.id}/toggle-active-item"` | POST + `_method=PATCH` | `shipping_companies/{id}/toggle-active-item`. FormData `_method=PATCH` only. Success toast is local i18n "Edited successfully"; error toast `err.response.data.message ?? .messages`.
- **B25** `shipping/Form.vue:33-36` | component-prop `<base-file modalName="shipping_companies" modalType="image">` | POST | `{host}/api/general/attachments` (VITE_GENERAL_URL + "/general", url `attachments`). FormData `file`, `model=shipping_companies`, `attachment_type=image`. Response `res.data.data` -> becomes `values.image`.
- **B26** `shipping/Form.vue:180` | axios global | GET | `shipping_companies/${route.params.id}`
  - Response: `res.data.data.ar.name`, `.en.name`, `.urd.name`, `.price` (number/string), `.image` (string URL used as preview), `.id`. No catch.
- **B27** `shipping/Form.vue:128-144` | axios global | POST | create `shipping_companies`; edit `shipping_companies/${values.id}` + `_method=PUT`
  - FormData: `_method` (edit), `ar[name]`, `en[name]`, `urd[name]`, `price` (string; client allows empty/`undefined` -> may send literal "undefined" when field never touched on create — validation is `value >= 0` on mixed, undefined fails, so price effectively required), `image[media]` (only if new upload; value = attachments token from B25). NOTE nested key `image[media]` here vs plain `image` in services.
  - Success toast `res.data.message`, redirect `/shipping-companies`. Error toast `e.response.data.message`.

##### sizes/ (ROUTED: `sizes` -> Home.vue; `""` name `sizes` perm `sizes.index` -> index.vue; `form/:id` name `edit-size` perm `sizes.update`; `form` name `add-size` perm `sizes.store` -> Form.vue)

- **B28** `sizes/index.vue:72-77` | axios global | GET | `sizes` -> `{host}/api/provider/sizes`
  - Query: `page` (`route.query.page || 1`).
  - Response: `res.data.data[]`, `res.data.meta`. DetailsCard (permission-key `sizes`, show-acivate false) reads `item.id`, `item.image` (optional URL), `item.name`, `item.desc || item.tag` (tag string displayed), `item.parent?.name`, `item.type`, `item.created_at`. Error -> errResponse 404/500.
- **B29** `sizes/index.vue:21` -> DetailsCard -> ActionMenu | `url="sizes"` | DELETE `sizes/{id}` (shown when `checkPermission('sizes','destroy')`). Switcher hidden (`show-acivate=false`) so `sizes/{id}/toggle-active-item` unused.
- **B30** `sizes/Form.vue:164` | axios global | GET | `sizes/${route.params.id}`
  - Response: `res.data.data.{ar,en,urd}.name`, `.{ar,en,urd}.tag`, `.id`. No catch.
- **B31** `sizes/Form.vue:114-129` | axios global | POST | create `sizes`; edit `sizes/${values.id}` + `_method=PUT`
  - FormData: `_method` (edit), `ar[name]`, `en[name]`, `urd[name]`, `ar[tag]`, `en[tag]`, `urd[tag]`.
  - Success toast `res.data.message`, redirect `/sizes`. Error toast `e.response.data.message`.
##### sliders/ (ROUTED: `sliders` -> Home.vue; `""` name `sliders` perm `sliders.index` -> index.vue; `form/:id` name `edit-sliders` perm `sliders.update`; `form` name `add-sliders` perm `sliders.store` -> Form.vue)

- **B32** `sliders/index.vue:84-89` | axios global | GET | `slider` (SINGULAR) -> `{host}/api/provider/slider`
  - Query: `page`. Response `res.data.data[]`, `res.data.meta`. SliderCard reads `item.id`, `item.name`, `item.image` (full URL string as img src), `item.is_active`, `item.created_at` (string). Error -> errResponse 404/500.
- **B33** `sliders/index.vue:30` -> SliderCard -> ActionMenu | `url="slider"` | DELETE `slider/{id}` (shown when `checkPermission('sliders','destroy')`). NOTE: singular `slider` for list+delete vs plural `sliders` for show/store/update/toggle.
- **B34** `sliders/index.vue:31` -> SliderCard -> GlobalSwitcher | `:activate="sliders/${item.id}/toggle-active-item"` | POST + `_method=PATCH` | `sliders/{id}/toggle-active-item`. Disabled without `sliders.update`.
- **B35** `sliders/Form.vue:30-33` | component-prop `<base-file modalName="sliders" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=sliders`, `attachment_type=image`; `res.data.data` -> `values.sliderImage`.
- **B36** `sliders/Form.vue:187` | axios global | GET | `sliders/${route.params.id}`
  - Response: `res.data.data.{ar,en,urd}.name`, `.type` (`main|banner|middle|divided`), `.image` (URL string preview), `.id`. No catch.
- **B37** `sliders/Form.vue:136-152` | axios global | POST | create `sliders`; edit `sliders/${values.id}` + `_method=PUT`
  - FormData: `_method` (edit), `ar[name]`, `en[name]`, `urd[name]`, `type` (`main|banner|middle|divided`), `image` (only when new upload; attachments token).
  - Success toast `res.data.message`, redirect `/sliders`. Error toast `e.response.data.message`.
  - Breadcrumbs wrongly point to `/themes` (copy-paste).

##### structure/ (ROUTED: `structure` -> Home.vue; `""` name `structure` -> index.vue; `form/:id` name `edit-structure`, `form` name `add-structure` -> Form.vue; permissions commented out. Admin-portal flavoured — organizational structure is website CMS content.)

- **B38** `structure/index.vue:72-78` | axios global | GET | `organizational-structure` -> `{host}/api/provider/organizational-structure`
  - Query: `page`, `keyword` (`|| ""`).
  - Response: `res.data.data[]`, `res.data.meta`. StructureCard reads `item.id`, `item[locale]?.name` (translation objects `ar/en` with `name`), `item?.parent?.[locale]?.name` (parent with translation objects), `item.image?.media` (image object w/ `media` URL). Error -> errResponse 404/500.
- **B39** `structure/index.vue:20` -> StructureCard -> ActionMenu | `url="organizational-structure"` | DELETE `organizational-structure/{id}`. (StructureCard switcher commented out — no toggle.)
- **B40** `structure/Form.vue:12-14` | component-prop `<base-file modalName="org_structures" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=org_structures`, `attachment_type=image`; `res.data.data` -> `values.image`.
- **B41** `structure/Form.vue:27-28` | component-prop `<base-select url="list/organizational_structure">` | GET | `list/organizational_structure` -> `{host}/api/provider/list/organizational_structure` (BaseSelect uses global axios with default baseURL). Response: `res.data.data[]` each `{id, name}` (label = `el.name`; value = `el.id`).
- **B42** `structure/Form.vue:169` | axios global | GET | `organizational-structure/${route.params.id}`
  - Response: `res.data.data.ar?.name`, `.en?.name`, `.parent?.id`, `.image?.media` (preview URL), `.id`. No catch.
- **B43** `structure/Form.vue:135-153` | axios global | POST | create `organizational-structure`; edit `organizational-structure/${route.params.id}` + `_method=PUT`
  - FormData: `_method` (edit), `ar[name]`, `en[name]`, `parent_id` (only if chosen), `image` (only if new upload; attachments token). Image optional (validation commented out).
  - Success toast `res.data.message`, redirect `/structure`. Error toast `e.response.data.message`.
  - NOTE: hyphen `organizational-structure` for CRUD vs underscore `list/organizational_structure` for the dropdown.
##### stories/ (ROUTED: `stories` -> Home.vue; `""` name `stories` perm `stories.index` -> index.vue; `show/:id` name `show-story` perm `stories.show` -> Show.vue. stories/show/{Items,OrderDetails,ProviderDetails}.vue and stories/show/ItemsDetails/{history,modifications,payment,receipt}.vue are NOT imported by any routed screen (only Items.vue imports the ItemsDetails/*) — DEAD copy-paste from a restaurant/POS orders module; they make NO HTTP calls; they read from props only.)

- **B44** `stories/index.vue:338-348` | axios global | GET | `stories` -> `{host}/api/provider/stories`
  - Query (built with `URLSearchParams`, always all 4 keys present, empty-string when unset): `keyword`, `provider_id` (from route query `provider`), `status` (`pending|active|refused|""` — note FE card filter uses `active`, not `accepted`), `page` (`+route.query.page || 1`).
  - Response: `res.data.data[]`, `res.data.meta`; TOP-LEVEL counters (siblings of `data`, not inside it): `res.data.pending_stories`, `res.data.canceled_stories`, `res.data.active_stories` (numbers).
  - Row fields: `item.id`, `item.product?.main_image` (URL), `item.product?.name`, `item.status` (`pending|accepted|refused|...`, rendered via `STATUS.${status}` i18n + `getStatusColor`; accept/refuse buttons only if `pending`), `item.provider?.id` (link to `/provider/show/{id}` — no such route in router; broken link), `item.provider?.full_name`, `item.provider?.facility_type?.name`, `item.product?.main_category?.name`, `item.product?.sub_category?.name`, `item.quantity` (header key `quantity`, raw), `item.price`, `item.price_before_discount`, `item.discount` (percent number). A slot for `item.is_active` exists with GlobalSwitcher -> url `products/${item.id}/toggle-active-product` but there is NO `is_active` header, so it never renders (DEAD).
- **B45** `stories/index.vue:305-311` (filter input) -> BaseFilter -> filters/BaseSelect (`components/filters/BaseSelect.vue:82-85`) | component-prop `url: "providers-without-paginated"` | GET | `providers-without-paginated` -> `{host}/api/provider/providers-without-paginated`. Response `res.data.data[]` each `{id, name ?? full_name}`. Selected id written to route query `provider` (BaseFilter also pushes `page=1`, `page_num=1`).
- **B46** `stories/index.vue:365-372` | axios global | POST | `stories/${id}/update-status` (refuse)
  - FormData: `status=refused`, `notes` (rejection reason, required).
  - Response: `res.data.data.status` (new status written into row); toast `res.data.message || res.data.messages`. Error toast `err.response.data.message`.
- **B47** `stories/index.vue:391-397` | axios global | POST | `stories/${id}/update-status` (accept)
  - JSON body: `{ "status": "accepted" }` (NOTE: JSON here vs FormData for refuse — backend must accept both content types).
  - Response: `res.data.data.status`; toast `res.data.message || res.data.messages`. Error: fail modal shows `err.response.data.message` for 3s.
- **B48** `stories/Show.vue:237-239` | axios global | GET | `stories/${route.params.id}`
  - Response `res.data.data` = story: `id`, `status`, `notes` (shown when status `refused`), `price`, `discount`, `price_before_discount`, `enquiries_count`, `views_count`, `likes_count`, `orders_count`, `product.name`, `product.desc`, `product.features[]` (`id`, `name`, `value`), `product.images[]` (`.media` URL) and `product.main_image` (URL) via ImagesSwiper (`components/ImagesSwiper.vue:29-30`).
  - Error: `error = err.response`; 404 -> NotFound, 500 -> BackError. NOTE: with error, template still evaluates `story.product.name` in breadcrumbs title via `story?.product?.name` (safe) but `base-card1 v-else` branch not rendered — OK.
- **B49** `stories/Show.vue:290-297` | axios global | POST | `stories/${id}/update-status` refuse — FormData `status=refused`, `notes`. Reads `res.data.data.status`; toast `res.data.message || res.data.messages`; error toast `err.response.data.message`.
- **B50** `stories/Show.vue:311-317` | axios global | POST | `stories/${id}/update-status` accept — JSON `{status:"accepted"}`. Reads `res.data.data.status`; error fail-modal `err.response.data.message`.
- (DEAD, props-only) `stories/show/OrderDetails.vue` reads `item.created_at` (Date-parsed), `item.location`, `item.status`, `item.status_trans`; `stories/show/ProviderDetails.vue` reads `provider.full_name`, `provider.country.{image,name,phone_code}`, `provider.phone`, `provider.store`; ItemsDetails/history & modifications read `order.item[]`/`order.modifications[]` with `order_date`, `order_time`, `user.full_name`, `status`; payment reads `order.pay_type[]` (array of `{method: amount}` objects), `order.price_detail.{tax_rate_value,currency,tips_amount}`; receipt reads `order.item[]` (`id,image,name,combo[],sub_modifiers[].item_modifiers[],note,sub_total,item_price,qty,total_price`), `order.open_items[]`, `order.note`, `order.employee.full_name`, `order.price_detail.{total_item_price_after_discount,tax_rate_value,reservation_deposit,surcharge_value,tips_amount,total_price,currency}`; also uses Pinia `usePosStore().getPosStore.currency`. ProviderDetails imports axios/yup/toast but never calls.
##### sub-categories/ (NOT ROUTED — the whole `:id/sub-categories` route block is COMMENTED OUT in `src/router/index.ts:955-990`. Named routes `sub-categories`, `add-sub-category`, `edit-sub-category` referenced by these files (and by `components/cards/Categories/Category.vue:34-36`) do not exist → `router.push({name:'sub-categories'})` would throw. All calls below are therefore UNREACHABLE in the current build, but recorded. Show.vue is BROKEN (imports non-existent `./show/Details.vue`, `./show/Owner.vue`, `./show/Subscription.vue`), no calls. Admin-portal copy (category management).)

- **B51** `sub-categories/index.vue:158-165` | axios global | GET | `categories` -> `{host}/api/provider/categories` (UNROUTED)
  - Query: `category_id` (= route param `id`, parent category), `keyword`, `page`.
  - Response: `res.data.data[]`, `res.data.meta` (`total` decremented on remove). Category card reads `item.id`, `item.image` (URL), `item.name`, `item.facility_type?.name`, `item.parent?.name`, `item.numb_children`, `item.created_at`, `item.is_active`, `item.is_latest`.
- **B52** `sub-categories/index.vue:63` -> Category card -> ActionMenu | `url="categories"` | DELETE `categories/{id}` (UNROUTED).
- **B53** `sub-categories/index.vue:64` -> Category card -> GlobalSwitcher | `:activate="categories/${item.id}/toggle-active-item"` | POST+`_method=PATCH` (UNROUTED).
- **B54** `components/cards/Categories/Category.vue:55-56` (rendered from sub-categories/index.vue) | GlobalSwitcher | POST+`_method=PATCH` | `categories/${item.id}/toggle-latest-category` (UNROUTED).
- **B55** `sub-categories/index.vue:210-214` | axios global | POST | `import_sub_category` (UNROUTED and also unreachable: `openModal` is only set by `exportItme()` which is never called; the import button is commented out)
  - FormData: `subCategory_file` (File from base-file with `return-file=true`, so no attachments upload). Toast `res.data.message`/`e.response.data.message`.
  - DEAD (commented template lines 20-45): `<a href>` links `axios.defaults.baseURL + 'export_sub_category?lang=' + locale` and `... 'export_sample_sub_category_data?lang=' + locale` (note: missing `/` separator).
- **B56** `sub-categories/Form.vue:65` | axios global | GET | `categories/${route.params.sub_id}` (UNROUTED)
  - Response: `res.data.data.{ar,en,urd}.name`, `.parent.id`, `.image` (URL string), `.ordering`, `.is_active`. No catch.
- **B57** `sub-categories/steps/CategoryDetails.vue:28-30` | component-prop `<base-select url="categories-without-paginated">` | GET `categories-without-paginated` -> `res.data.data[]` `{id,name}` (UNROUTED; disabled select).
- **B58** `sub-categories/steps/CategoryDetails.vue:34-37` | component-prop `<base-file modalName="categories" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=categories`, `attachment_type=image` (UNROUTED).
- **B59** `sub-categories/steps/CategoryDetails.vue:134-153` | axios global | POST | create `categories` (+`parent_id` = route param id); edit `categories/${route.params.sub_id}` + `_method=PUT` (UNROUTED)
  - FormData: `_method` (edit), `parent_id` (create only), `is_active` (1/0), `ar[name]`, `en[name]`, `urd[name]`, `image` (only if new upload; attachments token).
  - Success toast `res.data.message`, push named route `sub-categories`. Error toast `e.response.data.message`.
##### themes/ (ROUTED: `themes` -> Home.vue; `""` name `themes` perm `story_themes.index` -> index.vue; `form/:id` name `edit-themes` perm `story_themes.update`; `form` name `add-themes` perm `story_themes.store` -> Form.vue)

- **B60** `themes/index.vue:82-87` | axios global | GET | `story_themes` -> `{host}/api/provider/story_themes`
  - Query: `page`. Response `res.data.data[]`, `res.data.meta`. ThemeCard reads `item.id`, `item.name`, `item.image` (URL string), `item.is_active`, `item.created_at`. Error -> errResponse 404/500.
- **B61** `themes/index.vue:29` -> ThemeCard -> ActionMenu | `url="story_themes"` | DELETE `story_themes/{id}`.
- **B62** `themes/index.vue:30` -> ThemeCard -> GlobalSwitcher | `:activate="story_themes/${item.id}/toggle-active-item"` | POST + `_method=PATCH`.
- **B63** `themes/Form.vue:28-31` | component-prop `<base-file modalName="story_themes" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=story_themes`, `attachment_type=image`; `res.data.data` -> `values.themeImage`.
- **B64** `themes/Form.vue:157` | axios global | GET | `story_themes/${route.params.id}` — reads `res.data.data.{ar,en,urd}.name`, `.image` (URL string preview), `.id`. No catch.
- **B65** `themes/Form.vue:107-122` | axios global | POST | create `story_themes`; edit `story_themes/${values.id}` + `_method=PUT`
  - FormData: `_method` (edit), `ar[name]`, `en[name]`, `urd[name]`, `image` (only if new upload; attachments token).
  - Success toast `res.data.message`, redirect `/themes`. Error toast `e.response.data.message`.

##### tickets/ (ROUTED: `support-tickets` -> Home.vue; `""` name `tickets` perm `tickets.index` -> index.vue; `show/:id` name `show-ticket` perm `tickets.show` -> Show.vue. tickets/reasons/index.vue + Form.vue are NOT routes — modal opened from tickets/index.vue ("ticket types" button). tickets/show/* are children of Show.vue. types.ts = TS type only.)

- **B66** `tickets/index.vue:167-175` | axios global | GET | `tickets` -> `{host}/api/provider/tickets`
  - Query (URLSearchParams): `page` (`+route.query.page || 1`), `keyword` (`|| ""`).
  - Response: `res.data.data[]`, `res.data.meta`. Row fields: `item.id` (link), `item.ticket_number` (shown as `#ticket_number` in the "id" column), `item.user?.image` (URL), `item.user?.full_name`, `item.user?.facility_type?.name`, `item.ticket_type?.title`, `item.status` (`opened` => green "Opened"; anything else => "Closed"), `item.created_at` (parsed by `new Date()` -> must be ISO/parseable datetime; date+time displayed), `item.unread_messages` (number badge).
  - After success calls `setConnection()` (socket.io subscribe, see D).
- **B67** `tickets/reasons/index.vue:97-104` | axios global | GET | `ticket-types` -> `{host}/api/provider/ticket-types`
  - Query: `page` = `+route.query.page_num || 1` (base-pagination `:page_num="true"` uses `page_num` query key).
  - Response: `res.data.data[]` rows `item.id`, `item.title` (header), `item.send_type` (slot exists, no header -> unused), and for edit `item.en.title`, `item.ar.title`, `item.urd.title` (LIST must include translation objects); `res.data.meta`.
  - BUG: `dataFilterd` referenced at line 94 but never declared -> throws ReferenceError only when `route.query.keyword|order_type|status` is set (e.g., opening the modal while tickets list is keyword-filtered) — fetch then never fires.
- **B68** `tickets/reasons/index.vue:33-34` -> ActionMenu | `name="ticket-types"` | DELETE `ticket-types/{id}`. Toast `res.data.messages ?? res.data.message`.
- **B69** `tickets/reasons/index.vue:117-131` | axios global | POST | create `ticket-types`; edit `ticket-types/${values.value.id}` + `_method=PUT`
  - FormData: `_method` (edit), `type=about` (hard-coded constant — copy-paste leftover), `ar[title]`, `en[title]`, `urd[title]` (BUG: sends `nameEn` value for urd, the Urdu input is ignored).
  - Success toast `res.data.message`, refetch list. Error toast `e.response.data.message`.
- **B70** `tickets/Show.vue:36-41` | axios global | GET | `tickets/${route.params.id}`
  - Query: `keyword` = `route.params.keyword || ""` (route has no such param -> always `keyword=`).
  - Response `res.data.data` (TicketType): `id`, `ticket_number`, `status` (`opened|closed`), `phone`, `created_at` (Date-parseable), `content`, `ticket_type?.title`, `user.{id, full_name, email?, image, phone_code, phone}`, `replies[]` each `{id, content, created_at (displayed raw string), sender:{id, image, full_name}}`. Sender vs user distinction by `message.sender.id !== ticket.user.id`.
  - Error: swallowed.
- **B71** `tickets/show/TicketDetails.vue:119-120` | axios global | **GET** | `close-ticket/${props.ticket.id}` -> `{host}/api/provider/close-ticket/{id}` (state-changing GET)
  - Response: `res.data.data.status` (new status), toast `res.data.message`. Error toast `e.message` (axios error message, NOT server message).
- **B72** `tickets/show/TicketReplies.vue:148-154` | axios global | POST | `tickets/${route.params.id}/reply`
  - FormData: `reply` (string).
  - Response: `res.data.data` = the new reply object pushed into list — must have `id`, `content`, `created_at`, `sender:{id,image,full_name}`. Error toast `e.message`.
##### transactions/ (ROUTED under `wallet` -> transactions/Home.vue: `transactions` name `transactions` -> index.vue; `charge-form` name `charge-form` -> charge/Form.vue; `withdrawals-form` name `withdrawals-form` -> withdrawals/Form.vue; permission meta commented out. transactions/Form.vue is NOT routed — it is a verbatim copy of users/Form.vue (title "Users", posts to `users`).)

- **B73** `transactions/index.vue:316-327` | axios global | GET | `all_transations` (sic — misspelled, must be kept) -> `{host}/api/provider/all_transations`
  - Query (URLSearchParams; all always present): `user_type` (= `route.query.type || ""`; filter UI is commented out so always empty), `keyword` (`""`), `page`.
  - Response: `res.data.data[]`, `res.data.meta`. Rendered columns (header keys): `object.key_data.full_name` (+ `object.key_data.avatar` image) — NOTE: `item.object.key_data` accessed WITHOUT optional chaining → every row MUST have `object.key_data` or the table crashes; `object.key_data.phone`; `type` (raw string); `amount`; `balance_before`; `balance_after`; `currency`; `create_at` (sic, NOT `created_at`); `create_time`. Other slots (`company.name`, `email`, `is_admin_active_user`, `is_ban`, `action` w/ `status`, `account_verification`, `actions`) have no header → not rendered (copy-paste from admin users list).
  - DEAD (slot without header): GlobalSwitcher `Transactions/${item.id}/toggle-active-user`, `Transactions/${item.id}/toggle-ban-user`; Deleter DELETE `Transactions/${item.id}`; links `/Transactions/show/{id}`, `/Transactions/form/{id}`.
- **B74** `transactions/index.vue:340-348` | axios global | POST | `change-user-status/${id}` — DEAD/unreachable (only from `action` slot which has no header). FormData `status=refused`, `notes`. Reads `res.data.data.status`.
- **B75** `transactions/index.vue:366-372` | axios global | POST | `change-user-status/${id}` — DEAD/unreachable. JSON `{status:"accepted"}`. Reads `res.data.data.status`; error `err.response.data.message`.
- **B76** `transactions/charge/Form.vue:87-96` | axios global | POST | `charge` -> `{host}/api/provider/charge`
  - FormData: `amount` (string from number input), `transaction_id` (string).
  - Success toast `res.data.message`, form reset (no redirect). Error toast `e.response.data.message`.
  - DEAD (commented lines 110-127): `GET charge` reading `result[0..2].{ar,en}.desc` (copy of an "about/vision" form).
- **B77** `transactions/withdrawals/Form.vue:117-130` | axios global | POST | `withdrawals` -> `{host}/api/provider/withdrawals`
  - FormData: `amount`, `bank_name`, `city`, `branch`, `account_number` (string from number input — leading zeros lost by `type=number`), `iban`.
  - Success toast `res.data.message`, form reset. Error toast `e.response.data.message`.
  - DEAD (commented lines 144-161): `GET Withdrawals`.
- **B78** `transactions/Form.vue:28-30` (UNROUTED) | component-prop `<base-phone url="countries">` | GET `countries` -> `{host}/api/provider/countries`; reads `res.data.data[]` each `{id, phone_code, phone_number_limit}`.
- **B79** `transactions/Form.vue:12-14` (UNROUTED) | component-prop `<base-file modalName="users" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=users`, `attachment_type=image`.
- **B80** `transactions/Form.vue:207` (UNROUTED) | axios global | GET | `users/${route.params.id}` — reads `full_name`, `email`, `phone`, `country` (object w/ `phone_code`, `phone_number_limit`), `image ?? logo`, `id`.
- **B81** `transactions/Form.vue:152-172` (UNROUTED) | axios global | POST | `users` / `users/${values.id}` + `_method=PUT` — FormData `image` (attachments token, optional), `full_name`, `phone`, `phone_code` (= `values.phoneCode.phone_code`), `email`, `user_type=user`, `password` (optional). Same as users/Form (B88).
##### un-goals/ (ROUTED: `un-goals` -> Home.vue; `""` name `un-goals` -> index.vue; `form/:id` name `un-goals-edit`, `form` name `un-goals-form` -> Form.vue; permissions commented out. Admin/marketing CMS content ("United Nations goals").)

- **B82** `un-goals/index.vue:116-122` | axios global | GET | `united-nations-goals` -> `{host}/api/provider/united-nations-goals`
  - Query: `keyword` (`|| ""`), `page` (`route.query.page || 1`).
  - Response: `res.data.data[]`, `res.data.meta`. Rows: `item.id`, `item[locale].title` & `item[locale].desc` (translation objects `ar`/`en` — header key is `${locale}.title`; the custom slot is `item.en.title` so it only applies in English; in Arabic the raw `ar.title` text is shown), `item.image?.media` (URL), `item.background` (CSS color string, e.g. `#RRGGBB`, used as backgroundColor).
- **B83** `un-goals/index.vue:50-51` | component-prop `<Deleter method="DELETE">` | DELETE | `united-nations-goals/${item.id}`; FormData body `id`. Toast `res.data.message ?? res.data.messages`.
- **B84** `un-goals/Form.vue:11-13` | component-prop `<base-file modalName="goals" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=goals`, `attachment_type=image`.
- **B85** `un-goals/Form.vue:171` | axios global | GET | `united-nations-goals/${route.params.id}` — reads `res.data.data.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.image?.media`, `.background`, `.id`. No catch.
- **B86** `un-goals/Form.vue:138-155` | axios global | POST | create `united-nations-goals`; edit `united-nations-goals/${route.params.id}` + `_method=PUT`
  - FormData: `_method` (edit), `image` (attachments token, only if new upload), `ar[title]`, `en[title]`, `background` (color string from base-input-color), `ar[desc]`, `en[desc]`.
  - Success toast `res.data.message`, redirect `/un-goals`. Error toast `e.response.data.message`.
##### users/ (ROUTED: `users` -> Home.vue; `""` name `users` -> index.vue; `show/:id` name `show-user` -> Show.vue; `form/:id` name `edit-user`, `form` name `add-user` -> Form.vue; permission meta commented out. users/Form.vue is byte-identical to transactions/Form.vue (verified with `diff`). Admin-portal flavoured: managing platform end-users (ban/activate/accept-reject) from a provider portal.)

- **B87** `users/index.vue:266-276` | axios global | GET | `users` -> `{host}/api/provider/users`
  - Query (URLSearchParams, always present): `user_type` (= `route.query.type || ""`, filter options `user|trader|admin`), `keyword`, `page`.
  - Response: `res.data.data[]`, `res.data.meta`. Rendered columns: `item.full_name` (+ `item.image` URL), `item.email`, `item.phone_code` + `item.phone` (shown `+{phone_code}{phone}`), `item.is_admin_active_user` (switcher bool), `item.is_ban` (switcher bool), actions (`item.id`). Slots without header (not rendered): `company.name`, `action` (`status`), `account_verification`.
- **B88** `users/index.vue:58-59` | component-prop GlobalSwitcher | POST + `_method=PATCH` | `users/${item.id}/toggle-active-user`. FormData `_method=PATCH` only (toggled value inferred server-side). Toast local "Edited successfully"; error `err.response.data.message ?? .messages`.
- **B89** `users/index.vue:63` | component-prop GlobalSwitcher | POST + `_method=PATCH` | `users/${item.id}/toggle-ban-user`.
- **B90** `users/index.vue:127` | component-prop `<Deleter method="DELETE">` | DELETE | `users/${item.id}`; FormData `id`.
- **B91** `users/index.vue:290-298` / `:316-322` | axios global | POST | `change-user-status/${id}` — UNREACHABLE from list (slot `action` has no header). Refuse: FormData `status=refused`,`notes`; accept: JSON `{status:"accepted"}`. Reads `res.data.data.status`.
- **B92** `users/Show.vue:80-81` | axios global | GET | `users/${route.params.id}`
  - Response `res.data.data` (user): `id`, `full_name`, `status` (accept/reject buttons if `pending`), `company` (optional; `company.lat`, `company.lng` -> Map), via UserDetails: `phone_complete_form` (string, shown with "+"), `email`, `country.name` (NON-optional access `user?.country.name` → `country` must not be null), `created_at` (Date-parseable), `is_admin_active_user`, `is_ban`.
  - Error: `errResponse = err.response` -> 404/500 components.
- **B93** `users/Show.vue:118-126` | axios global | POST | `change-user-status/${user.value.id}` (refuse) — FormData `status=refused`, `notes`. Response `res.data.data` REPLACES the whole `user` object (so must return the full user resource as in B92). Error toast `err.response.data.message`.
- **B94** `users/Show.vue:138-145` | axios global | POST | `change-user-status/${user.value.id}` (accept) — JSON `{status:"accepted"}`. Response `res.data.data` = full user; toast `res.data.message`. BUG: catch writes `failmodal`/`failmessage` which are not declared in this file -> ReferenceError on error.
- **B95** `users/show/UserDetails.vue:90-91` | GlobalSwitcher | POST + `_method=PATCH` | `users/${user.id}/toggle-active-user` (same as B88).
- **B96** `users/show/UserDetails.vue:99-100` | GlobalSwitcher | POST + `_method=PATCH` | `users/${user.id}/toggle-ban-user` (same as B89).
- **B97** `users/Form.vue:28-30` | component-prop `<base-phone url="countries">` | GET `countries` -> `{host}/api/provider/countries` (BasePhone `components/inputs/BasePhone.vue:114-119`). Response `res.data.data[]` each `{id, phone_code, phone_number_limit}` (limit used for exact length validation). First country auto-selected on create.
- **B98** `users/Form.vue:12-14` | component-prop `<base-file modalName="users" modalType="image">` | POST `{host}/api/general/attachments`; FormData `file`, `model=users`, `attachment_type=image`; `res.data.data` -> `initialValues.image`.
- **B99** `users/Form.vue:207` | axios global | GET | `users/${route.params.id}` — reads `res.data.data.full_name`, `.email`, `.phone`, `.country` (object used as selected phone code: needs `phone_code`, `phone_number_limit`), `.image ?? .logo` (preview URL), `.id`. No catch.
- **B100** `users/Form.vue:152-172` | axios global | POST | create `users`; edit `users/${values.id}` + `_method=PUT`
  - FormData: `_method` (edit), `image` (attachments token; only if uploaded — but image is REQUIRED by validation on create), `full_name`, `phone`, `phone_code` (from selected country `.phone_code`), `email`, `user_type` = constant `user`, `password` (only if provided; required on create; `cPassword` client-only).
  - Success toast `res.data.message`, redirect `/users`. Error toast `e.response.data.message`.
##### wholesalers/ (ROUTED: `wholesalers` -> Home.vue; `""` name `wholesalers` perm `providers.index` -> index.vue; `requests` name `wholesalers-requests` perm `providers.index` -> requests.vue; `show/:id` name `show-wholesaler` perm `providers.show` -> Show.vue; `form/:id` name `edit-wholesaler` perm `providers.update`, `form` name `add-wholesaler` perm `providers.store` -> Form.vue. show/ProviderDetails.vue + show/SellerDetails.vue are children of Show.vue. Strongly admin-portal flavoured: managing/approving other providers (wholesalers) and joining requests.)

- **B101** `wholesalers/index.vue:236-246` | axios global | GET | `providers` -> `{host}/api/provider/providers`
  - Query (URLSearchParams, always present): `status` (= `route.query.order_status || ""` — no UI sets it, so always empty), `keyword`, `page`.
  - Response: `res.data.data[]`, `res.data.meta`. Columns: `item.full_name` (+`item.image` URL), `item.company?.name`, `item.phone_code`+`item.phone`, `item.account_verification` (truthy -> completed/unCompleted), `item.is_admin_active_user` (switcher), `item.status` (`pending` -> accept/refuse buttons; else `STATUS.${status}` label), `item.id`.
- **B102** `wholesalers/index.vue:51-52` | GlobalSwitcher | POST + `_method=PATCH` | `providers/${item.id}/toggle-active-user`.
- **B103** `wholesalers/index.vue:116` | `<Deleter method="DELETE">` | DELETE | `providers/${item.id}`; FormData `id`. BUG: `@remove="items.splice(index,1)"` but slot only destructures `{ item }` -> `index` undefined -> removes the FIRST row locally (server delete is correct).
- **B104** `wholesalers/index.vue:260-268` | axios global | POST | `change-provider-status/${id}` (refuse) — FormData `status=refused`, `notes`. Reads `res.data.data.status`. Error toast `err.response.data.message`. No success toast.
- **B105** `wholesalers/index.vue:286-292` | axios global | POST | `change-provider-status/${id}` (accept) — JSON `{status:"accepted"}`. Reads `res.data.data.status`. Error fail-modal `err.response.data.message`.
- **B106** `wholesalers/requests.vue:233-243` | axios global | GET | `providers` with `status=pending` (hard-coded; `"pending" || ""`), `keyword`, `page`. Same row contract as B101; phone shown as `phone_code + ' ' + phone`.
- **B107** `wholesalers/requests.vue:49-50` | GlobalSwitcher POST+PATCH `providers/${item.id}/toggle-active-user`.
- **B108** `wholesalers/requests.vue:114` | Deleter DELETE `providers/${item.id}` (same `index` bug).
- **B109** `wholesalers/requests.vue:286-294` | axios global | POST | `change-provider-status/${id}` refuse — FormData `status`,`notes`; reads `res.data.data.status`.
- **B110** `wholesalers/requests.vue:312-318` | axios global | POST | `change-provider-status/${id}` accept — JSON `{status:"accepted"}`; reads `res.data.data.status`. (Row stays in "requests" list with new status; no refetch.)
- **B111** `wholesalers/Show.vue:81-82` | axios global | GET | `providers/${route.params.id}`
  - Response `res.data.data` (provider): `id`, `full_name`, `status`, `notes` (shown when `refused`), `created_at` (Date-parseable), `account_verification`, `is_admin_active_user`, `categories[]` (`id`, `name`), `phone_complete_form`, `commercial_registration_number`, `commercial_registration_date` (displayed raw), `company` (optional) with `lat`, `lng`, `email`, `whats`.
  - Error -> 404/500 components.
- **B112** `wholesalers/Show.vue:119-127` | axios global | POST | `change-provider-status/${provider.value.id}` refuse — FormData `status=refused`, `notes`; `res.data.data` REPLACES whole provider object (must be full resource as B111).
- **B113** `wholesalers/Show.vue:139-145` | axios global | POST | `change-provider-status/${provider.value.id}` accept — JSON `{status:"accepted"}`; `res.data.data` replaces provider; toast `res.data.message`. BUG: catch uses undeclared `failmodal`/`failmessage` -> ReferenceError.
- **B114** `wholesalers/show/SellerDetails.vue:70-71` | GlobalSwitcher POST+PATCH `providers/${item.id}/toggle-active-user`.
- **B115** `wholesalers/show/ProviderDetails.vue:116-130` | axios global | GET (fires onMounted on every Show page view) | URL written as relative `api.wathq.sa/v1/exp/search/commercialregistrations?crEntityNumber=${number}` — has no scheme, so axios resolves it against baseURL => actually requests **`{host}/api/provider/api.wathq.sa/v1/exp/search/commercialregistrations?crEntityNumber={commercial_registration_number}`** on OUR backend, with custom headers `apiKey: <REDACTED 32-char key>` and `Authorization: <REDACTED 16-char value>` that REPLACE the Bearer token for this request. Result is ignored (no then/catch); a 401/403/402 response would still go through the global interceptor (401 -> logout!). The .NET backend should either 404 quietly or not exist; it MUST NOT return 401 for this path (risk of forced logout). Hard-coded third-party (Wathq) secrets in source.
- **B116** `wholesalers/Form.vue:12-14` | base-file `modalName="users" modalType="image"` | POST `{host}/api/general/attachments`; FormData `file`, `model=users`, `attachment_type=image`.
- **B117** `wholesalers/Form.vue:29-31` | base-select `:url="GENERAL_URL + '/general/facility-types?type=provider'"` | GET absolute **`{host}/api/general/facility-types?type=provider`** (VITE_GENERAL_URL; global axios so auth headers are sent). Response `res.data.data[]` `{id, name}`.
- **B118** `wholesalers/Form.vue:32-35` | base-select multiple `:url="GENERAL_URL + /general/facility-type-categories/${values.facility_type_id}"` | GET absolute **`{host}/api/general/facility-type-categories/{facility_type_id}`** (fires on mount with `null` -> `/facility-type-categories/null`, and again whenever facility type changes). Response `res.data.data[]` `{id, name}`; selected values are the option OBJECTS.
- **B119** `wholesalers/Form.vue:37-39` | base-phone `url="countries"` | GET `countries` -> `res.data.data[]` `{id, phone_code, phone_number_limit}`.
- **B120** `wholesalers/Form.vue:62-64` -> `components/Map1.vue:69-72` | browser `fetch` | GET `https://maps.googleapis.com/maps/api/geocode/json?latlng=..&key=<REDACTED Google API key hard-coded in Map1.vue:69>` (third-party, not backend).
- **B121** `wholesalers/Form.vue:310` | axios global | GET | `providers/${route.params.id}`
  - Reads: `full_name`, `company?.name`, `company?.email`, `company?.whats`, `company?.lat`, `company?.lng`, `company?.company_phone`, `company?.location`, `phone`, `company?.facility_type.id` (non-optional on facility_type → must exist when company exists), `categories[].id`, `commercial_registration_number`, `commercial_registration_date`, `image` (preview URL), `country` (object: `phone_code`, `phone_number_limit`), `id`. No catch.
- **B122** `wholesalers/Form.vue:236-275` | axios global | POST | create `providers`; edit `providers/${values.id}` + `_method=PUT`
  - FormData: `_method` (edit), `image` (attachments token; only if newly uploaded), `facility_type_id`, `categories[${i}][category_id]` (indexed array of objects; uses `item.id` — on edit, if categories untouched BaseSelect has replaced ids with option objects after fetch, so `item.id` works; if fetch hadn't completed, `item` is a number and `item.id` = undefined → sends "undefined"), `lat`, `lng`, `location` (address string, if set), `phone`, `phone_code` (from country `.phone_code`), `full_name` (applicant), `name` (facility name), `email` (facility email), `commercial_registration_date` (string from base-date — format per BaseDate component), `commercial_registration_number`, `company_phone` (optional), `whats` (optional), `password` (create-required; optional on edit).
  - Success toast `res.data.message`, redirect `/wholesalers`. Error toast `e.response.data.message`. Cancel link goes to `/admins` (copy-paste).
##### zones/ (ROUTED: `zones` -> Home.vue (passes `storeData` prop, never supplied); `""` name `zones-page` perm `zones.index` -> index.vue; `form/:id` name `zones-edit` perm `zones.update`; `form` name `zones-form` perm `zones.store` -> Form.vue. zones/Trashes.vue NOT routed and BROKEN: imports `@/components/cards/delivery-areas/DeliveryAreasCard.vue`, which does not exist in the repo (copy-paste from a POS "store-setup/delivery-areas" module).)

- **B123** `zones/index.vue:93-100` | axios global | GET | `zones` -> `{host}/api/provider/zones`
  - Query: `city_id` (`|| ""`), `district_id` (`|| ""`), `page` (`+page || 1`).
  - Response: `res.data.data[]`, `res.data.meta` (`total` decremented on remove). ZonesCard reads `item.id`, `item.is_active` (bool; also picks card image), `item.name` (localized), `item.city?.name`, `item.district?.name`, `item.postal_code`.
- **B124** `zones/index.vue:62-71` filter -> filters/BaseSelect | `url: "cities-without-paginated"` | GET `cities-without-paginated` -> `res.data.data[]` `{id, name ?? full_name}`; writes query `city_id`.
- **B125** `zones/index.vue:72-80` filter -> filters/BaseSelect | `url: "districts-without-paginated"` | GET `districts-without-paginated` (NO city filter on the list page) -> `res.data.data[]` `{id, name}`; writes query `district_id`.
- **B126** `zones/index.vue:13` -> ZonesCard -> ActionMenu | `url="zones"` | DELETE `zones/{id}`.
- **B127** `zones/index.vue:13` -> `components/cards/zones/ZonesCard.vue:13-14` GlobalSwitcher | POST + `_method=PATCH` | **`features/${item.id}/toggle-active-item`** — BUG/contract quirk: zone activation toggle hits the FEATURES endpoint with the zone id (copy-paste). Backend parity requires preserving this (or it silently toggles a feature with the same id).
- **B128** `zones/Form.vue:38-39` | base-select `url="cities-without-paginated"` | GET -> `res.data.data[]` `{id, name}`.
- **B129** `zones/Form.vue:40-42` | base-select `:url="districts-without-paginated?city_id=${values.city}"` | GET `districts-without-paginated?city_id={cityId|null}` (re-fetches whenever city changes; initially `city_id=null`). Response `res.data.data[]` `{id, name}`.
- **B130** `zones/Form.vue:236` | axios global | GET | `zones/${route.params.id}`
  - Response `res.data.data`: `is_active`, `ar.name`, `en.name`, `urd.name`, `city.id` (non-null required), `district.id` (non-null required), `location` (address string), `lat`, `lng` (string or number — FE does `+result.lat`), `area.coordinates[0]` = GeoJSON Polygon ring: array of `[lng, lat]` pairs (FE maps `coord[1]`->lat, `coord[0]`->lng). NOTE: `postal_code` is NOT read back on edit (postalCode required → user must retype). No catch (loader stuck on error).
- **B131** `zones/Form.vue:173-200` | axios global | POST | create `zones`; edit `zones/${route.params.id}` + `_method=PUT`
  - FormData: `_method` (edit), `lng`, `lat` (map marker), `location` (desc/address), `ar[name]`, `en[name]`, `urd[name]`, `postal_code`, `city_id`, `district_id`, `is_active` (1/0), polygon as `area[${i}][lat]`, `area[${i}][lng]` for each vertex PLUS a closing vertex `area[${n}][lat|lng]` = first vertex (ring explicitly closed by FE).
  - Success toast `res.data.message`, redirect `/zones`. Error toast `e.response.data.message`.
- **B132** `zones/Trashes.vue:93-100` (UNROUTED, broken import) | axios global | GET | `delivery_area/trashed` with `page`, `keyword`. Reads `res.data.data[]`, `res.data.meta`; card `url="delivery_area"` (would DELETE/restore `delivery_area/{id}` inside the missing card).

### C. Per-screen summary

| Screen (file) | Route / reachability | Business function | Calls |
|---|---|---|---|
| notifications/index.vue | `/notifications` | Paginated list of the provider's notifications; delete | B1, B2 |
| notifications/Show.vue | `/notifications/show/:id` | Single notification detail | B3 |
| rating-questions/index.vue | `/rating-questions` (perm review_questions.index) | List/filter (keyword, type provider/website) rating questions; delete; toggle active | B4, B5, B6 |
| rating-questions/Form.vue + steps/FacilityDetails.vue | `/rating-questions/form[/:id]` | Create/edit rating question (ar/en/urd title, type, active) | B7, B8 |
| rating-questions/Show.vue | NOT routed, broken imports | dead copy | — |
| reports/index.vue | `/reports` | Weekly KPI cards + bar charts | B9 |
| roles/index.vue | `/roles` | List roles; delete | B10, B11 |
| roles/Form.vue (+Row.vue) | `/roles/form[/:id]` | Create/edit role with grouped permission checkboxes | B12, B13, B14 |
| services/index.vue | `/services` | "Goals & services" CMS cards; delete | B15, B16 |
| services/Form.vue | `/services/form[/:id]` | Create/edit goal/service (image, ar/en title+desc) | B17, B18, B19 |
| servicesPage/hero/Form.vue | `/services/hero-form` | Edit "our services" hero text (ar/en desc) | B20, B21 |
| shipping/index.vue | `/shipping-companies` | Shipping companies cards; toggle active | B22, B23, B24 |
| shipping/Form.vue | `/shipping-companies/form[/:id]` | Create/edit shipping company (ar/en/urd name, price, logo) | B25, B26, B27 |
| sizes/index.vue | `/sizes` | Sizes cards; delete | B28, B29 |
| sizes/Form.vue | `/sizes/form[/:id]` | Create/edit size (ar/en/urd name + tag) | B30, B31 |
| sliders/index.vue | `/sliders` | Slider cards; delete; toggle | B32, B33, B34 |
| sliders/Form.vue | `/sliders/form[/:id]` | Create/edit slider (names, type main/banner/middle/divided, image) | B35, B36, B37 |
| stories/index.vue | `/stories` | Traders' stories list with status counters, provider filter, accept/refuse | B44, B45, B46, B47 |
| stories/Show.vue | `/stories/show/:id` | Story detail + statistics; accept/refuse | B48, B49, B50 |
| stories/show/** | NOT used anywhere | dead POS-order components (props only) | — |
| structure/index.vue | `/structure` | Organizational-structure cards; delete | B38, B39 |
| structure/Form.vue | `/structure/form[/:id]` | Create/edit org-structure node (ar/en name, parent, image) | B40, B41, B42, B43 |
| sub-categories/* | NOT routed (router block commented out) | sub-category CRUD + import | B51–B59 |
| themes/index.vue | `/themes` | Story themes cards; delete; toggle | B60, B61, B62 |
| themes/Form.vue | `/themes/form[/:id]` | Create/edit story theme (names, image) | B63, B64, B65 |
| tickets/index.vue (+reasons modal) | `/support-tickets` | Support tickets list (+socket); ticket types CRUD modal | B66, B67, B68, B69 |
| tickets/Show.vue (+show/TicketDetails, TicketReplies) | `/support-tickets/show/:id` | Ticket detail, close ticket, post reply, live updates via socket | B70, B71, B72 |
| transactions/index.vue | `/wallet/transactions` | Wallet transactions ledger | B73 (B74, B75 dead) |
| transactions/charge/Form.vue | `/wallet/charge-form` | Submit wallet charge (amount, transaction_id) | B76 |
| transactions/withdrawals/Form.vue | `/wallet/withdrawals-form` | Submit withdrawal request (bank details) | B77 |
| transactions/Form.vue | NOT routed (dup of users/Form.vue) | — | B78–B81 |
| un-goals/index.vue | `/un-goals` | UN goals table; delete | B82, B83 |
| un-goals/Form.vue | `/un-goals/form[/:id]` | Create/edit UN goal (image, ar/en title+desc, background color) | B84, B85, B86 |
| users/index.vue | `/users` | End-user list; activate/ban toggles; delete | B87–B91 |
| users/Show.vue (+show/UserDetails) | `/users/show/:id` | User detail; accept/refuse pending; toggles | B92–B96 |
| users/Form.vue | `/users/form[/:id]` | Create/edit user (image, name, email, phone, password) | B97–B100 |
| wholesalers/index.vue | `/wholesalers` | Providers (wholesalers) list; activate; accept/refuse; delete | B101–B105 |
| wholesalers/requests.vue | `/wholesalers/requests` | Pending provider joining requests | B106–B110 |
| wholesalers/Show.vue (+show/ProviderDetails, SellerDetails) | `/wholesalers/show/:id` | Provider detail, accept/refuse, activate, (bogus Wathq CR check) | B111–B115 |
| wholesalers/Form.vue | `/wholesalers/form[/:id]` | Create/edit provider (facility, categories, CR, location, password) | B116–B122 |
| zones/index.vue | `/zones` | Zones cards with city/district filter; delete; toggle (wrong URL) | B123–B127 |
| zones/Form.vue | `/zones/form[/:id]` | Create/edit zone polygon (names, postal code, city, district, polygon, marker) | B128–B131 |
| zones/Trashes.vue | NOT routed, broken import | delivery-area trash (dead) | B132 |
| */Home.vue (19 files), tickets/types.ts, roles/Row.vue | wrappers / types / child | no calls | — |

### D. Other observations

**Realtime (socket.io-client)** — `tickets/index.vue:105-199` and `tickets/Show.vue:16,50-66` create a socket with `io(import.meta.env.VITE_BASE_SOCKET_URL, {transports:["websocket"], reconnection:true, reconnectionAttempts:Infinity, reconnectionDelay:1000, reconnectionDelayMax:5000, timeout:1000})` (a NEW connection per component mount; never disconnected). Events consumed:
- `ticket-list:{appAuth.userData.id}` (index) — payload only `console.log`-ed (no UI effect). Uses Pinia `useAppAuth().userData.id`.
- `ticket-details:{ticketId}` (Show) — payload must contain `replies[]` (same shape as B70 replies) and `status`; they overwrite the ticket's replies/status. The .NET rewrite must keep a socket.io server (or compatible) emitting these event names, otherwise live updates silently stop (page still works via HTTP).

**localStorage / sessionStorage / cookies** — none in scope.

**Permission checks** — `checkPermission('sliders','store')` (sliders/index.vue:7,44); via cards: `checkPermission('sliders','update'|'destroy')` (SliderCard), `checkPermission(permissionKey='sizes','update'|'destroy')` (DetailsCard in sizes/index), `checkPermission(undefined,...)` in rating-questions (no permission-key passed → behaviour depends on utils/permissions with undefined key), `checkPermission('categories', ...)` (Category card, unrouted). Router meta permissions: review_questions.*, sizes.*, story_themes.*, shipping_companies.*, sliders.*, zones.*, stories.index/show, providers.index/show/update/store, tickets.index/show; commented out for roles, services, un-goals, structure, users, transactions.

**i18n** — translatable entities are sent as `ar[field]`, `en[field]`, `urd[field]` (Urdu key is `urd`, not `ur`) and read back from show endpoints as objects `res.data.data.{ar,en,urd}.{field}`. Lists generally return already-localized `name`/`title` (per Accept-language) — except services/structure/un-goals lists which read `item[locale].title|name|desc` (translation objects must be included in LIST payloads too) and tickets/reasons list which needs `item.{ar,en,urd}.title`. Statuses rendered via `$t('STATUS.'+status)`.

**Admin-portal copy-paste (screens that look admin-only)** — services ("goals & services"), servicesPage hero, un-goals (United Nations goals), structure (organizational structure), sliders, themes (story themes), shipping companies, sizes, rating-questions, roles, users (platform end-users, ban/activate, user_type user/trader/admin), wholesalers (managing/approving other providers, joining requests), stories (approving traders' stories), reports (platform-wide KPIs: providers, wholesale_users, joining_requests, contacts). Yet ALL of them are routed in the provider portal and hit `/api/provider/...`. The .NET backend must expose them under `/api/provider` if the portal is to keep working unchanged (or confirm with product that these menu entries are hidden). Also dead copy-paste: stories/show/** (POS order receipt/history/modifications/payment; uses `usePosStore`), zones/Trashes.vue (delivery areas), rating-questions/Show.vue & sub-categories/Show.vue (broken imports), transactions/Form.vue (= users/Form.vue), transactions/index.vue unused slots (Transactions/… toggles, delete, change-user-status).

**DEAD / unreachable calls (listed separately)**
- DEAD `notifications/index.vue:18-29` MultiArchive `delete_ids` (model order_notifications) — commented out.
- DEAD `notifications/index.vue:103-111` GlobalSwitcher `is_active/{id}` model order_notifications — commented out.
- DEAD `services/index.vue:21` + ServicesCard: `services/{id}/toggle-active-item` (switcher commented out in card).
- DEAD `sizes/index.vue:22` `sizes/{id}/toggle-active-item` (show-acivate=false).
- DEAD `shipping/index.vue:20` delete `shipping_companies/{id}` (card passes remove=false).
- DEAD `stories/index.vue:150-153` GlobalSwitcher `products/{id}/toggle-active-product` (no header).
- DEAD `sub-categories/**` all (B51–B59) incl. commented links `export_sub_category?lang=`, `export_sample_sub_category_data?lang=`.
- DEAD `transactions/index.vue` slots: `Transactions/{id}/toggle-active-user`, `Transactions/{id}/toggle-ban-user`, DELETE `Transactions/{id}`, POST `change-user-status/{id}` (B74, B75).
- DEAD `transactions/charge/Form.vue:110-127` GET `charge`; `transactions/withdrawals/Form.vue:144-161` GET `Withdrawals`.
- DEAD `transactions/Form.vue` (B78–B81) — unrouted.
- DEAD `users/index.vue` `action` slot -> `change-user-status/{id}` (B91).
- DEAD `zones/Trashes.vue` `delivery_area/trashed` (B132).
- DEAD `transactions/Form.vue:31-38`/`users/Form.vue:31-38` commented base-select `type-names`.

**Hard-coded secrets (values redacted)**
- `wholesalers/show/ProviderDetails.vue:121-122`: Wathq API `apiKey` (32 chars) and `Authorization` (16 chars) hard-coded and — because the URL lacks a scheme — sent to our own backend (B115).
- `components/Map1.vue:69` (used by wholesalers/Form.vue): Google Maps API key hard-coded (`AIza…`).

**Bugs that affect the contract**
1. rating-questions: GET reads `ar.name`/`en.name`/`urd.name` but POST writes `ar[title]` etc.; list reads `item.title`. Show response must expose `name` (or both). (B7/B8/B4)
2. Inconsistent resource names: services list/CRUD `goals-and-service` vs delete `services/{id}` (B16); sliders list/delete `slider` vs CRUD/toggle `sliders` (B32-B37); structure CRUD `organizational-structure` vs dropdown `list/organizational_structure` (B41); zones toggle uses `features/{id}/toggle-active-item` (B127); misspelled `all_transations` (B73). Keep all as-is.
3. Accept actions send JSON `{status:"accepted"}` while refuse sends multipart FormData `status=refused&notes=` to the SAME endpoints (`stories/{id}/update-status`, `change-user-status/{id}`, `change-provider-status/{id}`) — backend must bind both content types.
4. `close-ticket/{id}` is a state-changing GET (B71).
5. reports `date` filter never sent (B9); roles list & services list never send `page` (B10, B15).
6. tickets/reasons: `urd[title]` sends English value (B69); `type=about` constant; `dataFilterd` undeclared (B67).
7. users/Show & wholesalers/Show accept-error handlers reference undeclared `failmodal`/`failmessage` (ReferenceError) (B94, B113).
8. wholesalers index/requests Deleter uses undefined `index` -> wrong row removed locally (B103, B108).
9. wholesalers/Form fires `GET {host}/api/general/facility-type-categories/null` on mount (B118); categories may be sent as `undefined` ids if edit submitted before options load (B122).
10. Bogus Wathq call hits `{host}/api/provider/api.wathq.sa/...` with a foreign Authorization header; a 401 from the new backend would trigger the global logout interceptor (B115).
11. transactions list requires `object.key_data` non-null on every row (B73); users/Show requires non-null `country` (B92); zones edit requires non-null `city`, `district`, and GeoJSON `area.coordinates[0]` (B130).
12. stories list links to `/provider/show/{id}` — no such route (front-end only).
13. notifications/Show crashes if GET fails (null notification) (B3).
14. Edit forms without `.catch` keep FormSkelton forever on error (roles, services, shipping, sizes, sliders, structure, themes, un-goals, users, wholesalers, zones, hero).

**Response envelope summary for this scope**: payload always `res.data.data`; pagination `res.data.meta` (`current_page`, `last_page`, `total`); messages `res.data.message` (sometimes falls back to `res.data.messages`); stories list has extra top-level counters `pending_stories`, `canceled_stories`, `active_stories`. Errors read only `err.response.data.message` (never per-field `errors`) — 422 validation messages must therefore be summarized into `message`. Some places show `e.message` (axios message) instead (tickets B71, B72).


## II.6 `src/views/{auth,profile,settings}/**`, `src/locales/*`, `src/styles/**`

Repo: `D:\Ewan-Vue-Provider\Ewan-Vue-Provider\src` (READ ONLY; nothing modified).
Unless stated otherwise every call uses the **global `axios`** (`import axios from "axios"`) → baseURL `{host}/api/provider`, default headers `Authorization: Bearer <token_ewan_provider>`, `Accept-language`. No `apiV1`/`apiV2`/`this.axios` use anywhere in this scope. `fetchData` util is used once (countries/Form.vue:236, correct usage, no params).

---

### B. API call inventory

Legend: base = `{host}/api/provider/`. "FD" = multipart FormData.

#### B.1 Auth

**B1. `views/auth/Login.vue:84`** | axios global | **POST** | `login` → `/api/provider/login`
- Request: **JSON** body `{ phone: <string, phone number w/o code>, country_id: <values.phoneCode.id — country object id from base-phone>, password, device_token: "web", type: "android", guest_token: "web" }` (literals hard-coded).
- Success reads: `res.data.data.token` (string), `res.data.data` (whole object), `res.data.message` (toast).
  - `localStorage.token_ewan_provider = res.data.data.token` (93)
  - `localStorage.ewan_provider_user_data = JSON.stringify(res.data.data)` (94-97)
  - `axios.defaults.headers.common.Authorization = "Bearer " + token` (98-100)
  - Pinia: `appAuth.token = token`, `appAuth.userData = res.data.data`, `appStore.is_auth = "Bearer <token>"`.
  - `// await appAuth.getPermissions();` and `// appAuth.user_type = res.data.data.user_type` commented → **no roles/permissions are fetched or stored at login**. `ewan_provider_user_roles` is never written by login (only `setRolesSettings`, whose caller `getPermissions` is commented out in store/auth.ts) → `appAuth.roles` is null → every `checkPermission`/`checkRootPermission` returns true.
  - Redirect: if `localStorage.lastPage` exists → remove it, `location.href = lastPage`; else `router.push("/")`.
- Error reads: `e.response.data.message` (toast); `e.response?.data?.register_complete_step == 1` → `localStorage.token_ewan_provider_register = e.response.data.token` (**token at top level of error body, not under data**) then hard `location.href = "/auth/details"`. So for an unfinished registration the API must answer with a non-2xx status and body `{message, register_complete_step: 1, token}`.
- NB: the token is **not** required to exist in the profile; user-data object shape is whatever login returns (later overwritten by GET profile).

**B2. `views/auth/Register.vue:117`** | axios global | **POST** | `first_step_for_register`
- Request **FD**: `email` (appended **twice**, lines 110 & 113, same value), `password`, `full_name`, `phone`, `country_id` (= phoneCode.id).
- Success: `res.data.message` toast; stores `sessionStorage.phone`, `sessionStorage.country_id`; → `/auth/verify`. **No token read** (lines commented).
- Error: `e.response?.data?.message`.

**B3. `views/auth/Verify.vue:119`** | axios global | **POST** | `verify`
- Request **FD**: `code` (4 chars, `input-type="letter-numeric"`), `phone`, `country_id` (from sessionStorage).
- Success reads: `res.data.data.token` → `axios.defaults.headers.common.Authorization = Bearer <token>` and `localStorage.token_ewan_provider_register = token`; `res.data.message` toast; removes sessionStorage `phone`,`country_id`,`verifyCode`; → `/auth/details` after 1s.
- Error: `e.response.data.message`.

**B4. `views/auth/Verify.vue:156`** | axios global | **POST** | `resend_code`
- Request **FD**: `phone`, `country_id`.
- Success reads **`res.data.data.token`** (sets global Authorization header) and `res.data.message`. If `data` is null this throws inside `.then` → falls to `.catch` which then reads `e.response.data` on a TypeError → crash. **Contract: resend_code (register flow) must return `data.token`** (or at least a non-null `data` object).
- Error: `e.response.data.message`.

**B5. `views/auth/CheckCode.vue:118`** | axios global | **POST** | `check_code` (forgot-password OTP)
- Request **FD**: `code`, `phone`, `country_id` (sessionStorage).
- Success: stores `sessionStorage.verifyCode = code`; `res.data.message` toast; → `/auth/reset-password`. Nothing else read.
- Error: `e.response.data.message`.

**B6. `views/auth/CheckCode.vue:149`** | axios global | **POST** | `resend_code`
- Request **FD**: `phone`, `country_id`. Success reads only `res.data.message`. (Same endpoint as B4, used in forgot-password flow; here no token read.)

**B7. `views/auth/Details.vue:168`** | axios global | **POST** | `second_step_for_register` — headers set manually: `Authorization: Bearer <localStorage.token_ewan_provider_register>`
- Request **FD**: `store_name`, `location_description`, `email`, `country_id` (from country select) **then `country_id` appended again** (= phoneCode.id, line 148; PHP/Laravel keeps the last → phone-country wins), `city_id`, `district_id`, `phone`, `category_ids[<i>]` = numeric ids of checked **child** categories only (parents filtered out; built from tree-select checked map `{ "<id>": {checked:true, partialChecked} }`).
- Success: `res.data.message` toast; → `/auth/login`; removes `token_ewan_provider_register`. Error: `e.response.data.message`.
- onBeforeMount (205-208) sets **global** `axios.defaults.headers.common.Authorization = Bearer <token_ewan_provider_register>` (so all calls on this page incl. countries/cities/districts/category_tree use the register token).

**B8. `views/auth/Details.vue:191`** | axios global | **GET** | `category_tree`
- Response: `res.data.data[]` each `{ id, label, children?: [{ id, label }] }` → mapped to `{id, name: label, children:[{id,name:label}]}`. Requires `label` field (not `name`) and `children` array (2 levels). No error handler.

**B9. `views/auth/EditPhone.vue:94`** | axios global | **POST** | `edit_number`
- Request **FD**: `phone`, `country_id` (new), `old_phone`, `old_country_id` (from sessionStorage).
- Success: `res.data.message`; sessionStorage phone/country_id updated; → `/auth/verify`. Error: `e.response?.data?.message`.

**B10. `views/auth/ForgetPassword.vue:80`** | axios global | **POST** | `forgot_password`
- Request **FD**: `phone`, `country_id`.
- Success: `res.data.message`; sessionStorage `phone`,`country_id`; → `/auth/check-code`. Error: `e.response.data.message`.

**B11. `views/auth/ResetPassword.vue:82`** | axios global | **POST** | `reset_password`
- Request **FD**: `phone`, `password`, `country_id`, `code` (= sessionStorage.verifyCode). No password confirmation field (cPassword commented).
- Success: `res.data.message` shown in a modal; clears sessionStorage phone/country_id/verifyCode; → `/auth/login` after 3s. Error: `e.response.data.message`.

**Component-prop calls in auth (GET via child component):**
- B12–B16: `<base-phone url="countries">` — Login.vue:12, Register.vue:19, Details.vue:20, EditPhone.vue:14, ForgetPassword.vue:22 → **GET `countries`** (BasePhone.vue:114, no params). Reads `res.data.data[]` items `{ id, phone_code, (flag/name in template) }`; selected country object becomes form value `phoneCode` → callers read `.id` (and `.phone_code` in profile). Defaults to first country when no `phone_code` prop.
- B17: Details.vue:36 `<base-select url="countries">` → GET `countries` (options `{id, name}`, optionValue `id`).
- B18: Details.vue:41 `<base-select :url="country/${initialValues.country}/cities">` → **GET `country/{countryId}/cities`** → `data[] {id, name}`.
- B19: Details.vue:48 `<base-select :url="city/${initialValues.city}/districts">` → **GET `city/{cityId}/districts`** → `data[] {id, name}`.
- Details.vue:24 `<base-tree-select :options="categories">` — options passed, no HTTP.

#### B.2 Profile

**B20. `views/profile/index.vue:55`** | axios global, explicit `baseURL: import.meta.env.VITE_BASE_URL` (same as default) | **POST** | `logout`
- No body. Success: `res.data.message` toast, `appAuth.logout()` (removes localStorage `ewan_provider_user_data`, `token_ewan_provider`, `ewan_provider_user_roles`; Authorization header null; → `/auth/login`). Error: only if `err.response?.status == 401` → logout; other errors silently ignored.

**B21. `views/profile/Account.vue:120`** | axios global | **GET** | `profile`
- Response `res.data.data` → `localStorage.ewan_provider_user_data = JSON.stringify(result)`; `full_name` → name; `email`; `phone` → phone number; **`country`** (object `{id, phone_code, ...}`, passed as `v-model:phone_code` to base-phone and must match an item of GET countries); `image ?? avatar` → image preview URL (full URL used as `<img src>`); `appAuth.userData = result`. (store/auth.ts `getProfile` also reads `res.data.data.user_type`.)

**B22. `views/profile/Account.vue:94`** | axios global | **POST** | `profile` (no `_method`, commented)
- Request **FD**: `avatar` (File, only if new file picked; base-file `returnFile=true` so no upload call), `full_name`, `phone`, **`phone_code`** (= selected country `.phone_code`, e.g. "966" — NOT country_id), `email`.
- Response `res.data.data`: `full_name`, `email`, `phone`, **`phone_code`** (assigned into the phoneCode model — inconsistent with GET which uses `country` object), `avatar` (preview URL); `appAuth.userData = result`; `res.data.message` toast. Error: `e.response.data.message`.

**B23. `views/profile/Password.vue:58`** | axios global | **POST** | `edit_password`
- Request **FD**: `old_password`, `password` (confirmation validated client-side only, not sent). Success `res.data.message`; error `e.response.data.message`.

**B24. `views/profile/Provider.vue:189`** | axios global | **GET** | `provider_data`
- Response `res.data.data` → `localStorage.ewan_provider_data = JSON.stringify(result)`; reads `store_name`, `email`, `location_description`, `city.id` (nullable `?.`), `district.id`, **`categories[].id`** (non-optional `.map` → `categories` must be an array, else crash), `phone`, **`country`** (object with `id`, `phone_code`; used as base-phone model AND `country.id` drives cities url), `is_open` (bool, v-switch model), `image ?? avatar` (preview URL). `appAuth.providerData = result`.

**B25. `views/profile/Provider.vue:158`** | axios global | **POST** | `provider_data`
- Request **FD**: `image` (File, only if changed), `store_name`, `location_description`, `email`, `city_id`, `district_id`, `category_ids[<i>]` = `item.id` for each of `values.category` (**BUG**: `values.category` is the array of ids from GET, there is no category field in the form (select commented), so `item.id` is `undefined` → sends `category_ids[0]="undefined"`…; also yup `category: array().min(1)` blocks submit if provider has 0 categories), `phone`, `phone_code` (= country.phone_code), `country_id` (= country.id), `is_open` as **`0`/`1`** (`+bool`).
- Response `res.data.data`: `store_name`, `email`, `location_description`, `city?.id`, `district?.id`, `category?.id`, `phone`, `country?.id` (assigned to phoneCode model — inconsistent), `avatar`, `is_open`; `appAuth.providerData = result`; `res.data.message`. Error: `e.response.data.message`.
- B26: Provider.vue:26 `<base-phone url="countries">` → GET `countries` (counted with phones).
- B27: Provider.vue:45 `<base-select :url="country/${initialValues.phoneCode?.id}/cities">` → GET `country/{id}/cities`.
- B28: Provider.vue:52 `<base-select :url="city/${initialValues.city}/districts">` → GET `city/{id}/districts`.
- B29: Account.vue:25 `<base-phone url="countries">` → GET `countries`.

#### B.3 Settings (admin "scope-settings" — see D: looks copied from admin portal; not linked from provider sidebar)

**Pages (about / privacy / terms) — identical code, only `type` differs** (`about`, `privacy-policy`, `terms-conditions`):

| id | site | method | url | notes |
|---|---|---|---|---|
| B30 | about/index.vue:81 | GET | `pages` | params `{page: query.page||1, type:"about", keyword: query.keyword||""}` |
| B31 | privacy/index.vue:81 | GET | `pages` | `type:"privacy-policy"` |
| B32 | terms/index.vue:83 | GET | `pages` | `type:"terms-conditions"` |
| B33 | about/Form.vue:57 | POST | `pages` or `pages/{id}` | FD |
| B34 | privacy/Form.vue:57 | POST | same | FD |
| B35 | terms/Form.vue:57 | POST | same | FD |
| B36 | about/Form.vue:96 | GET | `pages/{id}` | |
| B37 | privacy/Form.vue:96 | GET | `pages/{id}` | |
| B38 | terms/Form.vue:96 | GET | `pages/{id}` | |
| B39–B41 | about/privacy/terms index.vue:15 `<terms-card>` → components/cards/TermsCard.vue:9 `<action-menu name="pages" :remove>` | DELETE | `pages/{item.id}` | ActionMenu.vue:148-151 |

- List response: `res.data.data[]` items `{ id, title, desc }` (TermsCard renders `item.title`, `item.desc` — locale-resolved strings); `res.data.meta` → paginator (`meta.last_page` for BasePagination, **`meta.total`** decremented on remove).
- Form POST FD: `_method=PUT` (edit only), `type`, `ar[title]`, `en[title]`, `ar[desc]`, `en[desc]`, `ordering` (positive number). Success `res.data.message`; → list. Error `e.response.data.message`.
- Show response: `res.data.data.ar.title`, `.en.title`, `.ar.desc`, `.en.desc`, `.ordering` (per-locale translation objects required).
- DELETE response: `res.data.messages ?? res.data.message`; error `err.response.data.message`.

**Cities:**
- **B42 `cities/index.vue:118`** GET `cities` params `{page, country_id: query.country_id ?? "", keyword: query.keyword ?? ""}`. Response `data[] {id, name, country:{name}, is_active}`, `meta`. Table keys: `city` (→ item.name), `country` (→ item.country?.name), actions.
- B43 cities/index.vue:73 base-filter input `{name:"country_id", url:"countries", type:"select"}` → GET `countries` (filter options).
- B44 cities/index.vue:49 `<action-menu name="cities" :archive="true">` → **DELETE `cities/{id}`**.
- B45 cities/index.vue:46 `<global-switcher model="cities">` → POST `is_active/{id}` FD `{model:"cities", is_active:0|1, _method:"PUT"}` — **NOT RENDERED** (is_active header commented, lines 93-98).
- **B46 `cities/Form.vue:114`** POST `cities` or `cities/{values.id}` — FD `_method=PUT` (edit), `ar[name]`, `en[name]`, `country_id`. Success `res.data.message`.
- **B47 `cities/Form.vue:149`** GET `cities/{id}` → `data.ar.name`, `data.en.name`, `data.country.id`, `data.id`.
- B48 cities/Form.vue:17 `<base-select url="countries">` → GET `countries`.

**Countries:**
- **B49 `countries/index.vue:126`** GET `countries` params `{page, keyword}`. Response `data[]` read via header keys: `${locale}.name`, `phone_code` (rendered `+${phone_code}`), `phone_number_limit`, `${locale}.short_name`, `${locale}.nationality`, `${locale}.currency` → **list items must embed `en`/`ar` translation objects** (`item.en.name`, etc.); also `flag` (image) in an unused `item.name` slot. `meta`.
- B50 countries/index.vue:43 `<action-menu name="countries" :remove>` → DELETE `countries/{id}`.
- B51 countries/index.vue:40 global-switcher model `brand_countries` → POST `is_active/{id}` — NOT RENDERED (no is_active header).
- **B52 `countries/Form.vue:201`** POST `countries` or `countries/{values.id}` — FD: `_method=PUT`(edit), `ar[name]`, `en[name]`, `ar[nationality]`, `en[nationality]`, `ar[currency]`, `en[currency]`, `ar[short_name]` & `en[short_name]` appended **twice** (first both = nameAr (bug), then shortNameAr/shortNameEn — last wins in PHP), `phone_code`, `phone_number_limit`, `national_id_limit` (**BUG: sends phoneLimit value, not national_id_limit**), `flag[media]` = value returned from attachment upload (only if new image).
- **B53 `countries/Form.vue:236`** fetchData GET `countries/{id}` → `data.ar/en.{name,currency,nationality,short_name}`, `phone_code`, `flag?.media` (preview URL), `phone_number_limit`, `national_id_limit`, `time_zone`, `id`.
- **B54 countries/Form.vue:52 `<base-file modalName="countries" modalType="image">`** (no returnFile) → **POST `{VITE_GENERAL_URL}/general/attachments`** = `{host}/api/general/attachments` (absolute baseURL, NOT /provider) FD `{file, model:"countries", attachment_type:"image"}`; reads `res.data.data` (stored as image value → sent as `flag[media]`), errors `err.response?.data.message`.

**Districts:**
- **B55 `districts/index.vue:126`** GET `districts` params `{page, city_id, keyword}`. Response `data[] {id, name, city:{name, country:{name}}, is_active}`, `meta`.
- B56 districts/index.vue:75 base-filter input `url:"cities-without-paginated"` → GET `cities-without-paginated`.
- B57 districts/index.vue:48 `<global-switcher :url="districts/${id}/toggle-active-item">` → **POST `districts/{id}/toggle-active-item`** FD `{_method:"PATCH"}` (default method). Success shows local i18n "Edited successfully"; error `err.response.data.message ?? .messages`.
- B58 districts/index.vue:52 `<action-menu name="districts" :remove>` → DELETE `districts/{id}`.
- **B59 `districts/Form.vue:118`** POST `districts` or `districts/{values.id}` FD: `_method=PUT`, `ar[name]`, `en[name]`, `urd[name]`, `ar[slug]`, `en[slug]`, `urd[slug]` (slug = name), `city_id`.
- **B60 `districts/Form.vue:153`** GET `districts/{id}` → `data.ar.name`, `data.en.name`, **`data.urd.name`**, `data.city.id`, `data.id`.
- B61 districts/Form.vue:39 `<base-select url="cities-without-paginated">` → GET.

**Web settings:**
- **B62 `web-settings/index.vue:371`** GET `settings` → `res.data.data` = **array of `{key, value}`**; every `el.key` written into form initial values (so known keys: `email`, `phone`, `locationInformation_en`, `locationInformation_ar`, `facebook`, `linkedin`, `x`, `instagram`, `whatsapp`; any other returned keys are also kept and re-posted). If `data` falsy → empty form.
- **B63 `web-settings/index.vue:357`** POST `settings` — **JSON body** (`values` object, not FD): `{email, phone, locationInformation_en, locationInformation_ar, facebook|null, linkedin|null, x|null, instagram|null, whatsapp, ...any other keys from GET}`; empty URL strings transformed to `null`. Success `res.data.message`; → `/scope-settings`. Error `e.response.data.message`.

Total call sites: **63** (40 direct axios/fetchData + 23 component-prop/child-component calls; 2 of the latter — B45, B51 — are in slots that never render).

---

### C. Per-screen summary

| screen | route | function | calls |
|---|---|---|---|
| auth/Login.vue | /auth/login | phone+country+password login; stores token/user; handles incomplete registration redirect | B1, B12 |
| auth/Register.vue | /auth/register | registration step 1 (name/email/phone/password) → OTP | B2, B13 |
| auth/Verify.vue | /auth/verify | registration OTP verify (4-char) + resend; gets register token | B3, B4 |
| auth/EditPhone.vue | /auth/edit-phone | change phone during registration OTP | B9, B15 |
| auth/Details.vue | /auth/details | registration step 2 (store details, categories, location) with register token | B7, B8, B14, B17–B19 |
| auth/ForgetPassword.vue | /auth/forget-password | request reset OTP | B10, B16 |
| auth/CheckCode.vue | /auth/check-code | verify reset OTP + resend | B5, B6 |
| auth/ResetPassword.vue | /auth/reset-password | set new password with phone+code | B11 |
| profile/index.vue | /profile (shell) | tabs + logout | B20 |
| profile/Account.vue | /profile | user account (name/email/phone/avatar) | B21, B22, B29 |
| profile/Provider.vue | /profile/provider | store info (name, email, phone, city/district, location, open/closed, image) | B24, B25, B26–B28 |
| profile/Password.vue | /profile/reset-password | change password | B23 |
| settings/index.vue | /scope-settings | cards to countries/cities/web-settings (guarded by `checkRootPermission(settings)`) | — |
| settings/{about,privacy,terms}/index | /scope-settings/{about,privacy,terms} | CMS pages list per type | B30–B32, B39–B41 |
| settings/{about,privacy,terms}/Form (+steps/Form) | …/form[/:id] | create/edit CMS page | B33–B38 |
| settings/cities/index, Form | /scope-settings/cities/all, /form[/:id] | cities CRUD | B42–B48 |
| settings/countries/index, Form | /scope-settings/countries/all, /form[/:id] | countries CRUD + flag upload | B49–B54 |
| settings/districts/index, Form | /scope-settings/districts/all, /form[/:id] | districts CRUD + toggle | B55–B61 |
| settings/web-settings | /scope-settings/settings | site contact/social settings | B62, B63 |
| */Home.vue (x5) | wrappers | `<router-view/>` only | — |

---

### D. Other observations

**Storage keys**
- localStorage: `token_ewan_provider` (main token), `ewan_provider_user_data` (login body / GET profile body), `ewan_provider_data` (GET provider_data body), `ewan_provider_user_roles` (read by store, never written in practice), `token_ewan_provider_register` (registration token; set by Verify or by Login error; removed after Details), `lastPage` (post-login redirect target).
- sessionStorage: `phone`, `country_id`, `verifyCode` (OTP flows).
- Cookie: `SAAS_DASHBOARD_LANG` (i18n locale; plugins/i18n.ts).
- Pinia (store/auth.ts): `token`, `roles`, `userData`, `providerData`, `user_type` (default "super_admin"; updated from `profile.user_type` by `getProfile`).

**Auth flow summary (contract-critical)**
- Register: `first_step_for_register` → `verify` (returns `data.token` = register token) → `second_step_for_register` (Bearer register token) → login.
- Login of incomplete account: error response must carry `register_complete_step: 1` and top-level `token`.
- Forgot: `forgot_password` → `check_code` → `reset_password` (phone, country_id, code, password).
- All auth identifiers are `phone` + `country_id` (no email login). OTP length 4, may contain letters.
- No permissions endpoint used (`permission_not_paginated` call commented out in store) → permission checks effectively always pass.

**Permissions**: settings/index.vue:13 `checkRootPermission(settings)` with groups `["countries","cities","settings","pages","blogs","districts"]`; web-settings imports `checkPermission` but its use is commented. Router meta `permissions: allRoles.settings`, `permission: ["settings","index"]`.

**Admin-portal copy**: the whole `views/settings` tree (countries/cities/districts CRUD, CMS pages, web settings, global-switcher model `brand_countries`) is admin functionality; `/scope-settings` is not linked anywhere in layouts (only `/profile` is, via ProfileMenu.vue:26). Districts/about/terms/privacy cards are commented out in settings/index.vue but the routes exist. A provider backend probably should NOT expose write access to countries/cities/settings; if dropped, only direct-URL navigation breaks.

**DEAD / commented calls**
- Login.vue:101 `appAuth.getPermissions()` (→ store `permission_not_paginated`, DEAD).
- Details.vue:27-35 base-select `url="categories"` (DEAD), Provider.vue:30-40 base-select `url="categories"` (DEAD).
- cities/index.vue:46 and countries/index.vue:40 global-switcher (rendered slot has no matching header → never shown).
- Account.vue/Provider.vue/Password.vue `_method=PUT` commented → they POST.

**Bugs affecting contract**
1. Details.vue:143/148 `country_id` sent twice (address country then phone country; last wins).
2. Register.vue:110/113 `email` sent twice (harmless).
3. Provider.vue:150-152 `category_ids[i]` = `undefined` (array of ids treated as objects); form blocked when provider has no categories; response handling reads `category?.id` but GET reads `categories[]`.
4. Provider.vue / Account.vue: GET puts `country` object into the phone-code model, POST response puts `phone_code` (Account) / `country.id` (Provider) — after a save the phone selector gets a primitive; backend should keep `country` object in both responses to be safe.
5. countries/Form.vue:186-187 short_name first appended with nameAr; :192 `national_id_limit` ← phoneLimit.
6. Verify.vue:158 `resend_code` requires `res.data.data.token`; CheckCode reuses same endpoint without token — backend must return `data.token` (or at least `data:{}`) for resend_code in register context.
7. districts/index.vue:31 uses `LABELS.districts` ok, but BaseFilter builds `sidebar.Districts.title` which doesn't exist in en/ar.
8. Missing i18n keys used in scope: `TEXTS.noData` (cities/countries tables), `loadingData` (countries), `sidebar.Districts.title`.
9. Login error handler `toast.error(e.response.data.message)` crashes on network error (no `?.`), same in most screens.

**Hard-coded values**: Login sends `device_token:"web"`, `type:"android"`, `guest_token:"web"`. No secrets in scope.

**Realtime**: none in scope.

#### Locales

- **Imported**: only `en.json` and `ar.json` (plugins/i18n.ts). `en1.json`, `ar1.json`, `urd.json` are never imported (grep confirmed) — legacy "MEA" restaurant-POS dashboard locales (tables, KOT, modifiers, loyalty, gift cards). `urd.json` is mostly English text. Despite that, district form sends `urd[name]` and uses `inUrd` key.
- **Top-level groups (en)**: `sidebar`(123 leaves: plain strings countries/dashboard/brandSettings/storeSetup/menuSetup/settings/reports/Loyalty/crm + objects {title,user,show,add,edit,delete} for Users, Admins, Transactions, Products, Withdrawals, Charge, Joins, Contacts, UNGoals, Members, Services, Countries, Blogs, Events, About, Privacy Policy, Structure, TermsAndConditions, Cities), `locale`(2), `NAV`(1), `TITLES`(67), `LABELS`(604), `rate`(2), `TEXT`(16), `ORDER`(20), `STATUS`(45), `ERRORS`(63), `BUTTONS`(161), `order_type`(3), plus ~190 top-level string keys (POS leftovers, weekday names/abbrevs, order-state words, `$vuetify.pagination.*`, `inArabic`/`inEnglish`/`inUrd`, `SAR`).
- ar: same groups (sidebar 111, TITLES 65, LABELS 502, STATUS 46, ERRORS 56, BUTTONS 153).
- en1/ar1/urd: groups `sidebar`(9 strings only), `locale`, `NAV`, `titles`, `labels`, `TITLES`(338-363), `LABELS`(827-990), `STATUS`(15-35), `ERRORS`, `BUTTONS`, `ORDER`(14) — no `order_type`, `rate`, `TEXT`.

**Keys that echo backend values (used dynamically → API must return these exact strings)**
- `STATUS.${status}` — used in components/order/OrderTable.vue:44, components/deals/DealsCard.vue:41, views/company/deals/Show.vue:36, views/company/joins/index.vue:106. en STATUS keys (candidate status enum values): `pending`, `accepted`, `admin_accept`, `rejected`, `refused`, `admin_rejected`, `provider_reject`, `provider_cancel`, `client_cancel`, `admin_cancel`, `cancelled`, `canceled`, `admin_processing`, `admin_in_progress`, `preparing`, `in_the_way`, `exit_from_the_store`, `admin_shipping`, `admin_delivered`, `delivered`, `finished`, `returned`, `completed`, `running`, `expired`, `paid`, `unpaid`, `success`, `faild`, `verified`, `Uncompleted`, `unCompleted`, `active_stories`, `activated_stories`, `expired_stories`, `Rejected Stories`, `expired_vouchers`, `activated_coupons`, `available`/`Available`, `unavailable`/`Unavailable`, `verification_status`, `All`, `uploadCanceled`. ar additionally has `verifyProducts`, `pendingProducts`, `rejectedProducts` (en has these under LABELS). ar lacks `verification_status`, `Rejected Stories`.
- `order_type.${type}` (views/company/cancel-reasons/index.vue:113): `order` ("Supply and demand"), `deal`, `story`.
- `LABELS.${item.pay_type}` (OrderTable.vue:39): pay types present in LABELS: `cash`, `card`, `wallet`, `visa_master`, `paid`, `unPaid`, `not_paid`; also `LABELS.${payment.type}` / `${agg.type}` in menu-setup/payment-methods (POS leftover).
- `rate.provider` / `rate.website` — rating target types.
- Top-level order-state words (POS leftovers, likely unused): `pending`, `placed`, `customer_cancel`, `employee_cancel`, `progress`, `in_progress`, `collected`, `ready_to_finish`, `ready`, `finished`, `completed`, `pick_up`, `in_the_way`; order channels `delivery`, `dine_in`, `walk_in`, `take_away`, `take_away_orders`, `car_shop`, `carhop`, `online`, `call_center`, `app`, `website`, `pos`, `talabat`, `deliveroo`, `noon`, `aggregator(s)`; item types `regular`, `combo`, `scale`; discount types `value`, `percentage`; durations `one_month`, `two_month`, `three_month`; weekdays `sat..fri`, `Sat..Fri`, `tues`/`Tues`/`thurs`.
- Other LABELS that mirror backend field names: `continent` values `africa, asia, europe, south_america, north_america, australia`; `gender` `male/female`; `userType`, `is_open`, `open`/`closed`, `active`/`inactive`, `banned`/`unBanned`, `ticketStatus` `Opened`/`Closed`.
- No backend error-code keys (errors are always shown from `response.data.message`); ERRORS group is client-side validation text only.

**en vs ar key-set differences (imported files)**
- In en not in ar: **151** leaves — notably `sidebar.Withdrawals.*`, `sidebar.Charge.*`, many provider-relevant LABELS (`location_description`, `providerName`, `unOpen`, `is_open`, `Coupons`/`coupon`, `withdrawal(s)`, `currentBalance`, `balanceBefore/After`, `deposit`, `transfer_balance`, `returns`/`returnedOrder(s)`, `rate(s)`, `vatPercentage`/`vatPrice`, `shippingPrice`/`shippingAvailable`, `continent` + continent names, `percentage`, `value`, `discount_value`, `max_discount`, `max_used_*`, `startAt`/`endAt`, `fromDate`/`toDate`, `colors`/`hexa`, `permission*`), STATUS `verification_status`, `Rejected Stories`, ERRORS `codeAlreadyExists`, `phoneNumberSystem`, `categoryNameRequired`, `cityRequired`, `availableDaysRequired`, `dateRequired`, `slugRequired`, `urlRequired`, BUTTONS `ok`, `completed`, `View Bill`, `add_items`, `Add Choice`, `Login as company`, `subscriptionDetails`, `show`, and top-level `Your queue number`, `Tel No`, `TOTAL DUE`, `Sub`, `INVOICE`, `offline`, `car_shop`, `phone`, `tues`, `Tues`, … → those render raw keys in Arabic.
- In ar not in en: 8 — `LABELS.Code`, `LABELS.youHaveToPayFirst`, `STATUS.verifyProducts`, `STATUS.pendingProducts`, `STATUS.rejectedProducts`, `ERRORS.Phone Number System`, `phoneNumber`, `Adel`.
- en1 vs en: 1085 keys only in en1, 764 only in en; ar1 vs ar: 1095 only in ar1; urd vs en: 1085 only in urd.

---


---

## 7. Appendix — Files read

All files below were read in full: the core layer directly, and the rest by the six scope readers whose notes make up Part II. Line counts come from `wc -l`.

### 7.1 Root / config files

| File | Lines |
|---|---|
| `package.json` | 74 |
| `vite.config.ts` | 64 |
| `tsconfig.json` | 37 |
| `tsconfig.node.json` | 11 |
| `tailwind.config.js` | 94 |
| `postcss.config.js` | 13 |
| `vercel.json` | 15 |
| `index.html` | 17 |
| `auto-imports.d.ts` | 9 |
| `components.d.ts` | 94 |
| `json-typings.d.ts` | 4 |
| `README.md` | 57 |
| `.env` | 9 |
| `.browserslistrc` | 4 |
| `.editorconfig` | 5 |
| `.eslintrc.js` | 14 |
| `.gitignore` | 22 |
| `.vscode/launch.json` | 20 |
| `public/static/sidebar.json` | 60 |
| `public/static/routers/hr-dash.json` | 86 |

`package-lock.json` (lock file) was not reviewed line by line, and `node_modules/` is excluded. `.env` values above are non-secret, and the secrets hard-coded in source are redacted.

### 7.2 `src/` text sources (478 files, 72,138 lines)

| File | Lines |
|---|---|
| `src/App.vue` | 22 |
| `src/components/CartImagesSwiper.vue` | 47 |
| `src/components/GlobalError.vue` | 17 |
| `src/components/ImagesSwiper.vue` | 55 |
| `src/components/InputIcon.vue` | 23 |
| `src/components/Loader.vue` | 94 |
| `src/components/Map.vue` | 185 |
| `src/components/Map1.vue` | 161 |
| `src/components/SectionLoader.vue` | 20 |
| `src/components/SectionTitle.vue` | 33 |
| `src/components/SvgIcon.vue` | 27 |
| `src/components/cards/BaseCard.vue` | 11 |
| `src/components/cards/BaseCard1.vue` | 32 |
| `src/components/cards/BlogCard.vue` | 84 |
| `src/components/cards/Categories/Category.vue` | 86 |
| `src/components/cards/CategoryCard.vue` | 90 |
| `src/components/cards/DetailsCard.vue` | 67 |
| `src/components/cards/EventCard.vue` | 84 |
| `src/components/cards/Faq.vue` | 77 |
| `src/components/cards/NotificationsCard.vue` | 76 |
| `src/components/cards/ServicesCard.vue` | 84 |
| `src/components/cards/SettingCard.vue` | 28 |
| `src/components/cards/ShippingCard.vue` | 48 |
| `src/components/cards/SliderCard.vue` | 56 |
| `src/components/cards/SmallDetailsCard.vue` | 59 |
| `src/components/cards/StateCard.vue` | 29 |
| `src/components/cards/StaticsCard.vue` | 46 |
| `src/components/cards/StoryCard.vue` | 51 |
| `src/components/cards/StructureCard.vue` | 89 |
| `src/components/cards/TermsCard.vue` | 33 |
| `src/components/cards/ThemeCard.vue` | 55 |
| `src/components/cards/brands/BrandCard.vue` | 72 |
| `src/components/cards/items.vue` | 36 |
| `src/components/cards/zones/ZonesCard.vue` | 104 |
| `src/components/charts/Bar.vue` | 137 |
| `src/components/charts/Doughnut.vue` | 85 |
| `src/components/charts/Line.vue` | 80 |
| `src/components/charts/OrderRate.vue` | 85 |
| `src/components/core/BaseForm.vue` | 17 |
| `src/components/customers/FeedbackCard.vue` | 52 |
| `src/components/customers/MostOrdered.vue` | 25 |
| `src/components/customers/ReviewCard.vue` | 48 |
| `src/components/deals/DealsCard.vue` | 192 |
| `src/components/deals/DealsDetails.vue` | 181 |
| `src/components/deals/DealsOffers.vue` | 33 |
| `src/components/deals/DealsOffersCard.vue` | 76 |
| `src/components/deals/DealsProductCard.vue` | 101 |
| `src/components/deals/DealsProducts.vue` | 73 |
| `src/components/email/CreateMessage.vue` | 82 |
| `src/components/email/EmailCard.vue` | 100 |
| `src/components/filters/BaseDate.vue` | 125 |
| `src/components/filters/BaseFilter.vue` | 252 |
| `src/components/filters/BaseSelect.vue` | 145 |
| `src/components/filters/BaseSideFilter.vue` | 278 |
| `src/components/filters/BaseTreeSelect.vue` | 232 |
| `src/components/global/AddNew.vue` | 51 |
| `src/components/global/BasePagination.vue` | 130 |
| `src/components/global/BreadCrumbs.vue` | 80 |
| `src/components/global/ConfirmModal.vue` | 53 |
| `src/components/global/Deleter.vue` | 140 |
| `src/components/global/Modal.vue` | 81 |
| `src/components/global/MultiArchive.vue` | 98 |
| `src/components/global/MultiSelect.vue` | 49 |
| `src/components/global/NormalDelete.vue` | 63 |
| `src/components/global/NotificationModal.vue` | 40 |
| `src/components/global/Restore.vue` | 72 |
| `src/components/global/SuccessModal.vue` | 18 |
| `src/components/home/MostProducts.vue` | 115 |
| `src/components/home/Orders.vue` | 20 |
| `src/components/home/Products.vue` | 135 |
| `src/components/home/Stories.vue` | 146 |
| `src/components/icons/Check1.vue` | 7 |
| `src/components/inputs/AvailabilitySelect.vue` | 183 |
| `src/components/inputs/BaseButton.vue` | 54 |
| `src/components/inputs/BaseCheckbox.vue` | 265 |
| `src/components/inputs/BaseChoices.vue` | 99 |
| `src/components/inputs/BaseDate.vue` | 145 |
| `src/components/inputs/BaseEditor.vue` | 62 |
| `src/components/inputs/BaseFile.vue` | 294 |
| `src/components/inputs/BaseFileMulti.vue` | 317 |
| `src/components/inputs/BaseInput.vue` | 117 |
| `src/components/inputs/BaseInputColor.vue` | 89 |
| `src/components/inputs/BasePassword.vue` | 87 |
| `src/components/inputs/BasePhone.vue` | 175 |
| `src/components/inputs/BaseQuantity.vue` | 96 |
| `src/components/inputs/BaseSelect copy.vue` | 44 |
| `src/components/inputs/BaseSelect.vue` | 253 |
| `src/components/inputs/BaseTreeSelect.vue` | 205 |
| `src/components/inputs/GlobalSwitcher.vue` | 136 |
| `src/components/inputs/NoramlSelect.vue` | 80 |
| `src/components/inputs/Quill.vue` | 177 |
| `src/components/inputs/Select.vue` | 159 |
| `src/components/inputs/SelectDateTime.vue` | 226 |
| `src/components/inputs/SelectItems.vue` | 4 |
| `src/components/inputs/Switcher.vue` | 116 |
| `src/components/marketing-reports/card.vue` | 25 |
| `src/components/menus/ActionMenu.vue` | 170 |
| `src/components/menus/Menu.vue` | 86 |
| `src/components/menus/NotificationMenu.vue` | 140 |
| `src/components/menus/SideMenu.vue` | 104 |
| `src/components/messages/MessageCard.vue` | 53 |
| `src/components/notifications/NotificationCard.vue` | 81 |
| `src/components/order/OrderTable.vue` | 296 |
| `src/components/order/Recept.vue` | 331 |
| `src/components/packages/PackageCard.vue` | 94 |
| `src/components/reports/HourlySalesReport.vue` | 53 |
| `src/components/reports/Items.vue` | 52 |
| `src/components/reports/OrdersByStore.vue` | 22 |
| `src/components/reports/SalesStats.vue` | 11 |
| `src/components/reports/SalesStore.vue` | 22 |
| `src/components/reports/TopGrossingItems.vue` | 35 |
| `src/components/skelton/FormSkelton.vue` | 48 |
| `src/components/store-setup/Popup.vue` | 24 |
| `src/layouts/auth/Auth.vue` | 37 |
| `src/layouts/auth/Navbar.vue` | 45 |
| `src/layouts/default/Default.vue` | 99 |
| `src/layouts/default/Navbar.vue` | 110 |
| `src/layouts/default/ProfileMenu.vue` | 95 |
| `src/layouts/default/Sidebar.vue` | 366 |
| `src/locales/ar.json` | 1174 |
| `src/locales/ar1.json` | 1639 |
| `src/locales/en.json` | 1324 |
| `src/locales/en1.json` | 1660 |
| `src/locales/urd.json` | 1821 |
| `src/main.ts` | 32 |
| `src/mixins/mixins.ts` | 28 |
| `src/plugins/api.ts` | 8 |
| `src/plugins/axios.ts` | 59 |
| `src/plugins/components.ts` | 100 |
| `src/plugins/i18n.ts` | 17 |
| `src/plugins/index.ts` | 24 |
| `src/plugins/veeValidate.ts` | 8 |
| `src/plugins/vuetify.ts` | 43 |
| `src/plugins/webfontloader.ts` | 15 |
| `src/router/index.ts` | 1882 |
| `src/store/app.ts` | 60 |
| `src/store/auth.ts` | 59 |
| `src/store/index.ts` | 4 |
| `src/store/pos.ts` | 527 |
| `src/styles/abstracts/_variables.scss` | 10 |
| `src/styles/colors.scss` | 21 |
| `src/styles/components/_data-table.scss` | 37 |
| `src/styles/components/_inputs.scss` | 0 |
| `src/styles/components/index.scss` | 1 |
| `src/styles/css/all.min.css` | 8 |
| `src/styles/css/index.css` | 1 |
| `src/styles/global-classes.scss` | 314 |
| `src/styles/main.scss` | 687 |
| `src/styles/settings.scss` | 10 |
| `src/types.d.ts` | 311 |
| `src/utils/createBills.ts` | 91 |
| `src/utils/createCart.ts` | 86 |
| `src/utils/fetchData.ts` | 8 |
| `src/utils/getMainTable.ts` | 11 |
| `src/utils/getStatusColor.ts` | 48 |
| `src/utils/permissions.ts` | 119 |
| `src/views/402.vue` | 21 |
| `src/views/403.vue` | 40 |
| `src/views/Error.vue` | 17 |
| `src/views/Home.vue` | 199 |
| `src/views/Inputs.vue` | 162 |
| `src/views/NotFound.vue` | 25 |
| `src/views/auth/CheckCode.vue` | 213 |
| `src/views/auth/Details.vue` | 228 |
| `src/views/auth/EditPhone.vue` | 136 |
| `src/views/auth/ForgetPassword.vue` | 98 |
| `src/views/auth/Login.vue` | 158 |
| `src/views/auth/Register.vue` | 166 |
| `src/views/auth/ResetPassword.vue` | 122 |
| `src/views/auth/Verify.vue` | 223 |
| `src/views/company/about/Home.vue` | 9 |
| `src/views/company/about/content/Form.vue` | 197 |
| `src/views/company/about/hero/Form.vue` | 152 |
| `src/views/company/about/values/Form.vue` | 342 |
| `src/views/company/admins/Form.vue` | 284 |
| `src/views/company/admins/Home.vue` | 9 |
| `src/views/company/admins/index.vue` | 151 |
| `src/views/company/banks/Form.vue` | 154 |
| `src/views/company/banks/Home.vue` | 9 |
| `src/views/company/banks/index.vue` | 110 |
| `src/views/company/blogs/Form.vue` | 274 |
| `src/views/company/blogs/Home.vue` | 9 |
| `src/views/company/blogs/index.vue` | 110 |
| `src/views/company/blogsPage/Home.vue` | 9 |
| `src/views/company/blogsPage/hero/Form.vue` | 152 |
| `src/views/company/brands/Form.vue` | 77 |
| `src/views/company/brands/Home.vue` | 9 |
| `src/views/company/brands/Show.vue` | 50 |
| `src/views/company/brands/Trashes.vue` | 123 |
| `src/views/company/brands/index.vue` | 233 |
| `src/views/company/brands/steps/CategoryDetails.vue` | 209 |
| `src/views/company/cancel-reasons/Form.vue` | 78 |
| `src/views/company/cancel-reasons/Home.vue` | 9 |
| `src/views/company/cancel-reasons/Show.vue` | 50 |
| `src/views/company/cancel-reasons/index.vue` | 143 |
| `src/views/company/cancel-reasons/steps/FacilityDetails.vue` | 165 |
| `src/views/company/categories/Form.vue` | 291 |
| `src/views/company/categories/Home.vue` | 9 |
| `src/views/company/categories/index.vue` | 311 |
| `src/views/company/categories1/Form.vue` | 75 |
| `src/views/company/categories1/Home.vue` | 9 |
| `src/views/company/categories1/Show.vue` | 50 |
| `src/views/company/categories1/index.vue` | 123 |
| `src/views/company/categories1/steps/CategoryDetails.vue` | 167 |
| `src/views/company/contacts/Home.vue` | 9 |
| `src/views/company/contacts/Show.vue` | 112 |
| `src/views/company/contacts/index.vue` | 237 |
| `src/views/company/contacts/reasons/Form.vue` | 89 |
| `src/views/company/contacts/reasons/index.vue` | 170 |
| `src/views/company/contacts/show/ContactDetails.vue` | 128 |
| `src/views/company/contacts/show/ContactReplies.vue` | 183 |
| `src/views/company/contacts/types.ts` | 11 |
| `src/views/company/deals/Home.vue` | 9 |
| `src/views/company/deals/Show.vue` | 272 |
| `src/views/company/deals/index.vue` | 139 |
| `src/views/company/deals/show/Form.vue` | 200 |
| `src/views/company/deals/show/Products.vue` | 13 |
| `src/views/company/deals/show/index.vue` | 15 |
| `src/views/company/deals/show/offers/index.vue` | 15 |
| `src/views/company/events/Form.vue` | 294 |
| `src/views/company/events/Home.vue` | 9 |
| `src/views/company/events/index.vue` | 111 |
| `src/views/company/events/sections/Home.vue` | 9 |
| `src/views/company/events/sections/SectionCard.vue` | 82 |
| `src/views/company/events/sections/index.vue` | 190 |
| `src/views/company/eventsPage/Home.vue` | 9 |
| `src/views/company/eventsPage/hero/Form.vue` | 152 |
| `src/views/company/facility/Form.vue` | 81 |
| `src/views/company/facility/Home.vue` | 9 |
| `src/views/company/facility/Show.vue` | 50 |
| `src/views/company/facility/index.vue` | 142 |
| `src/views/company/facility/steps/FacilityDetails.vue` | 182 |
| `src/views/company/features/Form.vue` | 158 |
| `src/views/company/features/Home.vue` | 9 |
| `src/views/company/features/index.vue` | 151 |
| `src/views/company/governance/Home.vue` | 9 |
| `src/views/company/governance/disclosure/Form.vue` | 153 |
| `src/views/company/governance/regulations/Form.vue` | 198 |
| `src/views/company/home/Home.vue` | 9 |
| `src/views/company/home/hero/Form.vue` | 195 |
| `src/views/company/home/points/Form.vue` | 342 |
| `src/views/company/home/un/Form.vue` | 152 |
| `src/views/company/joins/Form.vue` | 291 |
| `src/views/company/joins/Home.vue` | 9 |
| `src/views/company/joins/index.vue` | 408 |
| `src/views/company/members/Form.vue` | 167 |
| `src/views/company/members/Home.vue` | 9 |
| `src/views/company/members/index.vue` | 141 |
| `src/views/company/menu-setup/Home.vue` | 6 |
| `src/views/company/menu-setup/food-icons/Home.vue` | 9 |
| `src/views/company/menu-setup/food-icons/Trashes.vue` | 165 |
| `src/views/company/menu-setup/food-icons/index.vue` | 354 |
| `src/views/company/menu-setup/index.vue` | 104 |
| `src/views/company/menu-setup/item-discount/Form.vue` | 321 |
| `src/views/company/menu-setup/item-discount/Home.vue` | 9 |
| `src/views/company/menu-setup/item-discount/Show.vue` | 50 |
| `src/views/company/menu-setup/item-discount/Trashes.vue` | 225 |
| `src/views/company/menu-setup/item-discount/index.vue` | 237 |
| `src/views/company/menu-setup/item-discount/steps/Availability.vue` | 114 |
| `src/views/company/menu-setup/item-discount/steps/DiscountDetails.vue` | 213 |
| `src/views/company/menu-setup/item-discount/steps/FoodItems.vue` | 101 |
| `src/views/company/menu-setup/item-discount/steps/OrderTypes.vue` | 137 |
| `src/views/company/menu-setup/item-discount/steps/ScheduleDiscount.vue` | 88 |
| `src/views/company/menu-setup/item-modifiers/Form.vue` | 241 |
| `src/views/company/menu-setup/item-modifiers/Home.vue` | 9 |
| `src/views/company/menu-setup/item-modifiers/Show.vue` | 50 |
| `src/views/company/menu-setup/item-modifiers/Trashes.vue` | 190 |
| `src/views/company/menu-setup/item-modifiers/index.vue` | 285 |
| `src/views/company/menu-setup/item-modifiers/steps/Form.vue` | 1001 |
| `src/views/company/menu-setup/items/index.vue` | 83 |
| `src/views/company/menu-setup/menu-items/Form.vue` | 374 |
| `src/views/company/menu-setup/menu-items/Home.vue` | 9 |
| `src/views/company/menu-setup/menu-items/Show.vue` | 50 |
| `src/views/company/menu-setup/menu-items/Trashes.vue` | 185 |
| `src/views/company/menu-setup/menu-items/index.vue` | 415 |
| `src/views/company/menu-setup/menu-items/steps/Form.vue` | 1596 |
| `src/views/company/menu-setup/menu-items/steps/combo/ComboCard.vue` | 47 |
| `src/views/company/menu-setup/menu-items/steps/combo/Home.vue` | 9 |
| `src/views/company/menu-setup/menu-items/steps/combo/Trashes.vue` | 197 |
| `src/views/company/menu-setup/menu-items/steps/combo/index.vue` | 280 |
| `src/views/company/menu-setup/modifiers-group/Form.vue` | 176 |
| `src/views/company/menu-setup/modifiers-group/Home.vue` | 9 |
| `src/views/company/menu-setup/modifiers-group/Show.vue` | 50 |
| `src/views/company/menu-setup/modifiers-group/Trashes.vue` | 156 |
| `src/views/company/menu-setup/modifiers-group/index.vue` | 234 |
| `src/views/company/menu-setup/modifiers-group/steps/Form.vue` | 268 |
| `src/views/company/menu-setup/modifiers-sub-group/Form.vue` | 180 |
| `src/views/company/menu-setup/modifiers-sub-group/Home.vue` | 9 |
| `src/views/company/menu-setup/modifiers-sub-group/Show.vue` | 50 |
| `src/views/company/menu-setup/modifiers-sub-group/Trashes.vue` | 211 |
| `src/views/company/menu-setup/modifiers-sub-group/index.vue` | 302 |
| `src/views/company/menu-setup/modifiers-sub-group/steps/Form.vue` | 305 |
| `src/views/company/menu-setup/order-discounts/Form.vue` | 294 |
| `src/views/company/menu-setup/order-discounts/Home.vue` | 9 |
| `src/views/company/menu-setup/order-discounts/Show.vue` | 50 |
| `src/views/company/menu-setup/order-discounts/Trashes.vue` | 226 |
| `src/views/company/menu-setup/order-discounts/index.vue` | 241 |
| `src/views/company/menu-setup/order-discounts/steps/Availability.vue` | 91 |
| `src/views/company/menu-setup/order-discounts/steps/DiscountDetails.vue` | 417 |
| `src/views/company/menu-setup/order-discounts/steps/OrderTypes.vue` | 268 |
| `src/views/company/menu-setup/order-discounts/steps/ScheduleDiscount.vue` | 88 |
| `src/views/company/menu-setup/payment-methods/index.vue` | 293 |
| `src/views/company/menu-setup/surchargers/Form.vue` | 144 |
| `src/views/company/menu-setup/surchargers/Home.vue` | 9 |
| `src/views/company/menu-setup/surchargers/Show.vue` | 50 |
| `src/views/company/menu-setup/surchargers/Trashes.vue` | 105 |
| `src/views/company/menu-setup/surchargers/index.vue` | 113 |
| `src/views/company/menu-setup/surchargers/steps/Form.vue` | 318 |
| `src/views/company/menu-setup/tax-rates/Trashes.vue` | 110 |
| `src/views/company/menu-setup/tax-rates/index.vue` | 347 |
| `src/views/company/notifications/Home.vue` | 9 |
| `src/views/company/notifications/Show.vue` | 173 |
| `src/views/company/notifications/index.vue` | 256 |
| `src/views/company/orders/Home.vue` | 9 |
| `src/views/company/orders/Show.vue` | 168 |
| `src/views/company/orders/index.vue` | 592 |
| `src/views/company/orders/show/ChangeStatus.vue` | 92 |
| `src/views/company/orders/show/CustomerDetails.vue` | 19 |
| `src/views/company/orders/show/Items.vue` | 37 |
| `src/views/company/orders/show/OrderDetails.vue` | 132 |
| `src/views/company/orders/show/OrderStatus.vue` | 73 |
| `src/views/company/orders/show/OrderSummary.vue` | 149 |
| `src/views/company/products/Form.vue` | 422 |
| `src/views/company/products/Home.vue` | 9 |
| `src/views/company/products/Show.vue` | 388 |
| `src/views/company/products/index.vue` | 220 |
| `src/views/company/products/pendingProducts.vue` | 197 |
| `src/views/company/products/rejectedProducts.vue` | 201 |
| `src/views/company/products/show/Items.vue` | 54 |
| `src/views/company/products/show/ItemsDetails/history.vue` | 72 |
| `src/views/company/products/show/ItemsDetails/modifications.vue` | 67 |
| `src/views/company/products/show/ItemsDetails/payment.vue` | 103 |
| `src/views/company/products/show/ItemsDetails/receipt.vue` | 321 |
| `src/views/company/products/show/OrderDetails.vue` | 83 |
| `src/views/company/products/show/ProviderDetails.vue` | 136 |
| `src/views/company/rating-questions/Form.vue` | 79 |
| `src/views/company/rating-questions/Home.vue` | 9 |
| `src/views/company/rating-questions/Show.vue` | 50 |
| `src/views/company/rating-questions/index.vue` | 139 |
| `src/views/company/rating-questions/steps/FacilityDetails.vue` | 161 |
| `src/views/company/reports/Home.vue` | 9 |
| `src/views/company/reports/index.vue` | 155 |
| `src/views/company/roles/Form.vue` | 291 |
| `src/views/company/roles/Home.vue` | 9 |
| `src/views/company/roles/Row.vue` | 107 |
| `src/views/company/roles/index.vue` | 103 |
| `src/views/company/services/Form.vue` | 212 |
| `src/views/company/services/Home.vue` | 9 |
| `src/views/company/services/index.vue` | 129 |
| `src/views/company/servicesPage/Home.vue` | 9 |
| `src/views/company/servicesPage/hero/Form.vue` | 152 |
| `src/views/company/shipping/Form.vue` | 203 |
| `src/views/company/shipping/Home.vue` | 9 |
| `src/views/company/shipping/index.vue` | 110 |
| `src/views/company/sizes/Form.vue` | 188 |
| `src/views/company/sizes/Home.vue` | 9 |
| `src/views/company/sizes/index.vue` | 109 |
| `src/views/company/sliders/Form.vue` | 210 |
| `src/views/company/sliders/Home.vue` | 9 |
| `src/views/company/sliders/index.vue` | 121 |
| `src/views/company/store-setup/Form.vue` | 322 |
| `src/views/company/store-setup/Home.vue` | 9 |
| `src/views/company/store-setup/POS-waiting-time/index.vue` | 139 |
| `src/views/company/store-setup/Show.vue` | 68 |
| `src/views/company/store-setup/Trashes.vue` | 89 |
| `src/views/company/store-setup/available-order-types/Form.vue` | 368 |
| `src/views/company/store-setup/central-kitchen/index.vue` | 131 |
| `src/views/company/store-setup/dine-in-areas/Home.vue` | 3 |
| `src/views/company/store-setup/dine-in-areas/Trashes.vue` | 165 |
| `src/views/company/store-setup/dine-in-areas/index.vue` | 483 |
| `src/views/company/store-setup/dine-in-areas/tables/Circle.vue` | 190 |
| `src/views/company/store-setup/dine-in-areas/tables/Rectangle.vue` | 100 |
| `src/views/company/store-setup/dine-in-areas/tables/Square.vue` | 121 |
| `src/views/company/store-setup/dine-in-tables/index.vue` | 221 |
| `src/views/company/store-setup/index.vue` | 101 |
| `src/views/company/store-setup/integration-settings/index.vue` | 214 |
| `src/views/company/store-setup/kot-kitchen/Form.vue` | 179 |
| `src/views/company/store-setup/kot-kitchen/Show.vue` | 193 |
| `src/views/company/store-setup/kot-kitchen/Trashes.vue` | 127 |
| `src/views/company/store-setup/kot-kitchen/home.vue` | 9 |
| `src/views/company/store-setup/kot-kitchen/index.vue` | 175 |
| `src/views/company/store-setup/kot-kitchen/steps/FoodItems.vue` | 91 |
| `src/views/company/store-setup/kot-kitchen/steps/GeneralDetails.vue` | 109 |
| `src/views/company/store-setup/list/Home.vue` | 40 |
| `src/views/company/store-setup/list/Subscription.vue` | 269 |
| `src/views/company/store-setup/list/index.vue` | 208 |
| `src/views/company/store-setup/list/subscriptions.vue` | 275 |
| `src/views/company/store-setup/printers/Trashes.vue` | 123 |
| `src/views/company/store-setup/printers/home.vue` | 7 |
| `src/views/company/store-setup/printers/index.vue` | 256 |
| `src/views/company/store-setup/show/Details.vue` | 143 |
| `src/views/company/store-setup/show/Subscription.vue` | 154 |
| `src/views/company/store-setup/table-available/index.vue` | 167 |
| `src/views/company/store-setup/token-screen/index.vue` | 186 |
| `src/views/company/store-setup/work-times/annual-holidays/holidays.vue` | 310 |
| `src/views/company/store-setup/work-times/index.vue` | 432 |
| `src/views/company/store-setup/work-times/indexcopy.vue` | 333 |
| `src/views/company/stories/Home.vue` | 9 |
| `src/views/company/stories/Show.vue` | 385 |
| `src/views/company/stories/index.vue` | 457 |
| `src/views/company/stories/show/Items.vue` | 54 |
| `src/views/company/stories/show/ItemsDetails/history.vue` | 72 |
| `src/views/company/stories/show/ItemsDetails/modifications.vue` | 67 |
| `src/views/company/stories/show/ItemsDetails/payment.vue` | 103 |
| `src/views/company/stories/show/ItemsDetails/receipt.vue` | 321 |
| `src/views/company/stories/show/OrderDetails.vue` | 83 |
| `src/views/company/stories/show/ProviderDetails.vue` | 136 |
| `src/views/company/structure/Form.vue` | 217 |
| `src/views/company/structure/Home.vue` | 9 |
| `src/views/company/structure/index.vue` | 110 |
| `src/views/company/sub-categories/Form.vue` | 89 |
| `src/views/company/sub-categories/Home.vue` | 9 |
| `src/views/company/sub-categories/Show.vue` | 50 |
| `src/views/company/sub-categories/index.vue` | 240 |
| `src/views/company/sub-categories/steps/CategoryDetails.vue` | 182 |
| `src/views/company/themes/Form.vue` | 179 |
| `src/views/company/themes/Home.vue` | 9 |
| `src/views/company/themes/index.vue` | 119 |
| `src/views/company/tickets/Home.vue` | 9 |
| `src/views/company/tickets/Show.vue` | 140 |
| `src/views/company/tickets/index.vue` | 232 |
| `src/views/company/tickets/reasons/Form.vue` | 89 |
| `src/views/company/tickets/reasons/index.vue` | 170 |
| `src/views/company/tickets/show/TicketDetails.vue` | 131 |
| `src/views/company/tickets/show/TicketReplies.vue` | 175 |
| `src/views/company/tickets/types.ts` | 13 |
| `src/views/company/transactions/Form.vue` | 291 |
| `src/views/company/transactions/Home.vue` | 9 |
| `src/views/company/transactions/charge/Form.vue` | 160 |
| `src/views/company/transactions/index.vue` | 413 |
| `src/views/company/transactions/withdrawals/Form.vue` | 194 |
| `src/views/company/un-goals/Form.vue` | 220 |
| `src/views/company/un-goals/Home.vue` | 9 |
| `src/views/company/un-goals/index.vue` | 140 |
| `src/views/company/users/Form.vue` | 291 |
| `src/views/company/users/Home.vue` | 9 |
| `src/views/company/users/Show.vue` | 175 |
| `src/views/company/users/index.vue` | 363 |
| `src/views/company/users/show/UserDetails.vue` | 166 |
| `src/views/company/wholesalers/Form.vue` | 405 |
| `src/views/company/wholesalers/Home.vue` | 9 |
| `src/views/company/wholesalers/Show.vue` | 176 |
| `src/views/company/wholesalers/index.vue` | 333 |
| `src/views/company/wholesalers/requests.vue` | 359 |
| `src/views/company/wholesalers/show/ProviderDetails.vue` | 149 |
| `src/views/company/wholesalers/show/SellerDetails.vue` | 113 |
| `src/views/company/zones/Form.vue` | 256 |
| `src/views/company/zones/Home.vue` | 10 |
| `src/views/company/zones/Trashes.vue` | 160 |
| `src/views/company/zones/index.vue` | 151 |
| `src/views/profile/Account.vue` | 168 |
| `src/views/profile/Password.vue` | 78 |
| `src/views/profile/Provider.vue` | 242 |
| `src/views/profile/index.vue` | 70 |
| `src/views/settings/about/Form.vue` | 115 |
| `src/views/settings/about/Home.vue` | 9 |
| `src/views/settings/about/index.vue` | 112 |
| `src/views/settings/about/steps/Form.vue` | 118 |
| `src/views/settings/cities/Form.vue` | 174 |
| `src/views/settings/cities/Home.vue` | 9 |
| `src/views/settings/cities/index.vue` | 156 |
| `src/views/settings/countries/Form.vue` | 269 |
| `src/views/settings/countries/Home.vue` | 9 |
| `src/views/settings/countries/index.vue` | 163 |
| `src/views/settings/districts/Form.vue` | 173 |
| `src/views/settings/districts/Home.vue` | 9 |
| `src/views/settings/districts/index.vue` | 164 |
| `src/views/settings/index.vue` | 100 |
| `src/views/settings/privacy/Form.vue` | 115 |
| `src/views/settings/privacy/Home.vue` | 9 |
| `src/views/settings/privacy/index.vue` | 112 |
| `src/views/settings/privacy/steps/Form.vue` | 119 |
| `src/views/settings/terms/Form.vue` | 115 |
| `src/views/settings/terms/Home.vue` | 9 |
| `src/views/settings/terms/index.vue` | 114 |
| `src/views/settings/terms/steps/Form.vue` | 117 |
| `src/views/settings/web-settings/index.vue` | 411 |
| `src/vite-env.d.ts` | 9 |
| **total** | **72,138** |

### 7.3 Binary assets (listed, not read)

| Folder | Files |
|---|---|
| `public` | 31 |
| `public/announcements` | 2 |
| `public/food-icons` | 5 |
| `public/icons` | 12 |
| `public/images` | 1 |
| `public/tables` | 5 |
| `src/assets/images` | 10 |
| `src/assets/images/bg` | 6 |
| `src/assets/images/brand` | 8 |
| `src/assets/images/categories` | 1 |
| `src/assets/images/departments` | 4 |
| `src/assets/images/icons` | 68 |
| `src/assets/images/icons/brand` | 9 |
| `src/assets/images/logo` | 1 |
| `src/assets/images/old` | 24 |
| `src/assets/images/sidebar` | 50 |
| `src/assets/images/static` | 1 |
| `src/assets/images/stats` | 31 |
| `src/assets/images/store` | 2 |
| `src/styles/fonts` | 9 |
| `src/styles/fonts/din` | 6 |
| `src/styles/fonts/switzer` | 8 |
| `src/styles/webfonts` | 8 |
| `src/views/company/store-setup/list/@/assets/images/icons` | 1 |
| **total** | **303** (157 svg, 111 png, 3 jpg, 1 gif, 19 ttf, 8 woff2, 4 woff) |
