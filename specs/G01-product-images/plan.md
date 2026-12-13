# Plan: G-01 — product images survive review

Stack and rules as `docs/STORY-LOOP.md`; no schema change, no new route, one translation key.

## Changes by file

| File | Change | FR |
|---|---|---|
| `src/Ewan.Application/Features/Products/OwnProductFeatures.cs` (`ReviseAsync`, ~547-561) | Remove the `if (images not sent)` guard: always copy the original's product-level images (skipping the size guide when a new one is sent), then `Upload`. Update the XML comments ("copied unless new ones are sent" → "copied, then the sent ones added"). | FR-1 |
| `src/Ewan.Application/Features/Products/RevisionMerge.cs` (`CopyImages`, `Replace`) | Product level: one sync step over options `product` and `size_guide` together — delete original images whose (Option, File) is not in the revision (row + file), copy in revision images whose (Option, File) the original lacks (file read from the revision folder, `Sort` kept), leave matches untouched. Variant level: keep the current replace rule (FR-3). Keep a single `ImagePath` declaration (`ProviderListingHandlers.ImagePath`). | FR-2, FR-3 |
| `src/Ewan.Application/Features/Products/ProviderListingFeatures.cs` (`Handle(DeleteProductImage)`) | Return a result instead of `Unit`: `Refused` when the image is `product` and the product has no other `product` image; otherwise delete it and, when the product (an original) has a pending revision, delete the revision's copy with the same option and file unless that is the revision's last `product` image. | FR-4, FR-5 |
| `src/Ewan.API/Endpoints/Products/ProviderProductEndpoints.cs` (`DeleteImage`) | On `Refused`: `PhpJsonResult` `{"status":"fail","data":null,"message":…}` with 422 (the house fail shape, as `Failed`); success body unchanged (`messages` key kept). | FR-4 |
| `src/Ewan.Application/Localization/Lang/ar.json`, `en.json` | `api.messages.cannot_delete_last_product_image`: ar «لا يمكن حذف آخر صورة للمنتج», en "A product must keep at least one image." | FR-4 |

## Tests
- Integration (`Category=G01`, new class `tests/Ewan.IntegrationTests/Products/ProductImageReviewTests.cs`, D17 isolation):
  1. Verified product with 3 images + size guide; provider PUT with 1 new image → revision holds 4 product images + guide.
  2. Admin verifies → original has 4 product images; the 3 original rows keep their ids and files; old files still return 200.
  3. Same through the V2 admin edit of the revision (`DashboardProductHandlers`).
  4. Provider deletes one copy from the pending revision, admin verifies → original has 2 (that photo removed, file gone).
  5. Price-only edit (control) → 3 product images after approval, ids unchanged.
  6. Last-image delete → 422 + message (ar and en), row and file still there; size guide delete still 200.
  7. Delete a photo of an original with a pending revision → the revision's copy is gone; approval does not bring it back.
- Flip `OwnProductEndpointTests.cs:471` and `DashboardProductEndpointTests.cs:717-718` with a `G-01 (A1)` reason.
- Unit tests only if the sync step is extracted as pure logic (coverage gate: both branches of every new condition).

## Red-first demos (`specs/G01-product-images/evidence/red/`)
- R1 restore the creation guard → test 1/2 fail (A1).
- R2 restore delete-all-then-copy in the merge → test 2 fails on ids (A1, D2).
- R3 drop the last-image check → test 6 fails (A2).
- R4 drop the revision-copy delete → test 7 fails (D5).

## Verification
`dotnet build Ewan.sln --no-incremental` (0 warnings) → `dotnet test … --filter-trait "Category=G01"` → S-034…S-038 categories →
whole unit project → `dotnet format Ewan.sln --verify-no-changes` → full contract replay once at the end. Append `G-01` to
`tests/Ewan.ContractTests/active-stories.txt` only if goldens/deltas are added.
