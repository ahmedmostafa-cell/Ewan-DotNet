# Feature Specification: Q-05 — staff, access and auth fixes

**Story:** Q-05 · **Branch:** `q05-staff-auth-fixes` (stacked on `q04-money-correctness`, PR #66) · **Scope:** extend-only
(no migration) · **Input:** `docs/open-points.md` rows F305, F307, F309, F310, F317, F407, F415, E5, E7, Q02-N1, S025-I7;
rev 4 §2 ("fix bugs; keep URLs, request fields and response shapes"); owner delegation 2026-12-09.

## Ground check (exists vs missing)
Laravel `origin/release`; .NET at 18d5494; consumers: Vue Admin / Vue Provider `feature/ui-unified-shell`, Flutter `release`.

| Row | Laravel | .NET before | Consumer |
|---|---|---|---|
| F305 | API dashboard routes only `auth:api`; logout has nothing else (`routes/api/dashboard.php:24-27`). | `PermissionRules.Allows` (`:32-35`) refuses every caller that is not active staff with 403; the catalog marks `dashboard/logout`, `profile`, `update_profile` `access: staff`. A client/provider/deactivated/banned token gets 403 on logout too. | VA `plugins/api.ts:33-37` and VP `plugins/axios.ts:24-30`: 401 → sign out, 403 → `/402` page; `ProfileMenu.vue:70-86` signs out only on success/401 → stuck. |
| F307 | `PermissionRequest`: `back_route_name` plain `string`. | `AccessFeatures.cs:191-194, 246-247` store any string; the gate keys on catalog keys (`StaffDirectory.cs:31`), seeded as `cities.index` etc. | VA `views/company/permissions/routes.js` 51 Laravel-era pairs (`slider/.GET`, `client/*/.PUT`) sent as `back_route_name(s)`. |
| F309 | `RoleController@destroy` `if ($role->users)`: a relation collection is always truthy → always refused. | `AccessEndpoints.cs:70-75` always 422 `has_users`. | VA `roles/index.vue` Deleter / bulk delete. |
| F310 | `ProfileRequest:40` `regex:/(.*)@[a-z]*\.com/i`. | `StaffFeatures.cs:165` same regex. | VA `profile/Account.vue` posts `update_profile`. |
| F317 | `ManagerController:233-248` 422 without role; `:164-197` empty sidebar. | Superadmin role printed null → `MyPermissions` null → 422; `SideBar` `[]` (`StaffFeatures.cs:400-410`). | Not called by VA today (grep). |
| F407 | `SettingRequest:27-44`: no VAT, shipping, e-mail, store links. | `SettingFeatures.cs:43-63` same list; the keys are read by cart/checkout (`vat_percentage`, `shipping_on`, `shipping_price`) and `help/contacts` (`email`, `ios_link`, `android_link`). | VA `web-settings/index.vue:129-130` shows them READ_ONLY; FL `models/contacts.dart:23-26` reads e-mail and links. |
| F415 | Flag only stored/printed (`CategoryRequest:34`, resources). | Same (`CategoryFeatures.cs:89,258-260`); never read. | VP `products/Form.vue` loads `provider/categories`, posts `category_ids[i]` to `own_products`. |
| E5 | Fixed `1111` + codes in `dev_message` / `data.code` (`Client/Auth/AuthController`). | Codes in responses: client `ClientAuthEndpoints.cs:39,47,62,78,91`, provider `ProviderAuthEndpoints.cs:41,47,62,83,104`; fixed `1111` in `ClientAuthFeatures` (resend stores `1111` while the SMS carries another code — a real bug when SMS is on), `ProviderAuthFeatures` (forgot reset always `1111`), `ClientAccountFeatures` (phone change). | No consumer reads `dev_message` / `data.code` (grep FL, VP, VA). |
| E7 | `config/jwt.php` `ttl => null`; no refresh route. | `LaravelJwt.UserClaims` emits no `exp`; decode checks `exp` only when present; revocations kept forever. | All apps: 401 → sign out / login button; none refreshes. |
| Q02-N1 | `ProviderMiddleware` (401 for the wrong type) exists but never registered. | 55 provider mappings use only `RequireLaravelAuth()`: a client token can create own products (verification queue), write `provider_data`, edit its profile. | VP: 401 → sign out. |
| S025-I7 | `update(XRequest $request, $id)` without binding: the FormRequest validates first. | City, District, Color, Size, Feature, Category update handlers look the row up first (404 where Laravel answers 422). Country is right as is (`findOrFail` inside `rules()`); Slider/Content already validate first. | No consumer edits a missing id. |

Classification: extend-only. No schema change. Consumer-visible changes: F305 (401 instead of 403 for non-staff on dashboard
routes), F309 (unused role deletes), F317 (superadmin answers), F407 (additive settings keys), E7 (tokens expire) — FE-37.

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (scope split):** the 22 rows the register gave Q-05 are split: this story takes the 11 staff/access/auth
  rows; the 11 app-facing rows (F108, F118, F119, F128, F227, F318, E-45a, DEC-S047-6, DEC-S053-2, Q02-N2, Q04-N2) move
  to **Q-06**. Reason: one reviewable PR per concern; the register rows are re-pointed, none is dropped.
- **Decision 2 (F305):** `POST /api/dashboard/logout` gets access `authenticated` (any valid token). Every other dashboard
  route answers **401** (the S-009 unauthenticated body) when the caller is not an active, unbanned staff account, and keeps
  **403** for active staff without the permission. Reason: all three apps already sign out on 401, so a wrong or retired
  account is no longer stuck; a permission refusal still reaches the 403 page.
- **Decision 3 (F307):** store/update normalise Laravel-era names to catalog keys (`{res}/.GET` → `{res}.index`,
  `/.POST` → `.store`, `/*/.GET` → `.show`, `/*/.PUT` → `.update`, `/*/.DELETE` → `.destroy`, plus the resource aliases
  the catalog declares) and refuse any name that does not resolve to a catalog key with 422 on that field. Existing rows
  are not rewritten (no data migration); an unresolved stored name simply grants nothing, as today.
- **Decision 4 (F309):** a role is refused (422 `has_users`, unchanged body) only while a user holds it; otherwise it is
  deleted with its permission links and translations; the superadmin role stays hidden (404).
- **Decision 5 (F310):** the profile e-mail rule becomes the manager rule `required|email|unique`.
- **Decision 6 (F317):** the superadmin gets every catalog permission from `get_my_permissions` (the control variant
  filtered as for others) and the full side bar, in the existing shapes.
- **Decision 7 (F407):** settings update accepts `vat_percentage` (`nullable|numeric|between:0,100`), `shipping_on`
  (`nullable|in:<the values cart/checkout read>`), `shipping_price` (`nullable|numeric|min:0`), `email` (`nullable|email`),
  `ios_link` / `android_link` (`nullable|url`); missing keys are created as for the other settings.
- **Decision 8 (F415):** own-product store/update refuse a category whose `provider_add_product` is off (422 on
  `category_ids.N`, the existing `exists` message). `provider/categories` is **not** filtered: Vue Provider also uses it
  for the categories page and the product-list filter (`OwnProductsList.vue:163`, `categories/index.vue:167`), where
  hiding a category would hide products a store already sells. Admin product routes are not gated.
- **Decision 9 (E5):** codes are always random (`RandomNumberGenerator`, 4 digits) and the stored code is the code sent.
  `dev_message` / `data.code` keep their keys and carry the code only when `Otp:ExposeCodes` is true (default true outside
  Production, false in Production); otherwise null. Production must enable SMS (runbook).
- **Decision 10 (E7):** new tokens carry `exp = iat + Jwt:TtlMinutes` (default 43,200 = 30 days); a token without `exp`
  is refused once its `iat` is older than the TTL; a revocation key expires with the token it revokes.
- **Decision 11 (Q02-N1):** authenticated provider groups require a provider account; any other account answers 401 with
  `ProviderMiddleware`'s body; provider logout stays open to any valid token. Client routes are not guarded in this story
  (client tokens are the only ones the app sends; registered as no new row — design §4 class 1 closes with this).
- **Decision 12 (S025-I7):** City, District, Color, Size and Feature update validate before the lookup. Country keeps
  404 (Laravel's own order: `findOrFail` inside `rules()`). Category keeps 404 too: `CategoryRequest:52` dereferences
  `Category::find(id)->parent_id`, so Laravel answers a missing id with a 500 before validating, and its pre-checks need
  the row.
- **Decision 13 (goldens):** recorded goldens are never edited; differences go to `deltas/Q-05.json`.

## Requirements
- FR-1 logout with any valid token; non-active-staff 401, missing permission 403 (decision 2).
- FR-2 permission names resolve to catalog keys or are refused (decision 3).
- FR-3 an unused role deletes; a used one is refused (decision 4).
- FR-4 staff profile accepts any valid e-mail (decision 5).
- FR-5 superadmin permissions and side bar (decision 6).
- FR-6 six more settings editable (decision 7).
- FR-7 `provider_add_product` enforced (decision 8).
- FR-8 random OTP, exposure only by configuration (decision 9).
- FR-9 expiring tokens (decision 10).
- FR-10 provider routes only for provider accounts (decision 11).
- FR-11 validation before lookup in five update handlers (decision 12).

## Success criteria
- SC-1 a client token and a deactivated staff token can log out of the dashboard; on another dashboard route they get 401.
- SC-2 a permission saved as `slider/.GET` grants `sliders.index`; an unknown name is 422.
- SC-3 an unused role is deleted; a role held by a manager is refused.
- SC-4 a superadmin gets non-empty permissions and side bar.
- SC-5 VAT edited from the dashboard changes the cart's VAT.
- SC-6 a category with the flag off cannot be used for an own product.
- SC-7 a resent code verifies with the code that was sent; with exposure off no code appears in any response.
- SC-8 a token past its `exp` is 401.
- SC-9 a client token on a provider route is 401.
- SC-10 a missing id with an invalid body is 422 on the five handlers.
