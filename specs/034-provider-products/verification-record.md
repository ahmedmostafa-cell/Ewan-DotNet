# Verification Record: S-034 — provider catalogue and listings

**Date:** 2026-12-06 · **Branch:** `p18-provider-products` · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) | **1463/1463 passed**, 0 skipped |
| Coverage gate (full run) | **PASS**: 395 classes in scope at 100% line and branch |
| S-034 golden replays (recorded from Laravel) | passed |
| Red demos R1–R5 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |
| Migration `ProviderListingFlags` | SQL read; existing listings stay active |

## Decisions taken for the owner (please review)
1. A priced variant sent without `product_detail_id` is refused with Laravel's 422 `fail`, because every listing variant sells a product variant (R-01).
2. The colour + size catalogue filter, which always failed with a 500 in Laravel, now works: it filters by `color_ids`, `size_ids` and feature values.
3. A listing or variant with order or rating history cannot be deleted (422 `fail`). Otherwise its cart lines and favourites are deleted with it.
4. A provider can delete only images of their own products; anything else gives 404.
5. The dashboard provider `show`/`store`/`update`/`provider_products` routes moved to S-036 (manifest: S-034 14, S-036 14).
- Search uses the account's first root category as the main category.

## Frontend impact
See `frontend-handoff/FE-10-*.md`: same URLs, fields and shapes; nothing for the apps to change.
