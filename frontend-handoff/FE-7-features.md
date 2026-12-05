# FE-7 — Features: adding values without a list (S-024)

**Affects:** Vue Admin · **Change size:** none required · **Since:** S-024

| # | When | Before (Laravel) | Now |
|---|---|---|---|
| 1 | `POST /api/dashboard/feature/{id}/values` without a `values` list (or with a non-object item) | **500** server error | **422** `{"status":"fail","data":null,"messages":"<something went wrong, try again>"}` (Laravel's existing failure body) |

Everything else matches Laravel, including: updating a feature **must** send `values` (Laravel answers the same 422 fail
body without it), the list search matches a whole name only, and store answers 200.

## What the dashboard needs to do
Nothing — the dashboard always sends `values`.
