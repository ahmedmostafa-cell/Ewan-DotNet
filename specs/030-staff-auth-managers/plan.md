# Implementation Plan: S-030
| Path | Content |
|---|---|
| `Validation/LaravelValidator.cs` | `confirmed`, `same` (strict), `boolean` (+ `bool`/`int` normalisation) |
| `Persistence/IAppDb.cs` | roles, permission labels/categories/permissions |
| `Features/Staff/StaffFeatures.cs` | login, profile, password, managers (page/all/show/save/active/delete), my permissions, sidebar, users |
| `Compat/Auth/LaravelAuth.cs` | `Mint(user)` (`JWTAuth::fromUser`): a token without switching the request user |
| `Endpoints/Staff/StaffEndpoints.cs` | 16 routes; R-AuthAdmin, R-Admin, R-Role/R-Permission, R-MenuPermission, sidebar |
| `Endpoints/Categories/CategoryEndpoints.cs` | SimpleClientResource printer shared (`SimpleUser`) |
| Goldens `S-030/staff/{auth-profile,superadmin-menu,superadmin-profile,managers}` | recorded from Laravel; own manager accounts; superadmin via `{{jwt:1}}` (user 1 is the superadmin in both seeds); role 2 exists in both and is not the superadmin role |
| Integration `Staff/StaffEndpointTests` | role menu, files, sic unique rules, phone index catch, filters, soft delete, order counts |
