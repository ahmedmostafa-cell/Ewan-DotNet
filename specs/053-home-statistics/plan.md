# Plan: S-053

- `Features/Home/HomeFeatures.cs`: `DashboardStatistics` (18 rows), `ProviderHome` (images, listed variants, balance), `LaravelPeriods` (Carbon's previous week / month in Riyadh time as UTC bounds).
- `Endpoints/Home/HomeEndpoints.cs` (`MapHome`): statistics (staff), provider home (auth), provider reject reasons (no login, `ClientCatalogEndpoints.RejectReasons`).
- One store-image helper: `ClientCatalogEndpoints.StoreImage` now also serves `ProviderAuthEndpoints.ProviderResource` and `DashboardProductEndpoints` (two inline copies removed).
- Golden `S-053/home-statistics`; `HomeEndpointTests` (Trait S053); `LaravelPeriodsTests`.
