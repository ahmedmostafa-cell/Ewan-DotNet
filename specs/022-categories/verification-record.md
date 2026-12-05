# Verification Record: S-022

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `CategoryTag` generated SQL read | one nullable `varchar(255)` column |
| Goldens | recorded from Laravel origin/release (`--story S-022`), replayed on .NET | 4 S-022 scenarios (dashboard reads/update shape, validation exact incl. the two custom 422 bodies, app/provider lookups shape) pass; all 35 replays pass |
| Scoped | `Category=S022` | integration 16/16; unit (catalog) 3/3; validator `image`/`mimes` |
| Full | unit / integration / contract, sequential | 1112 / 124 / 56 pass |
| Coverage | `tools/coverage-gate.ps1` | PASS — 225 classes at 100% line and branch |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| G1 | tree never nests children | `Show_counts_leaf_products_and_the_tree_root_and_main_lists_follow_laravel` |
| G2 | `root()` stops one level up | `Root_is_the_child_of_the_top_level_ancestor` |
| G3 | parent = self allowed | the test host crashes (exit 127): the saved self-parent loop recurses forever — the guard prevents exactly this |
| G4 | dashboard group without the permission gate | `Dashboard_routes_need_staff_with_the_category_permission` |

## Frontend
No dashboard change required. Provider routes that crashed in Laravel without a token (`provider/categories`,
`provider/categories/{id}`) now answer 401.
