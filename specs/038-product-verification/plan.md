# Implementation Plan: S-038
| Path | Content |
|---|---|
| `Features/Products/ProductVerificationFeatures.cs` | show (raw rows + diff), stats (Riyadh day), review (validate → findOrFail → status → merge or 422 rollback → notice) |
| `Endpoints/Products/ProductVerificationEndpoints.cs` | raw Eloquent printers (product, user, category with pivot, detail, media, translations); push + database notification; mapped from `MapDashboardProducts` |
| `Compat/Input/RequestInputReader.cs` | `JsonColumn`: Eloquent `json` cast (invalid → null) |
| Golden `S-038/products/product-verification` | recorded from Laravel |
| Integration `DashboardProductEndpointTests` (S038) | raw shapes, every diff branch, verify/reject/merge/notifications, rollback |
