# Analysis: F-04

| Check | Result |
|---|---|
| Ground check | the vendor ledger is posted on delivery (S-045, F-03) and on accepted returns (S-047) with unique source keys; `vendor_payouts` and `cash_collections` exist without routes; the accountant role exists (R-03) but its screens failed on lookups gated by admin keys (F303/F304/F500) |
| Spec ↔ tasks | each decision has a task and a test; risk-based red demos on the balance check, the taken set, the all-time balance, the lock and the lookups |
| One declaration | the figures: `VendorStatementHandlers.FiguresAsync` (list, statement, payout answer); not-taken statuses: `NotTaken`; keys: generator `ADDITIONS`; staff lookups: generator `STAFF_ACTIONS` |
| Money | payouts debit the earnings ledger only (R-01 §8.6), never above the balance: the vendor's user row is locked before the balance is read, so a concurrent payout waits and then sees the first one's entry; source key `payout:{id}` |
| Consumer contract | additive: three routes (FE-42); six lookups widen from a key to any staff member (no shape change); the paginated countries list keeps its key because its key is the Countries side-bar entry |
| Migration | none (`vendor_payouts` from R-01; `IAppDb.VendorPayouts` exposed) |
| Goldens | no Laravel route; new permission keys make the Q-05 `superadmin-menu` deltas stale → regenerated |
| Scope moved | recording cash collections, wallet flows → F-05; vendor-side earnings view → not in rev 4 (FE-42 note) |

No CRITICAL/HIGH findings open.
