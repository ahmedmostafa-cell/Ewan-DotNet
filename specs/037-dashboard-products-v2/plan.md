# Implementation Plan: S-037
| Path | Content |
|---|---|
| `Features/Products/DashboardProductFeatures.cs` | `V2` flag on the index query (keyword + code) and save (early findOrFail, family code check, V2 rules, verified store, listing sync, verified-with-revision refusal, revision merge) |
| `Features/Products/RevisionMerge.cs` | `applyChildChangesToParent` with decision 8 (shared with S-038) |
| `Endpoints/Products/DashboardProductEndpoints.cs` | product routes mapped under `/api/dashboard` and `/api/v2/dashboard`; `Failed` takes a message key |
| `docs/dotnet-migration/tools/permission_catalog.py` + `dashboard-permissions.json` | V2 dashboard routes gated with V1 keys (decision 9); unit test updated (216 routes) |
| Golden `S-037/products/dashboard-products-v2` | recorded from Laravel: registration, store, lists, refusals, provider revision, blocked edit, merge, deletes |
| Integration `DashboardProductEndpointTests` (S037) | listing prices, V1/V2 keyword, V2 rules, family code, 403 for providers, merge with files, merge edge cases |
