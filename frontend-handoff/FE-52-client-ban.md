# FE-52 — Dashboard: see, ban and unban a client (G-06)

Answers front-end ticket B9 (front-end reply of 2026-12-14, frontend item F516). Additive: existing keys and routes are
unchanged.

## New keys on the client screens
`is_ban` (bool) and `ban_reason` (string or `null`) come after the existing keys on:
- `GET /api/dashboard/client` (list items) and `GET /api/dashboard/clients_without_pagination`;
- `GET /api/dashboard/client/{client}` and the answers of `POST`/`PUT client`, `ban` and `unban`.

Other answers that embed a client (orders, products, withdrawals) and the provider list do not carry them.

## Ban
`POST /api/dashboard/client/{client}/ban` with `ban_reason` (required, 3–250 characters).
- 200 `{"data": <client>, "status": "success", "message": "The client was banned"}` (ar «تم حظر العميل»).
- 422 Laravel validation shape (`errors.ban_reason`) when the reason is missing or too short/long.
- 404 when the id is not a client. 403 without the permission.
- Banning a banned client replaces the reason.

## Unban
`POST /api/dashboard/client/{client}/unban` (no body) → 200 with the client (`is_ban: false`, `ban_reason: null`),
message "The client's ban was lifted" (ar «تم رفع الحظر عن العميل»). Unbanning a client who is not banned is also 200.

## Permission
Both routes check the new key **`client.ban`** (permission screen label "Ban or unban Clients" / «حظر وفك حظر العملاء»,
group Users). The super admin has it; the accountant does not. Show the ban action only when the signed-in user's
permissions include `client.ban`.

## Effect in the app
The ban applies from the client's next request: the app gets 403 with `"is_ban": true` and the message
"The account is banned by admin <reason>" (the same answer login already gives). After unban the same session works again.
`is_active` is separate and unchanged by either route.
