# FE-38 — App-facing fixes (Q-06)

No URL or field is renamed or removed. What the API now answers differently:

| Route | Change | Answer |
|---|---|---|
| `GET client/orders` | Adds Laravel's paginator keys after the existing ones (QC F108): `links` (`first`, `last`, `prev`, `next`), `meta` (`current_page`, `last_page`, `per_page` 15, `total`, …) and `linkss`, a copy of `links` under the name the client app reads. | 200 `{data, status, message, available_status, links, meta, linkss}` |
| `GET client/notifications`, `GET provider/notifications` | Adds `linkss`, a copy of `links` (QC F108). | 200, keys unchanged plus `linkss` |
| `GET provider/orders` | Adds `links` and `meta` (QC F227): the total and the last page. | 200 `{data, status, message, available_status, links, meta}` |
| Review `images` (`client/products/{id}` reviews; `client/rates*`, `client/my_rates`, `provider/my_rates`, `dashboard/rates*`) | A list `[{id, image, url}, …]`; it was an object keyed `"1"`, `"2"`, … (QC F118). | `[]` when none, unchanged |
| `GET client/providers/{id}` | `user_id` is the store's id and `store_name` its name; they printed `0` and `null` (QC F128). | 200 |
| `GET client/get_categories?provider_id=` | A main category the store has no sub-category in is left out (QC F128). | 200 |
| Push notifications (FCM) | Each push carries `notify_type`, `notify_status` and `notify_id` in its `data` (strings, the same values as the stored notification's) (QC F119). Order and return pushes name the store in their text (E-45a). | Android data still has `click_action` |
| `GET dashboard/statistics` | A new row **"Orders That Left the Store"** / "طلبات خرجت من المتجر" (`/orders/show-all?status=exit_from_the_store`) after "Accepted Orders" (QC F318). "Daily Earnings" is today's (Riyadh) earnings; it was always 0 (DEC-S053-2). | 19 rows (was 18) |
| `POST provider/change_return_status/{id}` (`rejected`) and the return views | The store's `rejected_reason` is kept and printed as the line's `reject_reason` (DEC-S047-6). | `reject_reason` the reason, `""` when none |
| Accepted return | The credit also gives back the VAT charged on the returned line (Q04-N2); `total_price_after_returned` falls by it too. Shipping is not given back. | amounts only |
| Products of a store that is deactivated, banned, awaiting approval or deleted (Q02-N2) | Not on sale: left out of home, category lists, price range, search, related products, favourites and the cart; its product page is 404; adding it to the cart is 422 (`errors.provider_product_detail_id`), changing its cart line 404, reordering it the usual failure; checkout buys only the lines the cart shows (`cart_is_empty` when none). The lines stay in the cart (until a checkout empties it, as before) and show again once the store is back. | existing shapes |

**Flutter client app (`release`):**
1. My Orders and Notifications: page 2 now loads from `linkss.next` (no change needed); `links.next` carries the same URL if the typo is ever fixed.
2. Reviews screen: read `images` as a list.
3. Push tap: route by `data.notify_type` / `notify_id` (e.g. `provider` + an order id → the order screen) instead of always opening Notifications.
4. Store page: a store category with no sub-category is no longer sent, so the first-sub-category read cannot crash.

**Vue Provider (`feature/ui-unified-shell`):**
1. Orders list: show `meta.total` on the tabs and use `meta.last_page` for the pager.
2. Return decision: the rejection reason the store types is now kept and shown back.

**Vue Admin (`feature/ui-unified-shell`):**
1. Home (`dashboard/statistics`): the statistics list has a new row (index 7) and "Daily Earnings" now has a value; render the rows from the answer, not a fixed list.
2. Ratings (`dashboard/rates`): read `images` as a list.
