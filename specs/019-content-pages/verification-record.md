# Verification Record: S-019

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `ContentSlugs` generated SQL read | one nullable `varchar(255)` column |
| Goldens | recorded from Laravel origin/release (`--story S-019`), replayed on .NET | 4 S-019 scenarios (3 kinds' reads/update shape, validation exact) pass; all 27 replays pass |
| Scoped | `Category=S019` | integration 12/12; unit (ContentView) 1/1 |
| Full | unit + contract + integration with coverage | 1238 / 1238 pass (+1 unit added after) |
| Coverage | `tools/coverage-gate.ps1` | PASS — 190 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| P1 | kinds not filtered (shared ids leak) | `Each_kind_lists_latest_first_and_shows_only_its_own_blocks` ×3 |
| P2 | About's `desc` optional | `Validation_follows_each_request_class` |
| P3 | replaced image kept | `Images_are_stored_per_locale_replaced_after_save_and_removed_with_the_block` |
| P4 | dashboard group without the permission gate | `Routes_need_staff_with_the_kinds_permission` ×3 |

## Frontend
No consumer-visible change (Laravel's 422 for a missing id on update is kept).
