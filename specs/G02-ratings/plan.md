# Plan: G-02 — ratings for stores and the dashboard

Stack and rules as `docs/STORY-LOOP.md`; no schema change, no new route.

## Changes by file

| File | Change | FR |
|---|---|---|
| `src/Ewan.Application/Features/Ratings/RatingFeatures.cs` | `ListOwnRatings` loads order ids for the provider case (the `RatingView` already has `User`; add the order id from `Rating.OrderId`, no summary load needed). `ListDashboardRatings` gains `IReadOnlyList<int>? Stars` (null = not sent); the handler applies the whole-star buckets (`r.Rate >= n && r.Rate < n + 1`, OR-ed) and computes the summary on the date-window query before the star filter: total, average (2 decimals, away from zero; 0 when none), counts per bucket in one grouped query. `DashboardRatingsPage` gains `RatingSummary Summary`. `StoreRating` returns whether the rating was created (`RatingStored(RatingView View, bool Created)`). | FR-1..FR-4 |
| `src/Ewan.API/Endpoints/Ratings/RatingEndpoints.cs` | `DashboardIndex` parses `rate` (a scalar, or a `PhpMap` for `rate[]=`, from `LaravelInput.Get`) into whole stars 1–5 and passes them; adds `summary` (`{"total", "average", "counts": {"1".."5"}}`) after `message`. `MyRate` gets a flag for the provider form: adds `images`, `user` (`{id, full_name, avatar}`, avatar via `ClientOrderEndpoints.Avatar`), `order` (`{id}`). `Store` notifies when `Created` (below). | FR-1..FR-4 |
| Notification (new private `NotifyStoreAsync` in `RatingEndpoints`) | Load the store user; data `{sender_data, title {ar,en}, body {ar,en}, notify_type "new_rate", notify_status null, notify_id}`; `INotificationWriter.WriteAsync("App\\Notifications\\Rate\\NewRateNotification", store, json)`; `IPushNotifier.PushAsync(title, body in store.Locale, [store], PushData.Of("new_rate", null, ratingId))`. Product name from the rating's listing product in each locale. Follow `ClientOrderEndpoints.cs:170-182`. | FR-4 |
| `src/Ewan.Application/Localization/Lang/ar.json`, `en.json` | `api.rates.notifications.new.title` / `.body` (ar and en, decision 5). | FR-4 |
| `tests/Ewan.ContractTests/deltas/G-02.json` | Additive `provider/my_rates` fields, `dashboard/rates` `summary`, `client/rates` notification side effect. Append `G-02` to `active-stories.txt` if the delta mechanism requires it. | SC-5 |
| `frontend-handoff/FE-48-ratings.md` | `new_rate` notification type → ratings screen (`notify_id` = rating id); B3 fields; B4 `rate` / `summary` (drop the load-every-page workaround). | FR-5 |

## Tests (`Category=G02`, new `tests/Ewan.IntegrationTests/Ratings/RatingAdditionsTests.cs`)
1. `provider/my_rates`: rating with 2 images → `images` list of 2, `user.full_name`, `order.id`; deleted rater → `user` null; `client/my_rates` has none of the three keys.
2. `dashboard/rates?rate=5`, `rate[]=4&rate[]=5`, `rate=9` (empty), `rate=abc&rate[]=…` mixes; a 4.5 rating counts under 4.
3. `summary` equals the window's figures whatever `rate` and `page` are; empty window → `{total 0, average 0, counts all 0}`.
4. First `POST client/rates` → one notification row for the store with the decision-5 data and one push with `notify_type new_rate`; a repeat on the same line → no new row, no push.
5. Push text in the store's locale (ar store, en store).

## Red-first demos (`specs/G02-ratings/evidence/red/`)
- R1 drop the upper bound of the bucket (`rate >= n` only) → test 2 fails.
- R2 apply the star filter before the summary → test 3 fails.
- R3 notify on every store (ignore `Created`) → test 4 fails.

## Verification
Build `--no-incremental` (0 warnings) → `Category=G02` → `Category=S048` → unit project → format → full contract replay once.
