# Feature Specification: Q-02 — provider access and scoping

**Story:** Q-02 · **Branch:** `q02-provider-scoping` (from `origin/main` fc54abc) · **Scope:** extend-only (no migration)
**Input:** `docs/open-points.md` rows F201, F214, F218, F203, F311 (manual QC, `docs/qc/`) and escalation E6 (backend
design §4); rev 4 §2 ("fix bugs; keep URLs, request fields and response shapes").

## Ground check (exists vs missing)
Laravel read with `git show origin/release:<path>` (ref 9be73a5); .NET with `grep`/reads on fc54abc; consumers: Vue
Provider `feature/ui-unified-shell` (`git show`), Vue Admin QC docs, Flutter `release`.

| Row | Laravel (origin/release) | .NET before | Consumer |
|---|---|---|---|
| F201 | `Provider/Auth/AuthController@login`: after the password, `register_complete_step != 2` answers 403 `complete_your_register` **with a token** for any account type (staff checked last, clients never); `secondStepForRegister` (`auth:api` only) creates the store for whoever holds the token. `ProviderMiddleware` (type check) exists but no route uses it (`routes/api/provider.php`). | Same: `ProviderAuthHandlers` login checks staff after the step; step 2 has no type check (`ProviderAuthFeatures.cs`). | `views/auth/Login.vue`: a 200 `status: fail` body is shown as a toast and nothing else happens (`isFailBody`); a 403 with `register_complete_step == 1` stores the token and opens `/auth/details`. |
| F214 | `Provider/Product/ProductController@show`: `ProviderProduct::findOrFail($id)` — any store's listing by listing id. | `FindListing`: any listing by id (`ProviderListingFeatures.cs:84`). | `views/company/products/Show.vue` loads `products/{route id}`; every link to it passes a **product** id: global search (`EwGlobalSearch.vue:215`, index built from own products) and the product-verification notification (`notifications/meta.js:10`, `notify_id`). It then loads `own_products/{product_id}`. No other caller (no provider mobile app, design §10 D). |
| F218 | `Provider/Product/OwnProductsController@show` and V2: `Product::findOrFail($id)`. | `FindProduct`: any product (`OwnProductFeatures.cs:168`); update/delete already owner-scoped (S-035 decision 2). | `views/company/products/Form.vue:453` (edit form) and `Show.vue:285` load `own_products/{id}`. |
| F203 | Ban/activation checked only in login; routes use `auth:api` alone. | Same for app routes. **Staff:** no gap — the dashboard gate refuses an inactive or banned staff member on every request (`PermissionRules.Allows`, R-03; the stuck-logout side is F305/Q-05). | Vue Provider: any 403 pushes `/402` (`plugins/axios.ts`); Flutter shows the 403 `message` (`server_gate.dart`). |
| F311 | `Dashboard/Notification/NotificationController@show/destroy`: any admin/superadmin's notification; `readNotification`: any notification. | `TouchStaffNotification`: any staff account's (S-052 decision 3). | Vue Admin opens only its own (`/notifications/show/<id>` from its list); FE-28 describes "own". |
| E6 | `first_step_for_register` sets `is_admin_active_user = 0`, read only by dead code (analysis 00 C12); the store is live at step 2. | No approval: step 2 leaves the account active; client store lists, store search and store page show every store. **Exists:** the dashboard provider form's `is_active` switch (`PUT dashboard/provider/{id}`, S-036; list tabs Active / Inactive, S-033) and login's `account_is_not_activated` answer. **Missing:** nothing — no endpoint or schema change needed. | Vue Admin Providers list: Inactive tab + Activated switch (QC AD6-036, AD6-049). |

Classification: extend-only. Measured: 24 golden scenarios self-register a store and keep using it
(`grep -l second_step_for_register Goldens/**/*.scenario.json`); none sends a client token to provider routes or reads
another store's listing, product or notification.

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (F201 refusal shape):** provider login refuses a non-provider account right after the password check,
  before any token is minted: staff keep Laravel's 200 `{status: fail, data: null, message: Trying_to_sign_up_for_admin_account}`,
  clients get the same shape with a new message `api.auth.not_provider_account` ("This account is not a store account" /
  "هذا الحساب ليس حساب متجر"). Reason: it is the only refusal the portal's login form shows without navigating away; a 403
  would push the error page (F204). Step 2 refuses a non-provider token with the existing 403 body (`HttpStatusException(403)`,
  Laravel's `abort(403)` shape) before validation and writes nothing.
- **Decision 2 (F214 id semantics):** `GET provider/products/{id}` reads `{id}` as a **product id** and answers the
  requesting store's listing of it (lowest listing id), else 404. Reason: every portal link passes a product id and
  `Show.vue` already expects `product_id` back; the listing-id reading showed the wrong product or another store's
  listing. The response shape is unchanged (ProviderProductResource: `id` stays the listing id). A listing id is no
  longer accepted (no mixed reading: the two id spaces overlap).
- **Decision 3 (F218):** `own_products/{id}` (V1 and V2) answers only the store's own products; another store's is the
  standard 404. Show.vue already treats that 404 as "not one of this provider's own products".
- **Decision 4 (F203):** one rule, `AccountStanding.Of(user)`, used by both logins and by the `auth:api` filter: an
  inactive or banned **client or provider** gets login's 403 body (`account_is_not_activated` / `account_banned_by_admin`,
  `is_active`, `is_ban`) on every authenticated request; the logout routes stay open so a refused account can sign out.
  Staff are untouched here (already refused per request by the R-03 gate). Routes with optional auth (catalogue, carts)
  keep treating the token as a signed-in user — they expose nothing of the account.
- **Decision 5 (F311):** show / read / delete take only the caller's own notification (404 otherwise), as FE-28 already
  tells the front end; this supersedes S-052 decision 3.
- **Decision 6 (E6, escalation decided by the owner's delegation):** a store finishing self-registration (step 2's
  first completion) is created **inactive**. Until an admin switches it on in the provider form (`is_active = 1` on the
  existing `PUT dashboard/provider/{id}`; it shows under the Inactive tab), login answers `account_is_not_activated`,
  its token is refused (decision 4) and clients do not see it: `client/providers`, `client/products/search?type=provider`
  and `client/providers/{id}` list only stores whose account is active and not banned. Re-running step 2 later leaves the
  account as it is. Seeded and dashboard-created stores are unaffected. Why `is_active` and not a new flag: it is the
  activation the dashboard already offers, so no endpoint, schema or admin-UI change is needed; a pending store cannot
  sign in, so it cannot list products either, and the store lists are its only client exposure. Products of a store an
  admin later deactivates or bans stay listed — a separate, pre-existing gap (new row Q02-N2).
- **Decision 7 (goldens):** no recorded response was edited. The 24 scenarios that self-register a store gain one step
  right after the first successful step 2: the admin approval (`PUT dashboard/provider/{{uid}}` `{is_active: 1,
  country_id: 1, category_ids: [2]}` with `{{jwt:1}}`), valid on both runtimes; S-034 `products` reads the details by `{{pid}}` (the
  product id the portal sends) instead of the listing id. The approval sends `country_id: 1` too: Laravel's
  `ProviderRequest` otherwise nulls the account's `phone_code`. All 24 were re-recorded from Laravel; Q-01's deltas on the
  shifted S-028/S-029 steps were renumbered; fifteen measured differences are registered in `deltas/Q-02.json` (the approval
  answer's seed `country` under the `data.country` exact path ×3; S-035's catalogue-product show 200 → 404: status, body
  status and message, steps 9 and 10, ×2 scenarios).
- **Decision 8 (traceability):** as Q-01, the `branch:Q-02:*` rows are owned by the route stories (S-028, S-033/S-039,
  S-034, S-035, S-052, S-009 for the guard); Q-02 is marked delivered in `docs/open-points.md`.

## Requirements
- FR-1 provider login refuses client and staff accounts before the register token (decision 1); step 2 refuses them (403).
- FR-2 `provider/products/{id}` = own listing of product `{id}` (decision 2); `own_products/{id}` = own product (decision 3).
- FR-3 inactive or banned clients and providers are refused on every `auth:api` request except logout (decision 4).
- FR-4 staff notification show / read / delete: own only (decision 5).
- FR-5 a self-registered store is inactive until approved; inactive or banned stores are not listed to clients (decision 6).
- FR-6 integration tests Trait `Q02` per fix (refused + legitimate case); red-first demo per fix; goldens replay; FE-34.

## Success criteria
- SC-1 F201: a client signing in to the portal sees a refusal message and cannot become a store.
- SC-2 F214/F218: a provider sees only its own listing/product; its own still opens.
- SC-3 F203: a provider or client banned or deactivated mid-session is refused on the next request; logout works.
- SC-4 F311: another staff member's notification is 404 and untouched; one's own still opens, reads, deletes.
- SC-5 E6: a new store is invisible and signed out until the admin activates it; then it signs in and is listed.
