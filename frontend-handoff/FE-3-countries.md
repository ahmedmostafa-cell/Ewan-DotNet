# FE-3 — Countries: four small behaviour changes (S-016)

**Affects:** Vue Admin (countries screens) · **Change size:** none required · **Since:** S-016

All country URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).
These four behaviours differ, each a bug fix:

| # | When | Before (Laravel) | Now | What the admin sees |
|---|---|---|---|---|
| 1 | Deleting a country that still has cities, addresses, users or providers | The country **and all its cities and customers' saved addresses were deleted** by the database cascade | Refused: **422** `{"status":"fail","data":null,"messages":"<something went wrong, try again>"}` — the same body Laravel already returned on a failed delete | The existing error toast; nothing is deleted. An unused country still deletes normally. |
| 2 | Changing a country's phone code would give two live accounts the same code + phone | Allowed (duplicate logins) | Refused and nothing changed: **422** `{"status":"fail","data":null,"message":"dashboard/api.update.fail"}` (CountryRequest's own failure body) | The existing error toast. |
| 3 | Edit form sends `null` for `phone_code`, `continent` or a translation's `name` / `nationality` / `currency` | The value was cleared | The stored value is kept (these fields are required for a country) | Nothing — the old value stays. `short_name`, `phone_number_limit`, `slug` and `area` still clear on `null`. |
| 4 | `phone_number_limit` with a fraction (e.g. `9.5`) | Depended on MySQL mode | Rounded half away from zero (`10`) | — |

## What the dashboard needs to do
Nothing. Optionally, for case 1, show a clearer message ("this country is in use") — the status and body keys are
unchanged, so this is purely cosmetic.

## Also unchanged
Permissions: every countries screen now requires the matching `countries.*` permission (see FE-1).
