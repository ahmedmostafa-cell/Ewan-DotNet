# Verification Record: S-037 — dashboard products V2 and the revision merge

**Date:** 2026-12-07 · **Branch:** `p21-dashboard-products-v2` (main merged in, after PR #40) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) on dffcd69 | 1486/1487 — the one failure was the secret scan (see below) |
| Coverage gate (same run) | **PASS**: 426 classes in scope at 100% line and branch |
| After the fix: S-037 golden replay | 1/1 passed |
| After the fix: unit tests (secret scan included) | **1153/1153 passed** |
| Red demos R1–R7 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |
| Migration | none (no model change) |

### Gate fix
- `SecretScanTests` found the provider's raw JWT (`data.token` of the verify/register steps) in the recorded golden. The scenario now carries `rules: [{path: "data.token", kind: "jwt"}]` and the golden was **re-recorded from Laravel** (only the two token values changed; they are now masked). The S-038 and S-039 scenarios get the same rule.

## Decisions taken for the owner (please review)
1. The index keyword (name, desc or code) is grouped and cannot widen the other filters.
2. S-036 decisions 2–6 apply to V2 (sort whitelist, leaf categories, plain feature ids, updates by `product_detail_id` with `image_id` scoped to the product, in-memory store answer).
3. An update sending `product_details` without `category_ids` is served (Laravel: 500).
4. The store answer prints the in-memory model.
5. `code` uniqueness ignores the product's family, so a revision may keep its original's code (Laravel).
6. Listing variants are priced from the saved variant (quantity, limit, price, `price_after` = offer, `is_offer`, percentage).
7. A verified product with a live revision cannot be edited (Laravel, 422).
8. **The merge fixes Laravel's defects:** revision files are copied into the original's folder; each image option is replaced with all of the revision's images; the original's listing keeps selling the original's variant; the revision's listings are deactivated.
9. **Security:** the V2 routes need the V1 product permissions (Laravel accepted any token, so any provider or client could edit any product).

## Frontend impact
See `frontend-handoff/FE-13-dashboard-products-v2.md`: same URLs, fields and shapes; staff without product permissions now get 403.
