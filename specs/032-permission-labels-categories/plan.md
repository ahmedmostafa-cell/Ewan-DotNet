# Implementation Plan: S-032
| Path | Content |
|---|---|
| `Features/Staff/PermissionCatalogFeatures.cs` | label/category page, all, show, save (store/update), delete (refuse in use) |
| `Endpoints/Staff/PermissionCatalogEndpoints.cs` | 12 routes; label/category resources; category-with-permissions list |
| `Program.cs` | `MapPermissionCatalog()` |
| Goldens `S-032/access/{labels,categories}` | recorded from Laravel; created rows captured from the newest-first lists |
| Integration `Staff/PermissionCatalogEndpointTests` | in-use deletes, partial updates, ordering, missing rows |
| `frontend-handoff/FE-9-permission-catalog-deletes.md` | decision 1 |
