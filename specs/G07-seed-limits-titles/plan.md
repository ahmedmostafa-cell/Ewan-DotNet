# Plan: G-07

| File | Change | FR |
|---|---|---|
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs` | `OrderLimit = 5` declared once; used by the listing variants (was a literal 5), the default-catalogue variants (`NewProduct`) and the pending-revision variants. Ratings: keep the old title draw (discarded), draw the stars, `TitleFor(stars)` = title index `5 − stars` clamped to the list. | FR-1, FR-2 |
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.Building.cs` | `LimitNum = OrderLimit` on the building catalogue variants and its listing variants. | FR-1 |
| `tests/Ewan.IntegrationTests/Seeding/SeedLimitsAndTitles.cs`, `SeederTests`, `BuildingCatalogTests` | One G07 fact per catalogue (shared assertions). | FR-3 |
| `frontend-handoff/FE-53-seed-limits-titles.md`, `docs/open-points.md` | Handoff; C17 closed, G-07 delivered (final story). | FR-4 |

## Tests (`Category=G07`)
Per catalogue (default small/42 and building small/42): every `product_variants.limit_num` = 5 and every listing variant 5; ratings exist with 3, 4 and 5 stars and each title is Excellent / Good / Poor for 5 / 4 / 3.

## Verification
Build `--no-incremental` → G07 + R02 (counts and the same-seed reproducibility test stay green: nothing else moved) → unit project (register fence) → format → full contract replay. Red demo R1: mapping reversed → both G07 facts red.
