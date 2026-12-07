# Feature Specification: S-046 — dashboard orders (list, show, delete)

**Story:** S-046 · **Branch:** `p30-dashboard-orders` (stacked on S-045) · **Scope:** extend-only (no migration)

## Ground check (exists vs missing)
- Exists: orders, checkouts (`code` = Laravel's `match_order_code`), order loader + printers (S-043..S-045), `OrderQueries`, `OrderMoney`, people printer (`SimpleClientResource` ≡ `SimpleProviderResource`), permissions `orders.index|show|destroy`.
- Missing: the 3 routes, the dashboard `OrderResource`, a safe delete.

Laravel (origin/release): `Api/Dashboard/Order/OrderController@index|show|destroy`, `Dashboard/Order/OrderResource|OrderPriceResource|OrderItemResource`. Walk-through: `docs/dotnet-migration/analysis/04-api-dashboard.md` §2.17 and R-DashOrder. Frontend: Ewan-Vue-Admin `feature/ui-unified-shell` (PR #37) `views/company/orders/index.vue` (bulk delete, `match_order_code` filter, `client`/`provider`), `components/ew/EwGlobalSearch.vue`, `components/ew/charts/orderAnalytics.js` (paged with `from_date`+`to_date`).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** `match_order_code` is the checkout's code (R-01 replaced the column with `checkouts.code`); the filter matches orders of that checkout.
- **Decision 2:** kept from Laravel: filters `pay_type`, `match_order_code`, `status` (exact), `user_id`, `provider_id`; dates only when **both** `from_date` and `to_date` are given (Riyadh days, as S-044); newest first then id; 15 a page with `links`/`meta`; show 404 for a missing or non-numeric id.
- **Decision 3 (money integrity):** Laravel hard-deletes any order. An order with payments, payment allocations, refunds, wallet transactions, vendor ledger entries, cash collections, returns or ratings is **not deleted**: 422 with Laravel's own failure body `{status fail, data null, messages <something_went_wrong>}`. Any other order is deleted with its lines and status history, in one transaction; a still-active order (pending → in_the_way) gives its stock back first; a checkout pointing at it as representative order is unlinked.
- **Decision 5 (security):** Laravel's dashboard order routes answered a **client's** token with any order (no staff check on these routes); .NET keeps the dashboard rule — staff with `orders.*` only (403 otherwise). The golden drops that step; `DashboardOrderEndpointTests` asserts it.
- **Decision 4:** the timeline (five steps) follows S-045 decision 6 (only the client's own steps are `done`); `total_item_price_after_discount` prints 0 as the other order resources.

## Requirements
- FR-1 the 3 routes with Laravel's URIs, permissions, shapes and messages.
- FR-2 golden from Laravel replays; integration tests cover every branch; 100% line + branch.
