# Feature Specification: Q-06 — app-facing fixes

**Story:** Q-06 · **Branch:** `q06-app-facing-fixes` (stacked on `q05-staff-auth-fixes`, PR #67) · **Scope:** extend-only,
one migration (`return_items.reject_reason`) · **Input:** `docs/open-points.md` rows F108, F118, F119, F128, F227, F318,
E-45a, DEC-S047-6, DEC-S053-2, Q02-N2, Q04-N2 (split from Q-05, its decision 1); rev 4 §2 ("fix bugs; keep URLs, request
fields and response shapes"); owner delegation 2026-12-09.

## Ground check (exists vs missing)
Laravel `origin/release`; .NET at 79f7633; consumers: Flutter client `release` (`D:/Ewan-Flutter`, client app only),
Vue Admin / Vue Provider `feature/ui-unified-shell`.

| Row | Laravel | .NET before | Consumer |
|---|---|---|---|
| F108 | Client orders paginate but print only `data/status/message/available_status` (`Api/Client/Order/OrderController.php:23-40`); notifications print `links.next`. | Same (`ClientOrderEndpoints.cs:61-73`, 15 rows, no total); notifications print `links.next` (`NotificationEndpoints.cs:34-41`). | Flutter reads `linkss.next` (typo) for orders (`view/orders/bloc/bloc.dart:48,63,77`) and for the first notifications page (`view/notifications/bloc/bloc.dart:27`, then `links.next` `:42`). |
| F118 | `ProviderProductRate::getImagesAttribute` keys images from 1 → JSON object. | `ClientCatalogEndpoints.RatingImages` (`:459-475`) copies it (also `RatingEndpoints.cs:150,192`). | Flutter `models/product_detail_reviews.dart:42-43` maps a list (breaks on an object); Vue Admin `rates/index.vue:129` `Object.values` (either works). |
| F119 | `toFcm` builds `notify_type/status/id` but `pushFcmNotes` sends only `notification` + `data.click_action`. | Same (`FcmPushNotifier.cs:40-55`; `IPushNotifier.PushAsync(title, body, ids)`). | Flutter order screens refresh only when `data.notify_type == "provider"` (`orders.dart:40`, `single_order.dart:54`); tap always opens Notifications (`firebase_notifications.dart:180-185`, front-end only). |
| F128 | `DetailedProviderResource` gets a User: `user_id` 0, `store_name` null. | Hard-coded `("user_id", 0L)`, `("store_name", null)` (`ClientCatalogEndpoints.cs:107-115`). | Flutter `models/provider.dart:60,70` reads both; crash `provider_screen/view.dart:137` `listSub[0]` on a main category without sub-categories (`client/get_categories?provider_id=`). |
| F227 | Provider orders `paginate()` but print no meta. | `ProviderOrderEndpoints.cs:40-52` data + `available_status` only. | Vue Provider `orders/index.vue:139-144` prev/next only, tabs `data.length`; other screens read `meta.total` / `meta.last_page`. |
| F318 | Home counts 9 statuses, not `exit_from_the_store`. | `HomeFeatures.cs:59-64` same. | Vue Admin `Home.vue:166-182` matches rows by `route`, ignores unknown routes; commission block = the last 4 route-less rows. |
| E-45a | `provider_name => $order->provider->store_name` on a User → null. | `ProviderOrderEndpoints.cs:97` `provider_name = ""`; return decisions likewise. | Push and notification text. |
| DEC-S047-6 | `return_order_items.reject_reason` exists; `rejectReturn` never receives the reason. | No column; `ReturnFeatures.cs:188` validates `rejected_reason`, never saved; printed `""`. | No front end sends or shows it today. |
| DEC-S053-2 | Daily earnings `where('created_at', now())`. | `HomeFeatures.cs:86-91` this second only. | Vue Admin hides `daily` ("always empty", `Home.vue:189-191`). |
| Q02-N2 | No filter. | `AccountStanding.Listed()` used only for store list/details; products of a refused store stay in home, category, product page, search, favourites, cart, checkout. | Data simply drops out. |
| Q04-N2 | No VAT or shipping refund. | `OrderMath.ReturnCredit` = price − coupon share; VAT per order on items before the coupon (`OrderMath.Totals`). | Read-only displays. |

Classification: extend-only plus one additive nullable column. Consumer-visible changes are additive fields or content
(FE-38).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (F108):** `client/orders` keeps `data/status/message/available_status` and adds Laravel's paginator keys
  (`links`, `meta`) plus a `linkss` copy of `links`; `notifications` (client and provider lists) adds the same `linkss`
  copy. Reason: the shipped app reads `linkss.next`; additive keys change nothing for other readers. FE-38 asks the app
  to read `links` so `linkss` can go later.
- **Decision 2 (F118):** rating `images` print as a JSON list of the same `{id, image, url}` items in the same order.
  Reason: the app maps a list; Vue Admin's `Object.values` works on both.
- **Decision 3 (F119):** every push carries `notify_type`, `notify_status`, `notify_id` (strings) in FCM `data` (and the
  APNs payload) — the values already stored in the database notification. Tap routing stays front-end (FE-38).
- **Decision 4 (F128):** `client/providers/{id}` prints the store's `user_id` and `store_name`; `client/get_categories`
  with `provider_id` omits main categories left without sub-categories. The crash itself is front-end (FE-38).
- **Decision 5 (F227):** `provider/orders` adds `links` and `meta` (`total`, `last_page`, …) and keeps `available_status`.
- **Decision 6 (F318):** Home adds `exit_from_the_store_orders` among the order rows (before the four route-less money
  rows), route `/orders/show-all?status=exit_from_the_store`, translated title.
- **Decision 7 (E-45a):** order and return push/notification texts get the store's name (`""` only when the store has
  none).
- **Decision 8 (DEC-S047-6):** add `return_items.reject_reason` (nullable `text`, existing rows null — the house mapping for every `RejectReason` column, AppDbContext; the 225-character validation still bounds it); a rejection
  stores `rejected_reason`; the field prints the stored reason or `""`.
- **Decision 9 (DEC-S053-2):** daily earnings = today in Riyadh (start of day → now), like the week and month rows.
- **Decision 10 (Q02-N2):** one filter `OnSale` (the selling store's owner in good standing, as `Listed()`) on every
  client product read: home, category products, price range, product page (404) and its related list, search,
  store-category products (a refused store: 404, as its details page), favourites. Cart and checkout answer as for a
  missing product: add → the 422 `exists` error; update a line → 404; reorder → the caught failure; the cart view leaves
  such lines out (they stay stored until a checkout empties the cart) and checkout buys only the lines the cart shows (none left → `cart_is_empty`).
- **Decision 11 (Q04-N2):** an accepted return also gives back the VAT charged on the returned line (order VAT % × the
  line's price, as VAT was charged on items before the coupon), still capped by captured money. Shipping is not given
  back: it paid for a delivery that took place (Laravel and Q-04 agree). Reason: VAT on goods returned is not owed.
- **Decision 12:** goldens are not edited; differences go to `deltas/Q-06.json`.

## Requirements
FR-1..FR-11 = decisions 1–11. FR-12: every change has a Q06 fact (bug case + legitimate case) and a red-first demo.

## Success criteria
SC-1 build 0 warnings; SC-2 Q06 facts green; SC-3 affected suites green; SC-4 100% coverage on touched classes;
SC-5 goldens green with deltas; SC-6 open-points: 11 rows closed, DEC-Q06 + FE-38 added.
