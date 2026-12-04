# Verification Record: R-03

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Scoped | `--filter-trait "Category=R03"` | unit 34/34, integration 3/3 |
| Full | unit / contract / integration | 1086 / 54 / 74 pass |
| Coverage | `tools/coverage-gate.ps1` on unit coverage | no `Authorization`, `Orders` or `DashboardAuthorizationFilter` class below 100% |
| Migration SQL | `dotnet ef migrations script InitialSchema PermissionKeys` | `RENAME COLUMN name TO title`; two nullable `key` columns |
| Catalog | `python docs/dotnet-migration/tools/permission_catalog.py` | 199 entries (184 permission, 14 staff, 1 anonymous), 129 keys; fence = manifest |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| P1 | account type ignored | `Only_active_unbanned_staff_pass_and_superadmin_needs_no_keys` |
| P2 | `index ← update` implication dropped | `Keys_grant_with_laravels_implications(countries.update → countries.index)` |
| P3 | unmapped route allowed | filter + gate fail-closed tests (2) |

## Frontend
`frontend-handoff/FE-1-dashboard-permissions.md` (Vue Admin; no required code change — 403 already routed to `/403`).
