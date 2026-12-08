# Feature Specification: S-053 — dashboard statistics, provider home, provider reject reasons

**Story:** S-053 · **Branch:** `p37-statistics` (stacked on S-052) · **Scope:** extend-only (no migration)

## Ground check (exists vs missing)
- Exists: R-01 `users` (soft-deleted), `products` (soft-deleted; .NET-only revision rows), `orders` (`AppPrice` merged from `order_prices`), `returns` (S-047: an order "item_returned" = it has a return), `product_images`, `provider_listings` / `_variants` (was `provider_product_details`), `wallets`; `FindProviderStore`, `ProviderArrears` (S-020); `ClientCatalogEndpoints.RejectReasons` and `StoreImage`; `ProviderListingHandlers.ImagePath`; the statistics route in `dashboard-permissions.json` (`access: staff`); translations `dashboard.statistics.*` (18) and `api.messages.products|balance|EGP|finance_request`.
- Missing: the 3 routes.

Laravel (origin/release): `routes/api/dashboard.php:144`, `routes/api/provider.php:52-53,128-129`; `Api/Dashboard/Home/HomeController@index` + `StatisticsResource`; `Api/Provider/Home/HomeController@index|getRejectReason`, `Provider/User/SimpleProviderResource`, `Provider/Home/ProductMediaResource`, `Help/RejectReasonResource`. Analysis: `docs/dotnet-migration/analysis/03-api-provider.md` E22, `04-api-dashboard.md` §2.3.

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (reproduced):** statistics = 18 rows in Laravel's order, each `{id: rand(0,999), title, count, route, is_active: 1}`. Users are counted **including soft-deleted accounts** (Laravel's `User` has no soft deletes); products exclude deleted ones and .NET-only revision rows (Laravel edits a product in place). Returned orders = orders with a return.
- **Decision 2 (reproduced, flagged for the owner):** earnings = `SUM(app_price)` of **finished** orders, null without any. `daily` compares `created_at` to the current second (Laravel's `where('created_at', now())`), so it is practically always null; `weekly` = the previous Monday–Sunday week; `monthly` = the previous month **as Carbon's `subMonth()` finds it** (on the 31st after a 30-day month it lands in the current month); `yearly` = the last 365 days; all in Riyadh time. Fixing `daily` to "today" is a one-line change if the owner wants it — the shape stays the same.
- **Decision 3 (reproduced):** provider home = `provider_data` (SimpleProviderResource of the caller's store), `products` (up to 8 images, one per own product — MySQL's non-strict GROUP BY keeps each product's first image — newest first; `count` = listed variants less the images shown, which **can be negative**, or 0 without listings), `balance` (wallet as a float, 0 without one; currency `api.messages.EGP`), `finance_request`. An account without a store (a client's token) gets Laravel's 500.
- **Decision 4 (reproduced):** `provider/reject_reasons` needs no login (Laravel declares it outside the auth group) and is the client's list (`type` filter, newest first).
- **Decision 5 (kept from R-03):** statistics are for staff only (`dashboard-permissions.json`, `access: staff`); Laravel answered any valid token.

## Requirements
- FR-1 the 3 routes with Laravel's URIs, shapes and messages.
- FR-2 golden from Laravel replays; integration tests cover every branch; 100% line + branch.
