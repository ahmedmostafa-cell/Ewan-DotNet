# Plan: S-044 — client orders

- **Application** `Features/Orders/ClientOrderFeatures.cs`: `ListClientOrders(UserId, Filter)` → page of `ClientOrderSummary` (order, total, first media per line); `ShowClientOrder(Id, UserId)` → `ClientOrderView`; `CancelClientOrder(OrderId, Body, UserId, Locale)` → outcome (view | other-status fail) with the provider/client for notification; `DashboardClientOrders(ClientId, Filter, ViewerId)` → page of `ClientOrderView` + profit.
- **Validation:** `LaravelValidator` with `required_without` (exists) and `exists:reject_reasons,id`.
- **Money:** refunds from `payment_allocations` of captured payments (minus prior refunds), wallet credit by conditional increment, `wallet_transactions` type `charge`.
- **API** `Endpoints/Orders/ClientOrderEndpoints.cs` (+ list, show, cancel) and the dashboard route in the same file (`MapDashboard().RequireLaravelAuth()`); `SimpleOrder` printer; `available_status` block; paginated collection via `LaravelPaginator.ResourceCollection`.
- **Tests:** golden scenario extending S-043's (orders, then list/filter/show/cancel/dashboard); `ClientOrderListEndpointTests` for refunds (wallet multi-store, paid card, unpaid card, cash), races (trigger), filters, dashboard pagination/profit, push.
- No migration.
