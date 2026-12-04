# Tasks: Roles & Permissions (R-03)
Tests tagged `[Trait("Category","R03")]`, written before the code they cover.

## Phase 1 — Setup / schema
- [x] T001 FR-004: `PermissionLabel.Key`, `PermissionCategory.Key`, `PermissionTranslation.Title` in `src/Ewan.Domain/Model/People.cs`; migration `PermissionKeys`; read its SQL
- [x] T002 Catalog generator `docs/dotnet-migration/tools/permission_catalog.py` → `src/Ewan.Application/Authorization/dashboard-permissions.json`

## Phase 2 — US3 catalog
- [x] T003 [US3] Tests `tests/Ewan.UnitTests/Authorization/DashboardAuthorizationTests.cs` (covers every manifest dashboard route; spot checks; HEAD→GET)
- [x] T004 [US3] `src/Ewan.Application/Authorization/DashboardPermissionCatalog.cs`

## Phase 3 — US1/US2 decision + enforcement
- [x] T005 [US2] Tests `tests/Ewan.UnitTests/Authorization/DashboardAuthorizationTests.cs` (rules + gate)
- [x] T006 [US2] `src/Ewan.Application/Authorization/PermissionRules.cs` (also `StaffFacts`, `IStaffDirectory`, `DashboardGate`)
- [x] T007 [US1] Tests `tests/Ewan.UnitTests/Authorization/DashboardAuthorizationFilterTests.cs` (anonymous, staff-only, permitted, refused, unmapped)
- [x] T008 [US1] `src/Ewan.API/Compat/Auth/DashboardAuthorizationFilter.cs` + registration
- [x] T009 [US2] `src/Ewan.Infrastructure/Authorization/StaffDirectory.cs` + DI

## Phase 4 — US4 seed
- [x] T010 [US4] Seeder: permission tree from the catalog; roles admin/accountant/superadmin (`SimulationSeeder.cs`)
- [x] T011 [US4] Integration tests `tests/Ewan.IntegrationTests/Authorization/StaffDirectoryTests.cs` on the seeded DB

## Phase 5 — Polish
- [x] T012 `frontend-handoff/FE-1-dashboard-permissions.md`
- [x] T013 Red demos P1–P3; full suites; verification record; deep review; ship
