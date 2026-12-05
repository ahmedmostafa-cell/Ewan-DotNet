# FE-2 — A deleted account's token is logged out (R-04)

**Affects:** Flutter client app, Vue Admin, Vue Provider · **Change size:** none expected · **Since:** R-04

## What changed
Laravel's user model had no soft-delete, so an account deleted from the dashboard kept working with any token it
already held. The new backend reads users from the new database, where deleted accounts are hidden, so such a token is
now treated as **logged out**: any endpoint that needs a login answers **401** with the existing Ewan
"unauthenticated" body (same shape as an expired or invalid token today).

## What the apps need to do
Nothing new — every app already handles 401 by returning to the login screen. Please confirm that path during QA:
delete a test account from the dashboard while it is logged in on a device, then refresh any screen.

## Not changed
URLs, request fields, response shapes, token format and the login/logout flows are unchanged. Logout still revokes the
token immediately.
