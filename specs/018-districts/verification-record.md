# Verification Record: S-018

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `DistrictFields` generated SQL read | 3 nullable `varchar(255)` columns added; nothing else |
| Goldens | recorded from Laravel origin/release (`--story S-018`; update re-recorded alone), replayed on .NET | 4 S-018 scenarios pass; all 23 replays pass |
| Scoped | `Category=S018` | integration 11/11 |
| Full | unit + contract + integration with coverage | 1222 / 1222 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 180 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| D1 | districts listed oldest first | `Provider_lists_a_citys_districts_latest_first` |
| D2 | `city_id` filter ignored | `Dashboard_reads_filter_by_keyword_and_city_and_show_the_new_fields` |
| D3 | updates require every field again (Laravel's bug) | `Store_partial_update_and_null_handling` |
| D4 | dashboard group without the permission gate | `Dashboard_routes_need_staff_with_the_districts_permission` |

## Frontend
`frontend-handoff/FE-5-districts.md` — partial edits accepted; in-use delete refused; nulls keep required fields.
