# Feature Specification: G-02 — ratings for stores and the dashboard

**Story:** G-02 · **Branch:** `g02-ratings` (from `main` @ 19d6238) · **Scope:** extend-only, no migration ·
**Input:** front-end tickets B3, B4, B5 (`docs/handoff/fe-reply-2026-12-13-triage.md`); rev 4 §2 ("keep URLs, request
fields and response shapes"; additions allowed); owner delegation 2026-12-09.

## Ground check (exists vs missing)
.NET at 19d6238 (`src/Ewan.API/Endpoints/Ratings/RatingEndpoints.cs`, `src/Ewan.Application/Features/Ratings/RatingFeatures.cs`).
Consumers: Vue Provider `feature/ui-unified-shell` (ratings screen F224 on `feature/provider-product-images`; notification
types in `components/notifications/meta.js`: `provider`, `order`, `product_verification`, `management`, unknown → `management`);
Vue Admin ratings screen (loads every page and filters in the browser, ticket B4); Flutter client sends whole stars only
(`view/reviews/views/add_review.dart:138` `allowHalfRating: false`), the API accepts `rate` `numeric|min:1|max:5`.

| Item | .NET before | Gap |
|---|---|---|
| `GET provider/my_rates` (`OwnAsync(true)` → `MyRate`) | All the store's ratings, newest first, not paginated: `id, provider_product {id, name, media}, rate_title, rate, review, created_at`. Shared with `GET client/my_rates`. | No `images`, no rater, no order (B3). |
| Rater / order data | `RatingView` already carries `User` and (dashboard only, `withOrder`) the order summary. Stores already see the client's `{id, full_name, avatar}` as `sender_data` of order notifications (`ClientOrderEndpoints.cs:178`). | — |
| `GET dashboard/rates` (`ListDashboardRatings`) | `from_date` / `to_date` (Riyadh days) and `page` (15). | No star filter, no period summary (B4). |
| `POST client/rates` (`StoreRating`) | Creates, or replaces the user's earlier rating of the same order line (S-048 decision 2); recomputes `rate_avg`. No notification. | Store not told (B5). |
| Notification plumbing | `INotificationWriter.WriteAsync(type, userId, dataJson)`, `IPushNotifier.PushAsync(title, body, ids, PushData.Of(type, status, id))`, written from the API layer (pattern: `ClientOrderEndpoints.cs:175-182`). | — |
| Goldens | `S-048/ratings` records `client/rates` (7 calls, with `sideEffects`), `provider/my_rates` (3), `dashboard/rates` (6). | Additive keys and the new notification change recorded output → `deltas/G-02.json`. |

Classification: **extend-only** (two response additions, one filter, one side effect; new translation keys; no schema change).

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (B3 fields):** `provider/my_rates` items add `images` (same list as the client and dashboard rating
  resources, `ClientCatalogEndpoints.RatingImages`), `user` `{id, full_name, avatar}` (null for a deleted rater) and
  `order` `{id}`. `client/my_rates` is unchanged. Reason: the store needs the photos and the order; it already sees the
  client's name and avatar on order notifications, so no new personal data (no phone or e-mail) is exposed.
- **Decision 2 (B4 filter):** `GET dashboard/rates` accepts `rate` as one value or a list (`rate=4`, `rate[]=4&rate[]=5`).
  A star *n* matches ratings with `n ≤ rate < n+1` (5 matches exactly 5). Values that are not whole numbers 1–5 are
  ignored; if `rate` is sent and no value is valid, the page is empty. Reason: the app sends whole stars, the API accepts
  fractions; bucketing by the whole star keeps filter and counts consistent.
- **Decision 3 (B4 summary):** the response adds a top-level `summary` `{total, average, counts: {"1": n, …, "5": n}}` for
  the date window **without** the `rate` filter, so the tabs and the distribution keep their figures while a tab is open.
  `average` is rounded to 2 decimals (0 when there is none), counts use the decision-2 buckets. Existing keys unchanged.
- **Decision 4 (B5 when):** the store is notified when a rating is **created**; replacing an earlier rating of the same line
  (S-048 decision 2) does not notify again. Reason: one notification per rated line, no spam from edits.
- **Decision 5 (B5 what):** database notification type `App\Notifications\Rate\NewRateNotification` for the order's store
  (`rating.ProviderUserId`), data `{sender_data {id, full_name, avatar} of the client, title {ar, en}, body {ar, en},
  notify_type "new_rate", notify_status null, notify_id <rating id>}`, and a push in the store's locale with
  `PushData.Of("new_rate", null, ratingId)`. Texts: title ar «تقييم جديد» / en "New rating"; body ar «قيّم عميل
  :product بـ :rate من 5» / en "A customer rated :product :rate out of 5." (`:product` in the text's locale).
  Front-end: Vue Provider must map `new_rate` to the ratings screen (unknown types fall back to "management") → FE-48.
- **Decision 6:** goldens are not edited; differences go to `tests/Ewan.ContractTests/deltas/G-02.json`.
- **Decision 7 (implementation, 2026-12-13):** the whole-star bucket is declared once as `FLOOR(rate)` (equivalent to
  `n ≤ rate < n+1`) and used by both the filter (`FLOOR(rate) IN (…)`) and the summary counts (one `GROUP BY FLOOR(rate)`
  query). `rate` absent **or empty** (`rate=`) is no filter, so an "all" tab that sends an empty value keeps working; only a
  sent, non-empty `rate` with no valid star empties the page. A store that is deleted (soft) is not notified.
- **Decision 8 (output form):** `summary` is the last top-level key (after `message`); `average` is a JSON number
  (`3.63`), `counts` an object keyed `"1"`…`"5"` (every key present, 0 when none). The rate in the notification text prints
  invariant without trailing zeros (`4`, `4.5`); `:product` is the product's name in the text's locale ("" when the product
  has none). The `provider/my_rates` additions are appended after `created_at` (`images`, `user`, `order`).

## Requirements
- **FR-1** (D1) `provider/my_rates` items add `images`, `user`, `order`; `client/my_rates` unchanged.
- **FR-2** (D2) `dashboard/rates` `rate` filter, scalar or list, whole-star buckets, invalid values ignored, all-invalid → empty.
- **FR-3** (D3) `dashboard/rates` adds `summary` for the date window, independent of `rate` and `page`.
- **FR-4** (D4, D5) a created rating writes the store's database notification and pushes to the store; a replacement does not.
- **FR-5** FE-48 note for the Vue Provider (`new_rate` type, B3 fields, B4 `summary` and `rate`).
- **FR-6** Every change has a G02 test (legitimate + edge case); red-first demos for the filter (filtering logic, owner rule
  2026-12-10) and the notify-once rule.

## Success criteria
- **SC-1** build 0 warnings; format clean.
- **SC-2** G02 facts green (fields, filter scalar/list/invalid/fractional, summary independent of filter and page, notify
  on create only, push data keys).
- **SC-3** S-048 integration tests green.
- **SC-4** 100% line + branch coverage on touched Application classes.
- **SC-5** full contract replay green with `deltas/G-02.json`.
- **SC-6** open-points rows B3, B4, B5 closed; FE-48 written.
