# Feature Specification: Q-01 — phone digit rules

**Story:** Q-01 · **Branch:** `q01-phone-digits` (from `origin/main`) · **Scope:** extend-only (no migration)
**Input:** manual QC (`docs/qc/README.md`, PR #60) findings F104, F200, F212; rev 4 §2 ("fix bugs; keep URLs, request
fields and response shapes").

## Ground check (exists vs missing)
Measured with `git grep -n "digits_between" origin/release -- app` (Laravel) and `grep -rn "digits_between\|phone_number_by_country" src` (.NET).

| Route (owner) | Laravel rule (origin/release) | .NET before | Sign-up rule for the same phone |
|---|---|---|---|
| `POST api/provider/check_code` (S-028) | `Provider/Auth/CheckCodeRequest.php:37` `required\|numeric\|digits_between:10,23\|exists` | same (`ProviderAuthFeatures.cs:442`) | provider step 1: `digits:<country.phone_number_limit>` |
| `POST api/client\|provider/add_phone` (S-027/S-029) | `Client\|Provider/User/AddPhoneRequest.php:27` `required\|digits_between:10,23` | same (`ClientAccountFeatures.cs:236`, one handler for both apps) | client sign-up, edit_number, both profile edits: `PhoneNumberByCountry` |
| `POST api/client\|provider/verify_phone` (S-027/S-029) | `Client/User/VerifyCodeRequest.php:27`, `Provider/User/VerifyCodeRequest.php:28` — same rule | same (shared `PhoneInputAsync`) | as above |
| `POST api/client\|provider/contact` (S-020) | `Client\|Provider/Help/ContactRequest.php:29` `required\|nullable…\|numeric\|digits_between:10,23` | same (`HelpFeatures.cs:49`) | — (not an account phone) |
| `POST api/provider/provider_data` (S-029) | `Provider/User/UpdateProviderDataRequest.php:45` `nullable\|numeric\|digits_between:10,23\|unique` | same (`ProviderAccountFeatures.cs:155`) | provider step 2: `digits:<country.phone_number_limit>` |

- Saudi numbers are 9 digits (`PhoneNumberByCountry` 966 branch; seeds: SA `phone_number_limit` 9, EG 10), so every
  route above refused every Saudi number: a Saudi provider could not finish a password reset (F200), nobody could change
  to or contact with a Saudi number (F104), and the store phone sign-up demanded could not be saved (F212).
- No other `10,23` rule is live: the remaining Laravel hits are commented out (`Provider/ProviderRequest.php:40-51`,
  `Client/User/EditProfileRequest.php:33`). Everything else is `digits_between:8,23` (client auth), `5,20` (login
  identifiers) or a country rule. .NET grep after the fix: no `10,23` left in `src`.
- Consumers: Flutter `release` sends `client/add_phone` / `verify_phone` with `phone` + `phone_code`
  (`update_profile/bloc/events.dart:55,62`) and `client/contact` with `full_name, phone, content, email` — no
  `phone_code` (`contact_us_bloc/events.dart:10-16`); no client-side length check on either. Vue Provider
  (`feature/ui-unified-shell`): password reset posts `check_code` with `code, phone, country_id`
  (`components/auth/CodeStep.vue:97-99`); `profile/Provider.vue` posts `provider_data` and **checks 10–23 digits
  itself** (yup `storePhone`, lines 56-62), sending the phone only when changed. It has no add_phone or contact screen
  (QC F210).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (country rule where the country is known):** each route takes the rule its sign-up applies to the same
  phone, so a number accepted at sign-up is accepted everywhere else and vice versa:
  - `check_code` (provider; the code comes from `country_id`) and `provider_data` (the code from `country_id`, else the
    store's) → `digits:<phone_number_limit>`, provider sign-up's rule. A country without a limit (the admin field is
    optional) falls back to `digits_between:8,23` rather than refusing everything.
  - `add_phone` / `verify_phone` (both apps; `phone_code` is required and must exist) → `numeric|phone_number_by_country:<phone_code>`,
    the rule client sign-up, `edit_number` and both profile edits use. `numeric` replaces the digits-only guard
    `digits_between` gave. A sent code that is not all digits is never spliced into the rule string (it fails `exists`
    anyway and the phone takes the rule's default 8–15 branch).
- **Decision 2 (contact keeps a bound, 8–23):** the contact phone is a reply number, not an account phone; `phone_code` is
  optional, unchecked against the phone, and no app sends it. The 8–23 bound the rest of the API uses removes the false
  refusal without refusing a reachable number from another country.
- **Decision 3 (goldens):** recorded responses are never edited. Steps whose answer changes but nothing after them are
  registered deltas (`deltas/Q-01.json`). The success flows that used 10-digit Saudi numbers (valid for Laravel only) now
  use Egyptian numbers (valid for both) and were re-recorded from Laravel.
- **Decision 4 (traceability):** R-stories are not in `active-stories.txt`, so Q-01 is not either; its `branch:Q-01:*`
  rows are owned by the route's story (S-020/S-027/S-028/S-029, all delivered, so their evidence is checked). Delivery
  is marked in `docs/open-points.md` ("Delivered stories: Q-01"; F104, F200, F212 closed; FE-33 added as an open
  `fe-handoff` row for Z-01).

## Requirements
- FR-1 the five rules above (decisions 1–2); messages are Laravel's for the chosen rule.
- FR-2 a 9-digit Saudi number is accepted on each route; numbers off the country's count, non-numeric input and the
  8–23 bounds are refused (integration tests, Trait `Q01`).
- FR-3 goldens replay with registered deltas only; traceability rows resolve; FE-33 hands the Vue Provider check over.

## Success criteria
- SC-1 F200: a Saudi provider completes forgot → check_code → reset_password.
- SC-2 F104: a Saudi number completes add_phone → verify_phone (both apps) and is accepted by both contact forms.
- SC-3 F212: the store phone saves with the digit count sign-up used.
