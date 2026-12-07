# Verification Record: S-036 — dashboard products and dashboard provider

**Date:** 2026-12-06 · **Branch:** `p20-dashboard-products` (main merged in, after PR #39) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) | **1478/1478 passed**, 0 skipped |
| Coverage gate (full run) | **PASS**: 425 classes in scope at 100% line and branch |
| S-036 golden replays (recorded from Laravel) | 2/2 passed |
| Red demos R1–R6 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |
| Migration | none (no model change) |

### Gate fixes
- Formatting: `dotnet format whitespace`, plus a manual rewrite of the store-answer block (`page.Items[0] with {...}`).
- `CategoryEndpointTests.Apps_and_providers_see_their_categories` depended on xUnit class order: S-034's childless `Books{n}` root, with null ordering, can sort first. It now asserts that some main category has sub-categories.
- Coverage-driven simplifications: `NeedsVerification` became one expression; the provider phone-code assignments lost unreachable null branches (commented).

## Decisions taken for the owner (please review)
1. The index `keyword` filter is grouped, so it cannot widen the other filters.
2. `sort` is whitelisted; unknown columns sort by id. Laravel passed the value to SQL.
3. A leaf `category_id` filters by itself; `category/{missing}/products` answers an empty list (Laravel answered 500).
4. A variant `features` entry that is not an object prints empty feature data (Laravel answered 500).
5. Updates naming `product_detail_id` update that variant (Laravel answered 422); an `image_id` must belong to the product.
6. The store answer prints the in-memory model, as Laravel does; the row is stored `pending`.
7. A provider store uses `provider_phone` for the store phone; avatar and store image uploads are kept.
8. A provider update without `country_id` keeps phone code and country; a missing provider answers 404 (Laravel answered 500).
9. The `provider_products` keyword filters by name/desc (Laravel's always returned nothing).
10. An update sending `product_details` without `category_ids` is served (Laravel answered 500).

## Frontend impact
See `frontend-handoff/FE-12-dashboard-products.md`: same URLs, fields and shapes; nothing for the dashboard to change.
