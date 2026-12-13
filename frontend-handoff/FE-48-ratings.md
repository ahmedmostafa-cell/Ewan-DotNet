# FE-48 — Ratings for stores and the dashboard (G-02: B3, B4, B5)

All changes are additive: no key was renamed or removed. `GET client/my_rates` (Flutter) is unchanged.

## Vue Provider — ratings screen (B3)
`GET provider/my_rates` items now end with three more keys:

```json
{
  "id": 41, "provider_product": {…}, "rate_title": {…}, "rate": 4, "review": "…", "created_at": "…",
  "images": [{ "id": 7, "image": "…png", "url": "https://…/images/provider_product_rates/…png" }],
  "user": { "id": 12, "full_name": "Customer name", "avatar": "https://…" },
  "order": { "id": 305 }
}
```

- `images`: the rating's photos, same entries as the client and dashboard rating resources (empty list when none).
- `user`: the customer who rated; **`null` once that account is deleted** — show a placeholder.
- `order`: the order the rated line belongs to (link to the order details).

## Vue Provider — notifications (B5)
New notification type **`new_rate`**, in the database list (`notifications`) and as a push (`data.notify_type`):

- `notify_type: "new_rate"`, `notify_status: null`, **`notify_id` = the rating id**.
- `sender_data`: the customer `{id, full_name, avatar}` (as on order notifications).
- Title «تقييم جديد» / "New rating"; body «قيّم عميل <product> بـ <rate> من 5» / "A customer rated <product> <rate> out of 5.".
- Sent once when a rating is created; a customer changing an existing rating does not send another one.
- **Action:** in `components/notifications/meta.js` map `new_rate` to the ratings screen (today an unknown type falls back to
  `management`). Highlight the rating with `id == notify_id` if the screen can.

## Vue Admin — ratings screen (B4)
`GET dashboard/rates` accepts a star filter and returns the period's figures.

- **Filter:** `rate=4` or `rate[]=4&rate[]=5`. A star *n* matches ratings with `n ≤ rate < n + 1` (a 4.5 rating is a
  four-star one; `5` matches exactly 5). Values that are not whole numbers 1–5 are ignored; if every sent value is invalid
  the page is empty. An absent or empty `rate` (`rate=`) means all stars. Combine freely with `from_date`, `to_date`, `page`.
- **Summary** (new top-level key, after `message`):

```json
"summary": { "total": 4, "average": 3.63, "counts": { "1": 1, "2": 0, "3": 0, "4": 2, "5": 1 } }
```

  It covers the `from_date` / `to_date` window **without** the `rate` filter and does not depend on `page`, so tab badges
  and the distribution keep their numbers while a tab is open. `average` has two decimals (0 when there are no ratings);
  every key `"1"`…`"5"` is always present.
- **Action:** drop the "load every page and filter in the browser" workaround: request one page with `rate` for the
  open tab, read `meta` for paging, and take the tab counts / average from `summary`.
