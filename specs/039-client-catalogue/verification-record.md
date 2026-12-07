# Verification Record: S-039 — client catalogue

**Date:** 2026-12-07 · **Branch:** `p23-client-catalogue` (main merged in, after PR #42) · **Verifier:** Claude (approach A; decisions taken on the owner's behalf while they were away)

## Evidence
| Gate | Result |
|---|---|
| `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Full suite (sequential, with coverage) on e0e7984 | 1499/1500 — the one failure was a stale fixture (below) |
| Coverage gate (same run) | **PASS**: 474 classes in scope at 100% line and branch (CI first failed on the `ThenBy` tie-break of `get_categories`, unexercised with its fresh seed; the test now adds two categories with equal ordering) |
| After the fix: `HealthEndpointTests` | **4/4 passed** |
| S-039 golden (recorded from Laravel; `data.token` masked as jwt) | replays 1/1 |
| Red demos R1, R2, R4, R6, R7 (`evidence/red/`) | each failed as intended; sources restored and rebuilt |
| Migration | none (no model change) |

### Gate fix
- `HealthEndpointTests.Any_other_path_is_not_served` used `/api/client/home` as an example of an unserved path; S-039 serves it now. The example is `/api/not-a-route`.

## Decisions taken for the owner (please review)
1. A variant without features prints `features: []` (Laravel: 500 on store details and the product page).
2. The category filter prints each feature (`{id, name}`), value null (Laravel: always nulls).
3. `get_categories?provider_id=` unknown → `data: []` (Laravel: 500).
4. Feature filters match numeric and string ids alike (Laravel never matched dashboard-created variants).
5. Sorting uses the first variant's column; `most_popular` keeps Laravel's inner join on order items.
6. **Search** returns only active, verified products, also for description matches (Laravel leaked inactive/unverified ones).
7. **Privacy:** without `guest_token`, the search history is empty and nothing is cleared (Laravel listed and cleared every provider's searches).
8. `products/search?type=<other>` answers an empty 200 (as Laravel).
9. A product without category lists no related products (Laravel: 500).

## Frontend impact
See `frontend-handoff/FE-15-client-catalogue.md`: same URLs, fields and shapes; fewer 500s.
