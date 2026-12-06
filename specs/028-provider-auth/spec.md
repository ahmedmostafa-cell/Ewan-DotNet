# Feature Specification: Provider auth (S-028)
**Branch**: `p12-provider-auth` · **Created**: 2026-12-06 · **Input**: route manifest S-028 (10 routes), analysis `03-api-provider.md` E01–E10 and §2.A (provider resources).

## Context & ground-check (Laravel origin/release; .NET after S-027)
`Api/Provider/Auth/AuthController` — the client flow's twin, with these differences:
- `first_step_for_register`:
  - `rules()` runs `Country::where(phone_code)->firstOrFail()` on the computed `phone_code`, so a missing/unknown `country_id` answers 404 before any rule.
  - `phone required|numeric|digits:{phone_number_limit}|unique(phone, phone_code)`; email unique; strong-password regex.
  - Creates the user (`provider`, inactive, `register_complete_step` 1) and a profile with `country_id`. No wallet, no SMS.
  - `dev_message` is the code as assigned (a JSON number).
- `edit_number`: any account type. The new code is computed but never saved: `dev_message` is the stored code (a string). Verified accounts → 404.
- `verify`:
  - VerifyRequest looks the account up by phone + computed code first (404).
  - The device is optional.
  - The row is matched on verified_code + `user_type provider` (404).
  - It answers SimpleUserResource, whose `is_pay_his_arrears` is false (`fromUser` authenticates nobody).
- `resend_code`: stores "1111" (no SMS); `dev_message` "1111".
- `login`:
  - LoginRequest: `intval(phone) != 0` picks the phone rules (`digits_between:5,20`, `exists:users,phone`), otherwise email rules.
  - Custom messages: `phone.email` → `api.auth.enter valid email`, `phone.exists` → `api.auth.invalid credentials`.
  - `attempt()` takes the first account of any type with that phone/email: 402 on a wrong password.
  - Branch order:
    1. unverified → 403 with a new code (SMS when enabled);
    2. `register_complete_step != 2` → 403 `complete_your_register` with a usable `token` and the step;
    3. inactive → 403;
    4. banned → 403;
    5. admin/superadmin → HTTP 200 `{status: fail, data: null, message: Trying_to_sign_up_for_admin_account}`;
    6. otherwise success: locale, device firstOrCreate, last_login_at, `provider()->update(only lat/lng/location_description)`, wallet firstOrCreate, then UserResource with `status`/`message` appended.
- `forgot_password` / `reset_password`: provider accounts only (404 otherwise). `data.code` is the string "1111".
- `check_code`: the account is looked up by phone + code first (404). `digits_between:10,23` rejects every 9-digit Saudi number (recorded).
- `second_step_for_register` (auth):
  - Country `firstOrFail` (404 without a `country_id`); providers unique email and phone.
  - Creates the store; syncs `category_provider` with the chosen ids; `updateOrCreate`s a `provider_categories` row for each chosen category's parent.
  - Sets step 2, creates a wallet, mints a token, and answers UserResource.
- `logout`: as the client's.

Resources (§2.A):
- SimpleUser = the client head + `is_pay_his_arrears` + `token`.
- User = head + `token` + `is_pay_his_arrears` + `is_allow_notification` + `categories` + `provider_data`.
  - `categories` and `is_pay_his_arrears` are the AUTH user's.
  - `provider_data` is ProviderResource or null.
- `is_pay_his_arrears` = `!(wallet.balance <= setting('min_provider_wallet'))` under PHP 8 loose comparison.

**.NET (exists vs missing)**:
- Exists:
  - `User` (merged profile).
  - `Provider` (one per user, `RegisterCompleteStep` default 1, `IsOpen` default true).
  - `ProviderCategory` (one table, roots = mains).
  - `ProviderLinks`, `Wallet` (one per user), `Device`.
  - The S-026/S-027 helpers (`ClientAuthInput`, `ClientDevices`, `UserHead`), `CategoryEndpoints.App` (ProviderCategoryResource), `ISettings`.
- Missing:
  - The 10 routes, the provider resources and the arrears rule.
  - The validator's `digits` rule and FormRequest `messages()` overrides.
  - PHP `intval`.

**Scope: extend-only** (no new tables; no migration — the schema already carries every column).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: Laravel keeps `register_complete_step` on `users`; the new schema keeps it on `providers`. Step 1 creates no store. → **Decision 1: the step is derived.**
  - An account with a store has its `RegisterCompleteStep`; one without has step 1 (Laravel's column default).
  - first_step creates the user only; second_step creates the store at step 2.
  - Clients and staff have no store, so provider login answers them 403 `complete_your_register` with step 1, exactly as Laravel does with their default column value.
- Q: second_step called twice. Laravel's `provider()->create` would add a second store row, but its unique email/phone rules already reject an identical repeat (recorded). → **Decision 2: one store per account** (the existing unique index). A repeat with new store data updates the store in place. The wallet is created only when missing (one per account).
- Q: The simulation seeder writes `RegisterCompleteStep = 3`, a value nothing produces. → **Decision 3: 2**, Laravel's "complete" value, so seeded providers can log in.
- Q: login without `locale` writes NULL in Laravel. → S-026 decision 1 holds: the account keeps its locale.
- Q: Categories on the one-table schema (R-01). → **Decision 4:** the chosen ids replace the previous choice (`category_provider` sync), and every parent link stays (`provider_categories` updateOrCreate never removes one). A root row is a parent link; any other row is a chosen category.
- Q: Laravel's `dd()` in verify/second_step catch blocks. → No reachable exception source remains (validation precedes every write; uniqueness is checked by rules). Not ported as branches.

## Requirements
- FR-001 Validator `digits:n` rule (non-digits or a wrong length fail; an empty limit admits nothing) and per-request `messages` overrides keyed `<attribute>.<snake rule>`.
- FR-002 10 routes with Laravel's rules, statuses, key order and messages, including the 404s raised before validation.
- FR-003 Login branch order and bodies as above. The incomplete branch mints a usable token. The staff branch answers HTTP 200 `fail`.
- FR-004 second_step: store, categories (decision 4), step 2, wallet, token, UserResource.
- FR-005 Resources: SimpleUser / User / Provider with the auth user's `categories` and `is_pay_his_arrears` (PHP 8 loose comparison).
- FR-006 Decisions 1–3.

## Success criteria
- SC-001 S-028 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002 Coverage gate 100%.
- SC-003 Red demos prove the digits rule, the custom login message, the derived step and the arrears comparison.
