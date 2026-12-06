# Deep Review: S-035 — provider own products (V1 + V2)

**Reviewer:** Claude (self-review, approach A) · **Scope:** `OwnProductFeatures.cs`, `OwnProductEndpoints.cs`, `ProductViews.cs` (review state), `ProviderProductEndpoints.cs` (shared printers), `LaravelValidator` gt/lt, `IPublicDisk.Read`, goldens `S-035/products/*`, `OwnProductEndpointTests`, `LaravelValidatorTests`.

## Ground-check
- 10 routes (V1 `/api/provider/own_products`, V2 `/api/v2/provider/own_products`), all `auth:api`.
- No model change, so no migration. Every column needed already exists from R-01: revisions (`RevisionOfProductId`), `VerificationStatus`, `ReviewedAt`/`RejectedReason` (= `verification_date`/`verification_comment`).
- Laravel recordings: 2 scenarios, 33 and 37 steps. The popular sorts (500 in Laravel) and the colour-flag refusal (the seeds differ) are not in the goldens; integration tests cover them.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | `Lines(p.Id)` (a C# helper inside the query) cannot be translated by EF: every popular sort answered 500. | Fixed: expression trees; integration covers both sorts. |
| D2 | HIGH | Unscoped update/delete; keyword leak; V1 verification bypass. | Decisions 1, 2, 5; red R1, R2, R5. |
| D3 | MEDIUM | Request arrays and refusals run before validation like `rules()`; a null or unknown category answers 404 before any sync, so sync's null guard was dead code. | Removed; documented in the code. |
| D4 | MEDIUM | `Select(PhpInput.IntVal)` method groups produce a cached-delegate branch that only one call order covers (PR #36 lesson). | Replaced with lambdas (here and in S-034's catalogue handler). |
| D5 | MEDIUM | Revisions copy image files: the disk had no read. | `IPublicDisk.Read` added (default disk, null when absent); test fakes updated. |
| D6 | MEDIUM | Offer updates (Laravel fails on every one). | Decision 3; red R3. |
| D7 | LOW | An unvalidated `size_guide` that is not an image answers 500. Laravel's catch answered 422 on store/update. | Accepted: the apps send images; noted for QC. |
| D8 | LOW | The revision copies the original's `verification_date` and comment (Laravel `toArray`). | Ported as is. |
| D9 | LOW | Multipart tests need `Accept-Language: en`; the default locale is Arabic. | Test helper sets it. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
