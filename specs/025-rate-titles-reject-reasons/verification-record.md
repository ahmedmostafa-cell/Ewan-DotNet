# Verification Record: S-025

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean, after one fix: `using` order in `Program.cs` (no code change) |
| Migration | `dotnet ef migrations script FeatureFields RejectReasonFields` read | `type` → NULL allowed; `category_id bigint NULL` + index + FK (RESTRICT, categories are soft-deleted); translation `desc text NULL` |
| Goldens | recorded from Laravel origin/release (`--story S-025`) | statuses as predicted: rate writes 201,200,422(fail),422,422,422,422,200,404,200,200; reject writes 200×5,422×3,404,200,404,200,200 |
| Replays + gates | `Category=S003` + `Category=S005` (contract) | 62/62, including the 4 new S-025 scenarios, the traceability matrix and the route-table gate |
| Scoped | `Category=S025` | integration 14/14 |
| Full | unit / integration / contract, sequential | 1342 / 1342 pass, 0 failed, 0 skipped |
| Coverage | `tools/coverage-gate.ps1` | PASS — 262 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| R1 | rate-title store answers 200 | `Rate_titles_store_201_update_200_and_delete_keeps_ratings` (201 expected) |
| R2 | rate-title update of a missing id → 404 | same test (422 fail body expected) |
| R3 | reject-reason keyword without `%…%` | `Lists_search_substrings_newest_first_and_all_is_id_order` |
| R4 | reject-reason delete without SET NULL | `Writes_are_partial_nest_the_category_and_delete_keeps_orders` (FK error body) |

Each mutation was restored, the file touched and the build redone. The full run above is on the restored code.

## Corrections to earlier assumptions
- Laravel's English `success_update` text is "update successfully" (measured in the golden), not "updated successfully".
- Pre-existing, logged as a follow-up (deep-review Issue 7): S-016…S-024 look the row up before validating.

## Frontend
`frontend-handoff/FE-8-reject-reason-empty-name.md`.
