# Deep review: F-05 cash collections and withdrawal flows (self-review, loop policy)

Scope read: `CashCollectionFeatures.cs`, `CashCollectionEndpoints.cs`, `WithdrawalFeatures.cs`, `WithdrawalEndpoints.cs`,
`WalletFeatures.cs`, `WalletEndpoints.cs`, `Program.cs`, lang en/ar, `permission_catalog.py` +
`dashboard-permissions.json`, `SeedData.cs`, approved route additions, `DashboardAuthorizationTests.cs`,
`CashCollectionTests.cs`, matrix rows, open points, FE-43.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Two submissions for one order could both pass the "not yet collected" check. | The order row is locked first and the check repeated inside the transaction; the concurrent test asserts one row; red demo R2 (without the second check both are recorded). |
| 2 | MEDIUM | First draft put the "note when the amount differs" rule as a `custom` rule on `note`, which `nullable` skips when the note is absent — exactly the case it must catch. | The rule runs after validation on the parsed amount (422 `errors.note`); red demo R4. |
| 3 | MEDIUM | A correction of an already-corrected row would fork the history (two live rows). | Only a row no later row corrects can be corrected (422 `errors.collection`), checked under the order lock. |
| 4 | LOW | The decision notice must not fire when the acceptance fails (insufficient balance, no wallet) — the request stays pending. | The handler returns the decided request only on success; the test asserts two notices for three decisions; red demo R5. |
| 5 | LOW | `Courier` filter logic appears for orders and for collections. | Two small queries on different sets; both branches (`none`, id) tested on each. |
| 6 | INFO | Withdrawal staff recipients stay "every staff account" (Laravel's rule) rather than staff with `withdrawals.update`. | Parity kept; F228 only adds the provider's request. |

Red demos (`evidence/red/`): R1–R5 all red (R4 first broke the build — mutation rewritten to compile).
