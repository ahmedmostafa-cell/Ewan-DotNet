# Plan: S-045

- Extract S-044's restock + refund into `OrderMoney` (shared by client cancel, provider reject/cancel).
- `Features/Orders/ProviderOrderFeatures.cs`: `ListProviderOrders`, `ShowProviderOrder`, `ChangeProviderOrderStatus` (transition table, conditional update, history, refund/restock, ledger), `DashboardProviderOrders`; client `ClientView` for the `client` key.
- `Endpoints/Orders/ProviderOrderEndpoints.cs`: routes, provider `OrderResource`, notifications, the 3 Laravel-500 routes.
- Golden `S-045/provider-orders` (seed `full+checkout+media`); `ProviderOrderEndpointTests` (Trait S045).
