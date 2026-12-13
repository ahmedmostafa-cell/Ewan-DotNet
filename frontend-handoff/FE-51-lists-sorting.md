# FE-51 — Provider lists: opt-in pages, oldest first, refusal message (G-05)

Answers front-end tickets D14, D15 and D16 (front-end reply of 2026-12-13). Nothing changes for a request that does not
use the new parameters: the mobile app is unaffected.

## Provider portal — pages on request (D14)
Send `page` (any value; an unreadable one is page 1) and these lists answer in Laravel's paginated shape, 15 items a page:
`data`, `links` (`first`, `last`, `prev`, `next`), `meta` (`current_page`, `from`, `last_page`, `links`, `path`,
`per_page`, `to`, `total`), then the usual keys. Page links keep the other query parameters.

| Route | Paged list | Other keys kept |
|---|---|---|
| `GET /api/provider/categories` (signed in) | the store's main categories, each with its sub-categories, as before | `status`, `message` (null) |
| `GET /api/provider/wallet_transations` | **every** movement, newest first (without `page` it is still the latest four) | `status`, `message`, `balance`, `currency` |
| `GET /api/provider/all_transations` | every movement, newest first | `status`, `message` |

Without `page` all three answer exactly as before. The guest `provider/categories` list and the client wallet routes
(`/api/client/wallet_transations`, `/api/client/all_transations`) never page, even with `page`.

## Provider portal — oldest first (D16)
`sorted=old_to_new` lists oldest first (by creation time, then id) on:
- `GET /api/provider/orders` — with every filter (`status`, `pay_type`, `user_id`, dates) and the page links it already
  has (`links`, `meta`);
- `GET /api/v2/provider/own_products` and `GET /api/provider/own_products`.

Any other `sorted` value (or none) keeps the newest first; `most_popular` / `least_popular` on own products are unchanged.
**Drop the workaround that loads every page and reverses it** — ask for `sorted=old_to_new` and page normally.

## Provider portal — refused status change (D15)
`POST /api/provider/change_status/{order_id}` with a valid status the store may not set (today `client_cancel`) still
answers **200** with `{"status": "fail", "data": null, "message": …}`, now with the reason in `message`:
- en: "The store cannot move the order to this status."
- ar: «لا يمكن للمتجر تغيير الطلب إلى هذه الحالة»

Show `message` when `status` is `fail`. An order that is not the store's or is not in a status the change allows is still
404. **Open question for the Flutter team:** the backend would answer this refusal with 422 once the app confirms it
handles a 422 on `change_status` (recorded as `G05-D15-422` in `docs/open-points.md`).
