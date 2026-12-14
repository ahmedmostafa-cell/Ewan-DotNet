# Feature Specification: G-07 — seed data: order limit on catalogue variants, rating titles from the stars

**Story:** G-07 · **Branch:** `g07-seed-limits-titles` (from `main` after G-06) · **Scope:** extend-only, seed data only, no migration ·
**Input:** front-end ticket C17 (`docs/handoff/fe-reply-2026-12-14-triage.md`); owner delegation 2026-12-09.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| `ProductVariant.LimitNum` (`product_variants.limit_num`, `int?`) | Never set by the seeder: default catalogue `SimulationSeeder.cs` (`NewProduct`, variants), pending revisions (`SimulationSeeder.cs`, revision variants), building catalogue `SimulationSeeder.Building.cs` (`BuildingProduct`). Every seeded row is NULL (ticket: 152 / 152). | C17 part 1 |
| `ProviderListingVariant.LimitNum` | 5 in both catalogues. | none |
| Rating titles | `SeedData.RateTitles` and `building-catalog.json` `rateTitles`: Excellent, Good, Poor (in that order). | — |
| Seeded ratings (`SimulationSeeder.cs`, ratings loop) | `RateTitleId` drawn at random, `Rate` drawn separately (3–5). Ticket: two 4-star ratings titled "Poor". | C17 part 2 |

Classification: **extend-only** (seed data).

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (limit):** every seeded catalogue variant (both catalogues and the pending revisions) gets `LimitNum = 5`, the value its store listing already uses. One constant in the seeder serves the catalogue and the listing variants.
- **Decision 2 (title):** the title follows the stars: 5 → the first title (Excellent), 4 → the second (Good), 3 → the third (Poor); i.e. index `5 − stars`, held inside the title list for a catalogue with fewer titles.
- **Decision 3 (stable seed):** the random draw that used to pick the title is still made and discarded, so every other seeded value, id and path (including `images.csv`) stays exactly as today; only `limit_num` and `rate_title_id` change.
- **Decision 4 (contract):** goldens record Laravel and are seed-agnostic where data differs; any replay difference goes to `deltas/G-07.json`.
- **Decision 5 (register):** G-07 is the final story of the G phase: C17 closes here and no row may stay open.

## Requirements
FR-1 limit (decision 1) · FR-2 title from stars (decisions 2, 3) · FR-3 tests `Category=G07` on both catalogues; red demo for the title mapping (data correctness, cheap) · FR-4 FE-53, open-points C17 closed, G-07 delivered.

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G07 facts green on the default and building catalogues · SC-3 R02 seeder tests green (counts and ids unchanged) · SC-4 full contract replay green · SC-5 register: G-07 delivered, 0 open rows.
