# Feature Specification: Client account (S-027)
**Branch**: `p11-client-account` · **Created**: 2026-12-06 · **Input**: route manifest S-027 (15 routes), analysis `02-api-client.md` §4.2–4.3.

## Context & ground-check (Laravel origin/release; .NET after S-026)
`Api/Client/User/UserController` (all `auth:api`):
- `update_lang`: `locale required|in:ar,en`.
- `is_allow_notification`: toggle, answers `data.is_allow_notification`.
- `delete_my_account`: hard `$user->delete()`.
- `GET profile`: UserResource with a freshly minted token.
- `POST profile`: EditProfileRequest. `profile_data` is always injected, so `profile()->updateOrCreate` always runs and an absent lat/lng/description becomes NULL. Unknown keys are dropped by `isGuardableColumn` (probed in the analysis). The avatar goes through UserObserver, which deletes the old file. Device `firstOrCreate`. Exceptions answer 422 `something_went_wrong`.
- `edit_password`: closure rule → `api.auth.the_old_password_is_incorrect`.
- `add_phone` / `verify_phone`:
  - `digits_between:10,23` after one leading 0 is dropped, so 9-digit Saudi numbers fail.
  - add_phone: a client already holding the phone answers 422 `phone_used_before`. Otherwise `update_phones.updateOrCreate` with code 1111 (no SMS).
  - verify_phone: an SQL match on phone + code + owner. A match updates the user's phone/code and the profile country (when a country has the code), then deletes the request. No match → 422 `code_not_true`.
- `count_of_values`: sum of quantities in the user's (first) cart, plus the count of all notifications.

`Api/Client/Address/AddressController` (apiResource + `POST addresses/{id}/is_default`):
- AddressRequest: required on store, nullable on update (`route('address')`). `filter_mobile_number` on phone. `PhoneNumberByCountry(phone_code ?: country's code)`.
- `checkAddresses`: `is_default == 1` clears the user's other defaults.
- store answers the unrefreshed created model (coordinates as sent). update answers `refresh()`. is_default answers the updated model.
- destroy answers the remaining list (`latest()`).
- A foreign or missing id → 404 (`firstOrFail`) after the FormRequest has validated.

AddressResource:
- `country` / `city` are resources and print null when missing.
- `lat` / `lng` are null when 0 or null (loose `!=`).
- `desc` is always null (no column; `isGuardableColumn` drops it).
- `is_default` is a bool.

UserResource: SimpleUser head (id … country), then `lat`, `lng`, `location_description` from the profile, then `token`. It has no `is_allow_notification`.

**.NET (exists vs missing)**:
- Exists: `User` (merged profile incl. `lat/lng/location_description` from S-026, `is_allow_notification`, `deleted_at` + query filter), `Address`, `PhoneChangeRequest`, `Notification`, `Cart`/`CartItem`, `Device`, the S-026 helpers (phone normalisation, overlay input, `SimpleUser`, device reassignment), `LaravelPasswordHasher`, `LaravelUploads` / `IPublicDisk`.
- Missing:
  - The 15 routes and their handlers.
  - A validator hook for closure rules (`custom`).
  - The orders → addresses FK, which is RESTRICT here (Laravel: SET NULL).

**Scope: extend-only** (no new tables).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: `delete_my_account` hard-deletes in Laravel (with the developer's own note "use soft delete not force delete"). → **Decision 1: soft delete** (`users.deleted_at`) and remove the user's devices.
  - The query filter frees the phone/email for a new account; login/exists rules and the token stop resolving the user (401 afterwards, as in Laravel); pushes stop.
  - Orders, wallet and ledger rows stay intact for accounting, where Laravel's cascades would have destroyed them.
  - The response is unchanged.
- Q: An order references a deleted address. Laravel's FK is `ON DELETE SET NULL`; the new schema's is RESTRICT (a 500). → **Decision 2: SET NULL** (migration `OrderAddressSetNull`). The order keeps its `address_data` snapshot.
- Q: `count_of_values` reads `$user->cart` (hasOne). → The user's first cart by id. The new schema holds at most one per user.
- Q: A sent `is_default: null` (or `""`) passes `nullable` and reaches the NOT NULL column. → **Measured, not assumed:** Laravel's connection is not strict, so MySQL stores 0 and the route answers 200 with `is_default: false` (golden steps 14 and 20). Reproduced as "null clears the default" (the first draft assumed a 422; the recording corrected it).
- Q: Old avatar files on profile update. → Deleted from the public disk once the new one is stored (UserObserver parity); the stored name is `users.avatar_file`.

## Requirements
- FR-001 Validator `custom` rule: a closure's message goes through `makeReplacements` (rule-object path) and runs in declaration order.
- FR-002 15 routes with Laravel's rules, statuses, key order and messages; validation runs before the 404 lookup.
- FR-003 Profile:
  - Only the sent fields update.
  - Coordinates are always written: absent → NULL, sent → 4 decimals.
  - Avatar replaced (old file deleted).
  - Device reassigned (S-026 decision 2).
  - A new token is minted on GET and POST.
- FR-004 Phones: add (code 1111, no SMS, client-only duplicate check) and verify (SQL code equality, user phone + country updated, request deleted).
- FR-005 Addresses: CRUD + is_default with the `checkAddresses` rule, store/update/is_default response timing (unrefreshed vs refreshed), destroy → list.
- FR-006 Decisions 1–2 (soft delete + devices removed; orders FK SET NULL, migration SQL read).

## Success criteria
- SC-001 S-027 goldens (recorded from Laravel) and every earlier replay pass. SC-002 Coverage gate 100%.
- SC-003 Red demos prove the closure message, the store-vs-update coordinate timing, the null `is_default` clearing the default and the toggle value.
