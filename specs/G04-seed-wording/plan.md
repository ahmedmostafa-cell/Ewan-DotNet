# Plan: G-04

| File | Change | FR |
|---|---|---|
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.cs` | `CatalogueAsync`: compute the parent's flag from its children before creating it (`children.Any(clothing rule)`), leaves `false`. Keep the clothing rule declared once. | FR-1 |
| `src/Ewan.Application/Features/Categories/CategoryExtras.cs` | After finding `first`, take its root (`catalog.Root`/walk to the top); colours = all when root `HaveColor` else []; sizes = chain sizes when root `HaveSize` else []; unchanged when `first` is null. | FR-2 |
| Building catalogue patch (`git apply "D:\Ewan-Laravel\Ewan-Laravel\Front end reply\backend-seeder\backend-seeder\building-catalog-seeder.patch"`) | Then: root-level flags in `Seeding/Catalogs/building-catalog.json` + `CatalogCategory` record, parent row uses them, leaves `false`; translate every Arabic code comment to English; copy package docs to `tools/Ewan.Seeder/catalogs/building/` (README paths updated). | FR-3 |
| `src/Ewan.Application/Localization/Lang/ar.json`, `en.json` | C11 attribute texts; C12 key. | FR-4, FR-5 |
| `src/Ewan.API/Endpoints/Delivery/DeliveryAgentEndpoints.cs` | Refused delete uses the new key. | FR-5 |
| `src/Ewan.Application/Features/Ratings/RateTitleFeatures.cs`, `src/Ewan.API/Endpoints/RateTitles/RateTitleEndpoints.cs` | `RateTitleList(string? Keyword, int Page)`; filter on translations; endpoint passes `input.GetString("keyword")`. | FR-6 |
| `frontend-handoff/FE-50-seed-wording.md`, `docs/open-points.md`, `tests/Ewan.ContractTests/deltas/G-04.json` | Notes, rows, deltas. | FR-8 |

## Tests (`Category=G04`)
1. Seeded demo DB (R02 fixture): every root with clothing children has both flags; no sub-category has a flag; a product saved under a clothing leaf with a colour and size → 200 (was 422).
2. `get_categories_features?categories[]=<leaf of a flagged root>` → colours and sizes; leaf of an unflagged root → both empty; no category → colours as before.
3. Building catalogue: "Paints" root has both flags, no sub-category has any; existing 5 catalogue tests still pass.
4. Validation error for `ar[title]` missing in ar and en → the new attribute texts.
5. Deleting an agent with orders → 422 with the new message (ar, en); without orders → 200.
6. `rate_titles?keyword=` matches Arabic and English titles; no keyword → all.

## Verification
Build `--no-incremental` → G04 → R02 → the category, rate-title and delivery-agent categories → unit project → format → full contract replay. Red demos: R1 (options filter, filtering logic) — drop the root check → test 2 fails; R2 keyword filter removed → test 6 fails.
