# Verification Record: S-020

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `ContactPhoneCode` generated SQL read | one nullable `varchar(255)` column |
| Goldens | recorded from Laravel origin/release (`--story S-020`), replayed on .NET | 4 S-020 scenarios (help pages shape; contact validation + success exact; settings shape; settings validation exact) pass; all 31 replays pass |
| Scoped | `Category=S020` | integration 12/12; unit (PhpInput, validator) pass |
| Full | unit / integration / contract (run sequentially — a parallel run was stopped by the host for low memory) | 1108 / 108 / 52 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 201 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| H1 | help pages ordered by id | `Help_pages_list_one_kind_by_ordering` (after adding a newer block that sorts first) |
| H2 | phone not normalised | `Contact_messages_normalise_the_phone_and_take_the_users_id` |
| H3 | store lists every setting | `Settings_page_and_store_answer_the_previous_settings_refreshed` |
| H4 | dashboard settings without the permission gate | `Settings_need_staff_with_the_settings_permission` |

## Frontend
No consumer-visible change.
