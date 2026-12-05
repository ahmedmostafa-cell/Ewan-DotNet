# FE-6 — Colors & sizes: in-use deletes refused; creates answer 201 (S-023)

**Affects:** Vue Admin · **Change size:** none required · **Since:** S-023

| # | When | Before (Laravel) | Now |
|---|---|---|---|
| 1 | Deleting a color or size used by a product variant | Deleted; the variants kept a dangling color/size | Refused: **422** `{"status":"fail","data":null,"messages":"<something went wrong, try again>"}` (Laravel's existing failure body) |
| 2 | Creating a country, about/terms/privacy block, category, color or size | **201** (Laravel's resource status for a model created in the request) | **201** — the .NET port answered 200 until this fix; now matches Laravel again |

Unused colors/sizes delete normally; a size's category links are removed with it.

## What the dashboard needs to do
Nothing — axios treats any 2xx as success.
