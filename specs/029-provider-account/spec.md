# Feature Specification: Provider account (S-029)
**Branch**: `p13-provider-account` · **Created**: 2026-12-06 · **Input**: route manifest S-029 (11 routes), analysis `03-api-provider.md` E11–E21.

## Context & ground-check (Laravel origin/release; .NET after S-028)
`Api/Provider/User/UserController` (all `auth:api`):
- `update_lang`, `is_allow_notification`, `edit_password`, `verify_phone`, `delete_my_account`: the client controller's rules, writes and bodies (S-027).
- `add_phone`: the client's, but the "used before" check looks at provider accounts.
- `count_of_values`: all notifications (read and unread) and the provider's `pending` orders.
- `GET profile`: UserResource with a new token. `provider_data` is null without a store.
- `POST profile` (EditProfileRequest):
  - The phone is filtered, but `phone_code` is NOT derived (commented out in Laravel). `PhoneNumberByCountry` uses the sent code, else the country's.
  - `unique` email ignores the account. `unique` phone is checked among providers with the sent code, excluding the account.
  - Writes the sent columns; `country_id` only when sent. Avatar via UserObserver (old file deleted). Device firstOrCreate.
- `GET provider_data`: ProviderResource; 500 without a store.
- `POST provider_data` (UpdateProviderDataRequest):
  - `rules()` reads the store (500 without one).
  - `phone_code` = the sent country's code, else the store's.
  - `unique` email/phone ignore the own store.
  - Writes the sent columns plus `phone_code`. Image via ProviderObserver (old file deleted).
  - A non-empty `category_id` replaces every link (category_provider sync + provider_categories deleted and re-created as parents).
  - The response serialises the in-memory model, so a sent `lat`/`lng` prints as sent (string stays string, unrounded) — recorded.

**.NET (exists vs missing)**:
- Exists: the S-027 client account handlers, the S-028 provider resources and `FindProviderStore`, `PhoneChangeRequest`, `Notification`, `Order` (`ProviderUserId`, `Status`).
- Missing: the 11 routes; provider counts; profile and store updates; the raw-coordinate echo; a nullable store for GET profile.

**Scope: extend-only** (no new tables, no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: `delete_my_account` hard-deletes (cascading the store, wallet, products…). → **S-027 decision 1 applies:** soft delete + devices removed. The store and its history stay for accounting.
- Q: A sent null in a NOT NULL column (`full_name`, `phone_code`, `phone` on users; `is_open` on providers). → Laravel's connection is not strict, so MySQL stores `''` / `0`. **Decision 1: reproduced** (`''` and `false`).
- Q: The type-agnostic routes. → **Decision 2: reuse the client handlers.** add_phone takes the account type for its duplicate check.

## Requirements
- FR-001 11 routes with Laravel's rules, statuses, key order and messages (including the 500s without a store).
- FR-002 Profile: the sent columns only, the code-fallback phone rule, the provider-scoped phone uniqueness, avatar replacement, device.
- FR-003 Store: the sent columns plus phone code (sent country, else the store's); image replacement; category replacement on a non-empty list; sent coordinates echoed raw.
- FR-004 Counts: all notifications and pending orders.
- FR-005 Decisions 1–2 and S-027 decision 1.

## Success criteria
- SC-001 S-029 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002 Coverage gate 100%.
- SC-003 Red demos prove the provider-scoped duplicate, the raw coordinate echo, the category replacement and the NOT NULL `''`.
