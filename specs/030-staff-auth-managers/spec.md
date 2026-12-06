# Feature Specification: Dashboard staff auth, profile, managers (S-030)
**Branch**: `p14-staff-auth` · **Created**: 2026-12-06 · **Input**: route manifest S-030 (16 routes), analysis `04-api-dashboard.md` §2.1, §2.2, §2.11, §2.13.

## Context & ground-check (Laravel origin/release; .NET after S-029)
- `Auth/AuthController`:
  - `login` (LoginRequest: email `exists` among superadmin/admin users).
  - Answers 403 for a wrong password, an inactive account or a banned one; inactive/banned include the user data.
  - The envelope key is `messages`.
  - `logout` revokes the token.
- `Profile/ProfileController`:
  - `show`: AdminResource.
  - `update` (ProfileRequest):
    - Phone rule falls back to the sent country's code.
    - Phone `unique` is checked against `phone_code = <auth id>` (sic).
    - Email must match `/(.*)@[a-z]*\.com/i`.
    - Answers a raw-key message.
  - `changePassword`: `current_password` with the raw key `dashboard.incorrect_password`; answers "Profile data".
- `Manager/ManagerController`:
  - `index`: 25 per page; ungrouped keyword OR; `active` filters only when truthy.
  - `getManagersWithoutPagination`, `show`.
  - `store` / `update` (ManagerRequest):
    - A truthy `phone_code` reads its country's limit: no such country is a 500.
    - Phone `unique` uses `phone_code = <route manager>` (sic).
    - lat/lng go to the profile and are always written; `location` has no column.
    - The response carries a token minted for the manager.
    - `update` answers 422 for a missing id (findOrFail inside try) and "this_user_not_store" for a non-admin.
  - `active`: a GET that mutates. The reason is required when `is_active == false`. A missing admin answers **200** `status: fail` with the exception message.
  - `destroy`: hard delete; `messages` raw key.
  - `sideBar`: the bare array.
  - `getMyPermissions` / `getMyControlPermissions`: 422 without a role.
- `User/UserController@index`: every client and provider, SimpleClientResource.

**.NET (exists vs missing)**:
- Exists:
  - Users have `account_type` = staff and one `role_id`.
  - Roles, permission labels/categories/permissions and translations.
  - DashboardGate (R-03): `managers.*` and `users.index` are permission routes; login is anonymous; the rest are staff routes.
  - LaravelAuth; the SimpleClientResource printer (S-022).
- Missing:
  - The 16 routes.
  - Validator rules `confirmed`, `same`, `boolean`/`bool`.
  - `IAppDb` role/permission sets.
  - A token mint that keeps the request user.
**Scope: extend-only** (no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: Laravel's `user_type` (superadmin/admin) vs the new `account_type = staff` + role. → **Decision 1:** `user_type` prints `superadmin` for the superadmin role, else `admin`. Managers (`user_type = 'admin'`) = staff without the superadmin role.
- Q: Laravel's superadmin has no role (role null, permission routes 422, sidebar `[]`); the new schema gives it the superadmin role. → **Decision 2: kept as Laravel** — the superadmin role prints null and the menu routes answer as without a role (the Vue admin treats the superadmin specially).
- Q: The managers keyword is an ungrouped OR: clients and providers whose phone/email match leak into the managers list. → **Decision 3: grouped** (managers only). Same wire shape; a privacy fix; golden keywords match managers only.
- Q: `role_id` accepts any role; on the new schema the superadmin role would grant bypass rights. → **Decision 4:** the superadmin role fails `exists` (422 "selected … is invalid").
- Q: The schema's phone uniqueness per (type, code, phone) is stricter than ManagerRequest's sic rule. → **Decision 5:** a collision lands in Laravel's own catch (422 `not_registered_try_again`).
- Q: `destroy` hard-deletes. → S-027 decision 1 applies: soft delete.
- Q: `lat`/`lng` lived on `profiles`. → The user's own `lat`/`lng` columns (R-01), rounded to 4 decimals (FLOAT(8,4)).

## Requirements
- FR-001: All 16 routes match Laravel's rules, statuses, envelopes (`messages` vs `message`), key order and raw-key messages.
- FR-002: Staff resources are R-AuthAdmin (empty strings print null) and R-Admin (role with permissions, token only when minted, `created_at` Y-m-d).
- FR-003: Manager writes cover the phone limit per code, the sic unique rules, the `profile_date` coordinates, the token for the manager, update's 422s, active's 200 fail and soft delete.
- FR-004: The menu routes return role permissions, control permissions and the sidebar tree (labels → categories → side-bar permissions).
- FR-005: Decisions 1–5.

## Success criteria
- SC-001: The S-030 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002: The coverage gate is at 100%.
- SC-003: Red demos prove the superadmin mapping, the refused superadmin role, the grouped keyword and `confirmed`.
