# FE-8 — Reject reasons: clearing a name on update (S-025)

**Affects:** Vue Admin · **Change size:** none required · **Since:** S-025

| # | When | Before (Laravel) | Now |
|---|---|---|---|
| 1 | `PUT/PATCH /api/dashboard/reject_reason/{id}` with `ar.name` or `en.name` sent as `null` or `""` | **500** server error (the name column is NOT NULL) | **422** `{"status":"fail","data":null,"messages":"<something went wrong, try again>"}`, nothing saved |

Everything else matches Laravel, including:
- Rate-title store answers **201** and reject-reason store answers **200**.
- Updating a missing rate title answers the 422 fail body, not 404.
- The reject-reason delete body is `{"data":null,"status":"success","message":…}`, with data first and a singular `message`.
- Deleting a rate title or reject reason that is in use succeeds: ratings and orders keep their rows, with the link set to null.

## What the dashboard needs to do
Nothing. The cancel-reasons form always sends both names.
