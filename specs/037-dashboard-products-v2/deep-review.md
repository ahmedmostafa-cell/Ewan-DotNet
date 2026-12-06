# Deep Review: S-037 — dashboard products V2

**Reviewer:** Claude (self-review, approach A)

**Scope:**
- `DashboardProductFeatures.cs` (V2 flag), `RevisionMerge.cs`, `DashboardProductEndpoints.cs` (prefix mapping)
- `permission_catalog.py`, `dashboard-permissions.json` and their unit test
- Golden `S-037/products/dashboard-products-v2`
- S037 integration tests

## Ground-check
- 10 routes under `/api/v2/dashboard`; Laravel middleware is `auth:api` + `setLocale` only.
- No model change: revisions (`RevisionOfProductId`) and listings exist (S-034/S-035).
- The Laravel recording covers the whole flow:
  - provider registration;
  - V2 store (verified, with a listing);
  - lists and refusals;
  - the provider's S-035 revision;
  - the blocked edit of a verified original (422);
  - the admin's edit of the revision, which merges it and answers with the original;
  - the deleted revision (404);
  - deletes.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | CRITICAL | The first replay answered 403: V2 routes were not in the permission catalog. Laravel itself checks no permission there (any token). | Decision 9: the generator gates V2 with V1 keys (17 entries added, none changed); red R7; unit test counts 216. |
| D2 | HIGH | Laravel's merge breaks the original's images (files left in the revision's folder) and re-points its listing at the revision's variant. | Decision 8; red R5, R6. |
| D3 | MEDIUM | The merge guard ("not a verified revision") was unreachable: the caller only passes verified revisions. | Became a stated precondition (`RevisionOfProductId!.Value`); S-038 must verify before calling. |
| D4 | MEDIUM | Laravel 500 on `product_details` without `category_ids` (found while recording). | Decision 3; S-036 spec and FE-12 amended (its decision 10). |
| D5 | LOW | A golden list mixing a revision and its original cannot be shape-compared (the first row has `parent`). | Step narrowed; recorded again from Laravel. |
| D6 | LOW | `RevisionMerge` copies the listing variant only between first listing variants, as Laravel does. | Kept; documented. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
