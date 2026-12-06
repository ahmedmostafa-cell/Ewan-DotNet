# Implementation Plan: S-033
| Path | Content |
|---|---|
| `Features/People/DashboardPeopleFeatures.cs` | client page/all/show/save/delete; provider page/all/delete; delete_provider_category |
| `Endpoints/People/DashboardPeopleEndpoints.cs` | 10 routes; ClientResource printer; SimpleClientResource via `CategoryEndpoints.SimpleUser` |
| `Program.cs` | `MapDashboardPeople()` |
| `docs/dotnet-migration/route-story-manifest.md`, `docs/traceability/matrix.json` | decision 1 owner moves (S-034/S-044/S-045) |
| Goldens `S-033/people/{clients,providers}` | recorded from Laravel |
| Integration `People/DashboardPeopleEndpointTests` | avatar, kept fields, filters, soft deletes, store filters, parent links |
