# Verification Record: S-023

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `ColorSizeFields` generated SQL read | 2 `int NOT NULL DEFAULT 0` + 2 nullable text columns |
| Goldens | recorded from Laravel origin/release (`--story S-023`; writes re-recorded after adding `category_ids`) | 3 S-023 scenarios pass; all 38 replays pass |
| Scoped | `Category=S023` | integration 15/15; validator unit 13/13 |
| Full | unit / integration / contract, sequential | 1113 / 139 / 59 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 237 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| Z1 | color-name uniqueness only in English | `Color_writes_follow_color_request` (after the Arabic-only clash) |
| Z2 | size categories appended, not synced | `Sizes_filter_by_category_and_keep_category_links` |
| Z3 | `required_without` ignored | `Required_without_and_distinct` |
| Z4 | dashboard group without the permission gate | `Routes_need_staff_with_the_permission` |

## Frontend
`frontend-handoff/FE-6-colors-sizes-and-201.md`.
