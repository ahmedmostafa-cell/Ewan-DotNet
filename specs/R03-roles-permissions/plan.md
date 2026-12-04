# Implementation Plan: Roles & Permissions (R-03)

## Structure
| Path | Content |
|---|---|
| `docs/dotnet-migration/tools/permission_catalog.py` | generates the catalog from the route manifest (FR-001 rule) |
| `src/Ewan.Application/Authorization/dashboard-permissions.json` | generated catalog (embedded resource) |
| `src/Ewan.Application/Authorization/DashboardPermissionCatalog.cs` | loads the catalog; lookup by method + route pattern |
| `src/Ewan.Application/Authorization/PermissionRules.cs` | FR-002 pure decision incl. implications (100% gate) |
| `src/Ewan.Application/Authorization/PermissionRules.cs` (`IStaffDirectory`, `DashboardGate`) | staff facts port and the gate |
| `src/Ewan.Infrastructure/Authorization/StaffDirectory.cs` | over `AppDbContext` |
| `src/Ewan.API/Compat/Auth/DashboardAuthorizationFilter.cs` | endpoint filter + `MapDashboard()` group helper |
| `src/Ewan.Domain/Model/People.cs` + migration `PermissionKeys` | FR-004 |
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs` | FR-005 |
| `frontend-handoff/FE-1-dashboard-permissions.md` | FR-006 |

## Design notes
- Lookup key: HTTP method (HEAD → GET) + the endpoint's route pattern text as Laravel writes it
  (`/api/dashboard/countries/{country}`); Phase P endpoints use Laravel's URIs, so the pattern matches the manifest.
- The filter uses `LaravelAuth.RequireUserAsync` (401 as today when unauthenticated), then `IStaffDirectory`, then
  `PermissionRules`. Anonymous entries skip both.
- Identity still reads the legacy users table until R-04; staff facts come from the new schema by the same id.
