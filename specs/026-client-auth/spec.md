# Feature Specification: Client auth (S-026)
**Branch**: `p10-client-auth` · **Created**: 2026-12-05 · **Input**: route manifest S-026 (9 routes), analysis `02-api-client.md` §4.1.

## Context & ground-check (Laravel origin/release; .NET after S-025)
`Api/Client/Auth/AuthController` + `Api/Client/Auth/*Request`: `register`, `edit_number`, `verify`, `resend_code`,
`login`, `forgot_password`, `check_code`, `reset_password`, `logout` (auth). Each FormRequest rewrites its input
before validating: `filter_mobile_number` (Arabic/Persian digits → ASCII, one leading 0 dropped) on `phone`
(and `old_phone`), and `phone_code` computed from `country_id` (register, resend, login, forgot, check, reset; verify
and edit_number take the raw input). Bodies are hand-built `response()->json` (login success is a resource +
`additional`), with Laravel's own key order; `dev_message` is a JSON number (register, login 403) or the stored string
(resend `"1111"`, edit_number). Login: credentials are the phone or the email only (no `phone_code`, no `user_type`);
402 on failure; 403 for non-client, unverified (`is_verify`, new code), inactive, banned (`:ban_reason`).
`reset_password` with a code that matches neither branch changes nothing and answers success. `verify`'s exception
path is a `dd()` (500). SMS (`send_sms`, OurSMS) is sent by edit_number, resend_code, forgot_password, and by login
only when `use_sms_service = enable`; failures are caught → 422 (edit_number rolls back).
SimpleUserResource: `id, full_name, email, phone_code, phone, avatar, country (client CountryResource), token (when
minted), is_allow_notification`.

**.NET (exists vs missing)**: exists — `User` (merged profile: country, avatar, locale, codes, last_login_at),
`Device`, `Wallet`, `Favourite`, `Cart`/`CartItem` → `ProviderListingVariant`, `LaravelAuth.Login/LogoutAsync`,
`ISmsSender` (OurSMS), `ISettings`, `LaravelPasswordHasher`, validator, client `CountryResources.App`. Missing — the 9
routes and handlers; validator rules `regex` (pattern keeps its commas), `required_with`, `PhoneNumberByCountry`
(966: 9 digits; 20: 10 digits, no leading 0; else 8–15); client `lat/lng/location_description` on `users` (migration
`ClientLocation`). **Scope: hybrid.**

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: Login without `locale` — Laravel writes `users.locale = NULL`. → **Decision 1: keep the account's locale.** The new
  column is non-null (default `en`, like Laravel's default); NULL would make later notifications pick no language.
  No app reads the value back from login, so no response changes.
- Q: `devices.device_token` is unique on the new schema; Laravel's `firstOrCreate` per user allowed one token on two
  accounts (a phone shared or re-logged by another account) → here a 500. → **Decision 2: the token's row moves to
  the account that just logged in/verified** (type updated). Pushes then reach the account using the phone, not both.
- Q: Guest cart merge — Laravel uses `carts.provider_id`; the new cart has none. → Provider = the provider of the
  cart's first item; an empty cart has none. Same rules otherwise (merge when the user's cart is empty/same provider,
  quantities summed and capped at the listing variant stock; the guest cart is always deleted).
- Q: `dev_message` / `data.code` expose the OTP (R-08). → **Reproduce** (approved design rule 2); R-08 stays an owner
  escalation, unchanged.
- Q: Register avatar → stored as `users.avatar_file` (new schema), not an `app_media` row; the resource prints the same URL.
- Q: The two legacy S-026 scenarios (`forgot-sms`, `login-phone-ok`) log in/reset a user only the old recorder seed has
  (500000003). → **Rewritten to register their own account first and re-recorded from Laravel** (same names and
  purpose; the S-012 SMS parity test now reads the re-recorded step 1, `dests=966512350001`).

## Requirements
- FR-001 Validator: `regex` (PCRE delimiters/flags, commas kept), `required_with` (implicit), `phone_number_by_country`.
- FR-002 Migration `ClientLocation` (nullable `lat`, `lng` double, `location_description` text; 4 decimals kept on write).
- FR-003 9 routes with Laravel's input rewrites, rules, statuses, bodies (key order, number vs string `dev_message`).
- FR-004 Codes: 1111, or random 1111–9999 when SMS is enabled; resend stores `"1111"`; edit_number keeps the stored code.
- FR-005 Verify/login: device firstOrCreate (decision 2), token minted, guest favourites + cart merged; login wallet
  firstOrCreate, `last_login_at`, locale (decision 1).
- FR-006 Logout: device row deleted when it matches, `last_login_at` null, token revoked (401 afterwards).
- FR-007 Register/edit_number failures roll back and answer Laravel's 422 fail body.

## Success criteria
- SC-001 S-026 goldens (recorded from Laravel) and every earlier replay pass. SC-002 Coverage gate 100%.
- SC-003 Red demos prove the number-vs-string `dev_message`, the 402 failure, the regex comma handling and the
  reset-password "no branch" success.
