# Feature Specification: G-03 — product responses carry what the dashboards need

**Story:** G-03 · **Branch:** `g03-product-responses` (from `main` @ 19d6238) · **Scope:** extend-only, additive fields, no
migration · **Input:** front-end tickets B6, B7, B8 (`docs/handoff/fe-reply-2026-12-13-triage.md`); rev 4 §2; owner delegation 2026-12-09.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| Dashboard `ProductDetailResource` (`DashboardProductEndpoints.Details`, used by `Product` and `SimpleProduct`) | `id, color, size, features, provider, quantity, limit_num, rate_avg, media`. `VariantView` already holds `Price`, `OfferPrice`. | No `price` / `offer_price` (B6). |
| Variant price update | `PUT/PATCH /api/v2/dashboard/products/{id}` (and V1 `/api/dashboard/products/{id}`) with `product_details[i][product_detail_id]`, `[price]`, `[offer_price]` (`DashboardProductFeatures.cs:594-598`). | Exists; needs documenting (FE note). |
| `size_guide` (`DashboardProductEndpoints.SizeGuide`) | URL only, in `Product` and `SimpleProduct`. `DELETE /api/{v2/}dashboard/products/images/{image}` needs an id. | No id (B7). |
| Own product save response (`OwnProductEndpoints.Save`, V2) | `data` = `CatalogProduct` of the saved product or the new revision; `verification_required`, `changed_fields`. `ProductView.Review.Status` is loaded. | No `verification_status` in `data` (B8). |
| Price printing | Money prints as a JSON number (`(double)v.Price`, e.g. `ProviderProductEndpoints.cs:187`). | — |
| Goldens | S-035 (own products), S-036/S-037 (dashboard products) record these responses. | Additive keys → `deltas/G-03.json`. |

Classification: **extend-only**.

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (B6):** each dashboard `product_details` entry adds `price` (number) and `offer_price` (number or null) of the catalogue variant, right after `limit_num`. The update endpoint is the existing product PUT/PATCH with `product_details[i][product_detail_id]` + `[price]` / `[offer_price]` (documented in FE-49). The store's listing price is a separate figure and is not part of this resource.
- **Decision 2 (B7):** `Product` and `SimpleProduct` add `size_guide_id` (number or null) right after `size_guide`; `size_guide` is unchanged.
- **Decision 3 (B8):** the V2 own-product save response adds `data.verification_status` (`verified`, `pending`, `rejected`, …) of the product the response describes: the new revision (pending) when one was created, otherwise the saved product. V1 responses are unchanged.
- **Decision 4:** goldens are not edited; differences go to `deltas/G-03.json`.
- **Decision 5 (implementation):** the open-points register had no B6–B8 rows and its fence accepted only Q/F/Z closing
  stories. G-01 … G-05 (the stories of the 2026-12-13 triage) join the fence's planned stories in one change, so each G
  story only fills its own rows; B6, B7, B8 are added closed by G-03 (Z-01 is delivered, so no new row may be open). The
  triage note `docs/handoff/fe-reply-2026-12-13-triage.md`, which this spec and the register cite, is committed with G-03.
- **Decision 6 (implementation):** the dashboard `SimpleProduct` is also printed by the dashboard slider answers (S-021),
  which therefore carry `size_guide_id` and the variant prices too — the same additive keys, documented in FE-49.

## Requirements
FR-1 = D1, FR-2 = D2, FR-3 = D3, FR-4 FE-49 note (B6 update endpoint, B7 removal through the image route, B8 redirect without the second request), FR-5 tests for every field (null and non-null branches).

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G03 facts green · SC-3 S035, S036, S037 green · SC-4 coverage gate · SC-5 replay green with `deltas/G-03.json` · SC-6 open-points B6, B7, B8 closed, FE-49 written.
