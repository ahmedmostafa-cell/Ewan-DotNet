# Feature Specification: Settings & Help Pages (S-020)
**Branch**: `p05-settings` · **Created**: 2026-12-05 · **Input**: route manifest S-020 (13 routes); S-019 content blocks.

## Context & ground-check (Laravel origin/release; .NET after S-019)
| Route | Laravel |
|---|---|
| `GET /api/{client,provider}/about|terms|policy` | `About|Term|Privacy::orderBy('ordering')->get()` → `{id, title, desc, image (request locale's image URL or null), created_at}` |
| `GET /api/{client,provider}/contact` | settings `lat, lng, description_location, phone, email, whatsapp, ios_link, android_link` + `social{facebook, twitter, instagram, youtube, pinterest, snapchat, tik_tok}` — each `(string) setting(key)` (absent → `""`; `phone` is the first entry of `phones`) |
| `GET /api/client/return_policy` | `setting('return_policy_ar|en')` by request locale, else `""` |
| `POST /api/{client,provider}/contact` | ContactRequest (client: `full_name`, `phone` required; provider: optional) → `Contact::create(validated())` → `{status, data:null, message: api.messages.send_successfully}`; `user_id` forced to the token's user when present; `phone` normalised (Arabic digits → ASCII, leading `0` dropped) |
| `GET /api/dashboard/settings` | `Setting::latest()->paginate(25)` → `{id, key, value (string)}` |
| `POST /api/dashboard/settings` | SettingRequest; `updateOrCreate(key)` per validated key in a transaction; answers the **previously existing** settings refreshed (new keys not listed) with the message key `app/driver.auth.personal_info_added_successfully` (no translation file → the key text) |
.NET: content blocks (S-019), `ISettings` reader (S-012), `Setting`/`Contact` entities. Gaps: `contacts.phone_code`
column missing; evaluator lacks `integer`, `url`, `email`, `max`; `exists` must honour a column parameter.
**Scope: hybrid.**

## User scenarios
- **US1 (P1)** Apps show about/terms/privacy/contact/return-policy content exactly as today.
- **US2 (P1)** Apps send contact messages with today's validation and phone normalisation.
- **US3 (P1)** The dashboard lists and saves settings as today; routes require `settings.*`.

## Requirements
- FR-001 Content lists by kind ordered by `ordering` (ties by id); image = request locale's file URL (`images/{folder}/`) or null.
- FR-002 Contact settings read through `ISettings` semantics (missing → `""`; `phone` = first of `phones`).
- FR-003 Contact store: rules per app; `user_id` from the token when authenticated (validated `exists:users,id`);
  `phone` normalised before validation; `phone_code` `exists:countries,phone_code`; stored with the new column.
- FR-004 Evaluator: `integer` (FILTER_VALIDATE_INT), `url`, `email`, `max`; `exists:table,column`.
- FR-005 Settings store: all validated keys upserted in one transaction; response lists only settings that existed
  before the request, with their new values, in `latest()` order.
- FR-006 Migration `ContactPhoneCode` (`contacts.phone_code`, nullable).

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: A client sends `user_id` without a token? → A: validated (`exists`) and stored, as Laravel does — no behaviour change.
- Q: `url`/`email` exactness? → A: Laravel's `url` regex and `email` (RFC) are approximated with .NET's absolute-URI and
  mail-address parsers; the recorded validation goldens check the common cases.

## Success criteria
Goldens replay; behaviour tests; permission refusals; red demos; coverage gate; 0 warnings.
