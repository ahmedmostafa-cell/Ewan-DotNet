# Plan: S-046

- `OrderPeople` (shared clients/providers printer data, extracted from S-045).
- `Features/Orders/DashboardOrderFeatures.cs`: `ListDashboardOrders`, `ShowDashboardOrder`, `DeleteDashboardOrder` (single-query money check, restock active orders, delete lines + history + order).
- `Endpoints/Orders/DashboardOrderEndpoints.cs`: routes + dashboard `OrderResource` (items without currency/rating; `discount_value`; client + provider; five steps).
- Golden `S-046/dashboard-orders` (seed `full+checkout+media`); `DashboardOrderEndpointTests` (Trait S046).
