# Deep Review: S-038 — product verification V2

**Reviewer:** Claude (self-review, approach A)

**Scope:**
- `ProductVerificationFeatures.cs`, `ProductVerificationEndpoints.cs` and `RequestInputReader.JsonColumn`
- golden `S-038/products/product-verification`
- S038 integration tests

## Ground-check
- The Laravel recording covers:
  - the provider's revision and its show (original and revision);
  - stats;
  - 404s and 422s, in en and ar;
  - rejection of a revision, then a second revision verified with notes (merge);
  - the original rejected, then verified without notes.
- FCM side effects are recorded from Laravel; .NET replays them identically.
- First use of `INotificationWriter`. The row's data is PHP-json-encoded with Laravel's key order (note that `is_child_product` and `verification_message` swap places between the approved and the rejected notification).

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| D1 | HIGH | Absent `notes` was stored as `""` (`PhpInput.Text(null)`), so the notification body was empty instead of the default. | Fixed: null when absent; red R7. |
| D2 | MEDIUM | A merge copies the revision's provider onto the original, so rejecting an original that had no provider then notifies that provider. | Faithful to Laravel; asserted in a test. |
| D3 | MEDIUM | Defaults for rejection bodies were unreachable: the reason is required. | Removed; commented. |
| D4 | LOW | Flag columns print as Laravel's uncast integers via `Convert.ToInt32` (no branches). | Done. |

**Verdict:** PASS once the full gate passes (see verification-record.md).
