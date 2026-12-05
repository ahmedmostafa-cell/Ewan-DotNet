# FE-4 — Cities: two small behaviour changes (S-017)

**Affects:** Vue Admin (cities screens) · **Change size:** none required · **Since:** S-017

All city URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| # | When | Before (Laravel) | Now | What the admin sees |
|---|---|---|---|---|
| 1 | Deleting a city that still has districts, addresses, users, providers or provider coverage | The city **and its districts and customers' saved addresses were deleted** by the database cascade | Refused: **422** `{"status":"fail","data":null,"messages":"<something went wrong, try again>"}` — the body Laravel already used for a failed delete | The existing error toast; nothing is deleted. Unused cities delete normally. |
| 2 | Edit form sends `null` for `country_id`, `is_shipping`, `shipping_price` or a translation's `name` | The column was set to null (or the save failed) | The stored value is kept (required for a city) | Nothing. `short_name`, `postal_code`, `slug` still clear on `null`; a `null` area is ignored as before. |

Unchanged quirks kept for compatibility: the field is spelled `is_shapping` in responses; the city list's `slug` is
always `null` (Laravel never had that column) — the translated slug is in `ar.slug` / `en.slug` of the city detail.
The district list's `short_name` / `postal_code` print `null` until S-018 (districts) adds those columns.

## What the dashboard needs to do
Nothing.
