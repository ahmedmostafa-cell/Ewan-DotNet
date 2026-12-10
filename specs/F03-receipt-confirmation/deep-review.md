# Deep review: F-03 receipt confirmation (self-review, loop policy)

Scope read: `ReceiptFeatures.cs`, `OrderDelivery.cs`, `ProviderOrderFeatures.cs` (delivered path), `ClientOrderView.cs`,
`ClientOrderEndpoints.cs`, `DashboardOrderEndpoints.cs`, lang en/ar, `permission_catalog.py` +
`dashboard-permissions.json`, approved route additions, `DashboardAuthorizationTests.cs`, `ReceiptConfirmationTests.cs`,
`deltas/F-03.json`, matrix rows, open points, FE-41.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | The vendor-earnings lines were copied in the store's path; a second copy for the client and staff paths could drift (commission rounding). | Moved to `OrderDelivery.VendorEarnings`, used by all three paths. |
| 2 | MEDIUM | First draft skipped the history and earnings silently when the conditional update changed nothing (a lost race) — a branch no test reaches, flagged by the 100% gate, and a 200 that delivered nothing. | The lost race goes through the same `Refuse` call as an order not with the courier (422 `errors.order`); no extra branch. |
| 3 | LOW | `providerLocale ?? "ar"` on a non-nullable column: a dead branch (coverage gate). | Removed; same read as the client-cancel path. |
| 4 | LOW | A repeated confirmation with a wrong code answers 200 once the order is confirmed. | Intended (R-01 §7.9 idempotence: the app may retry after a lost answer); only the ordering client can call it, and nothing changes. Recorded in decision 2. |
| 5 | LOW | The client must never see the code (it would make the confirmation meaningless). | The client resource has no `receipt_code`; the test asserts it. |
| 6 | INFO | The timeline change (decision 6) touches every client/store order golden whose order went through store steps. | Registered as deltas (`deltas/F-03.json`), reason E8/F222. |
| 7 | LOW | S-045's `Delivery_posts_the_vendor_earnings_once_and_marks_the_order_paid` pinned Laravel's client-only timeline (S-045 decision 6), which decision 6 replaces. | The expected timeline now marks the store's steps done; the affected suites run green. |

Red demos (`evidence/red/`): R1 wrong code accepted, R2 repeat not idempotent, R3 accountant may override (catalog key),
R4 timeline client-only, R5 `preparing` confirmable.
