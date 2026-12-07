# Verification Record: S-038 — product verification (V2 dashboard)

**Date:** 2026-12-07 · **Branch:** `p22-product-verification` (main merged in, after PR #41) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) on 1d581ee | **1492/1492 passed**, 0 skipped |
| Coverage gate (same run) | **PASS**: 437 classes in scope at 100% line and branch |
| S-038 golden (re-recorded from Laravel with `data.token` masked as jwt) | replays 1/1 |
| Red demos R1, R2, R4–R7 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |
| Migration | none (no model change) |

## Decisions taken for the owner (please review)
1. **Security:** the routes need `products.show` / `products.index` / `products.update` — Laravel allowed any token, so a provider could approve their own products.
2. The raw arrays keep Laravel's keys; columns the new schema drops print Laravel's defaults (0 / null), `is_admin_active_user` prints 0 for providers and 1 otherwise.
3. **Security:** the provider's `reset_code` and `verified_code` print null — Laravel exposed the one-time codes.
4. `changes` fixes: category names in the request locale (Laravel: SQL error 500); images compared by file name and printed as URLs (Laravel never reported them); size guide compared by file name (Laravel always reported it changed); `percentage` dropped.
5. An absent `notes` stores null (as Laravel).
6. The push goes out in the provider's locale (Laravel's title was null for locales other than ar/en).
7. "Today" in the stats is the Asia/Riyadh calendar day.

Kept from Laravel: English-only messages; 422 when the original is gone (rolled back); a merge gives the original the revision's provider; notifications only when the product has a provider; a revision's notification names the revision id.

## Frontend impact
See `frontend-handoff/FE-14-product-verification.md`: same URLs, fields and shapes; staff without product permissions now get 403; the one-time codes print null.
