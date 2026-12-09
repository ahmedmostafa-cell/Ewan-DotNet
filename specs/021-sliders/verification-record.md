# Verification Record: S-021

| Gate | Command | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Migration | `SliderSlugs` generated SQL read | `ALTER TABLE slider_translations ADD slug varchar(255) NULL` only |
| Goldens | recorded from Laravel origin/release (`--scenario …/S-021/dashboard-sliders/sliders.scenario.json`), replayed on .NET | 17-step scenario replays; contract suite (`Category=S003` + `S005`) 108/109 before the matrix evidence was added, the 1 being `MatrixTests` (rows had no evidence yet) — fixed |
| Scoped | `Category=S021` | integration 16/16; unit (`SliderJsonTests`) 13/13 |
| Coverage | S021 unit + integration, merged Cobertura | every `Ewan.Application.Features.Sliders` class and `DashboardProductsByIds` 100% line and branch; no Compat change |
| CI | full suite + `tools/coverage-gate.ps1` | see PR checks |

## Red-first demos (`evidence/red/`)
| Demo | Mutation | Red |
|---|---|---|
| P1 | V2 verified-products check disabled | `V2_refuses_products_that_are_not_verified_and_updates_with_the_store_rules` |
| P2 | v1 update does not ignore its own ordering | `Update_switches_the_target_keeps_its_own_ordering_and_replaces_images` |
| P3 | replaced image kept | `Update_switches_the_target_keeps_its_own_ordering_and_replaces_images` |
| P4 | slider group without the permission gate | `Slider_routes_need_staff_with_the_slider_permission` ×8 |

## Deviations (owner decisions)
D2 V2 without `product_ids` saves (Laravel 500) · D6 only MySQL-refused writes become the masked 422.

## Frontend
`frontend-handoff/FE-32-sliders.md` — no contract change; FE permission roots `sliders.*` vs backend `slider.*`.
