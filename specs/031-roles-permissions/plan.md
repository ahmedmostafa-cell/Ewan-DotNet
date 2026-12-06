# Implementation Plan: S-031
| Path | Content |
|---|---|
| `Features/Staff/AccessFeatures.cs` | role page/all/show/save/refuse-delete; permission groups page, all, show, bulk store, update, delete; `AccessViews` (role/permission views shared with S-030) |
| `Features/Staff/StaffFeatures.cs` | staff views built from `AccessViews` |
| `Persistence/IAppDb.cs` | `RolePermissions` |
| `Endpoints/Staff/AccessEndpoints.cs` | 12 routes; `AccessResources.Role/Permission` (shared with the staff routes) |
| Goldens `S-031/access/{roles,permissions}` | recorded from Laravel; created rows captured from the newest-first lists |
| Integration `Staff/AccessEndpointTests` | hidden superadmin role, links, bulk rows, unique routes, delete with links |
