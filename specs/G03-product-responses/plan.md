# Plan: G-03

| File | Change | FR |
|---|---|---|
| `src/Ewan.API/Endpoints/Products/DashboardProductEndpoints.cs` | `Details`: add `("price", (double)v.Price)`, `("offer_price", v.OfferPrice is { } o ? (double)o : null)` after `limit_num`. `Product` / `SimpleProduct`: add `("size_guide_id", …)` after `size_guide` — one helper returning the guide image (`SizeGuideImage(view)`) used by both `SizeGuide` and the id. | FR-1, FR-2 |
| `src/Ewan.API/Endpoints/Products/OwnProductEndpoints.cs` `Save` | For V2 updates and V2 stores, `data.Set("verification_status", saved.Page!.Items[0].Review.Status)` before answering. V1 untouched. | FR-3 |
| `tests/Ewan.ContractTests/deltas/G-03.json` | Additive keys on the S-035/S-036/S-037 responses. | SC-5 |
| `frontend-handoff/FE-49-product-responses.md` | B6 fields + update endpoint, B7 `size_guide_id` → `DELETE …/products/images/{size_guide_id}`, B8 `data.verification_status`. | FR-4 |

## Tests (`Category=G03`, `tests/Ewan.IntegrationTests/Products/ProductResponseAdditionsTests.cs`)
1. Dashboard product show/list: variant with offer → `price`, `offer_price` numbers; without offer → `offer_price` null; updating `product_details[0][price]` is reflected.
2. Product with size guide → `size_guide_id` equals the image row id and deleting it through the dashboard image route removes `size_guide`; without guide → both null.
3. V2 own-product store → `verification_status` `pending`; edit of a verified product creating a revision → `pending`; in-place edit of a verified product without tracked changes → `verified`; V1 save → no key.

## Verification
Build `--no-incremental` → `Category=G03` → S035, S036, S037 → unit project → format → full contract replay. Red demos are optional (additive display fields, owner rule 2026-12-10); none planned.
