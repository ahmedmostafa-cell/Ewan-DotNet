# FE-5 — Districts: edits accept partial data; in-use deletes refused (S-018)

**Affects:** Vue Admin (districts screens), provider app (district picker — unchanged) · **Change size:** none required

All district URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| # | When | Before (Laravel) | Now |
|---|---|---|---|
| 1 | Editing a district without resending `city_id`, `ar.name` and `en.name` | **422** — Laravel's request checked `isset($this->districts)` but the route parameter is `{district}`, so edits validated as if creating (recorded: `{"message":"The given data was invalid.","errors":{"city_id":[…required],"ar.name":[…required],"en.name":[…required]}}`) | **200**, only the sent fields change. Requests that worked before still work. |
| 2 | Deleting a district a provider is assigned to | Deleted; the provider's district was set to null | Refused: **422** `{"status":"fail","data":null,"messages":"<something went wrong, try again>"}` |
| 3 | Edit sends `null` for `city_id` or a translation's `name` | Column nulled / save failed | Stored value kept |

The district list (`/api/dashboard/districts`, `/api/dashboard/city/{city}/districts`) now prints the stored
`short_name` and `postal_code` again (they were missing from the new database until this story); `slug` in the list
stays `null` as in Laravel — the translated slug is in `ar.slug`/`en.slug` of the district detail.

## What the dashboard needs to do
Nothing.
