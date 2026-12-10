# Deep review: F-02 assign, filter, print sheet (self-review, loop policy)

Scope read: `DeliveryAssignmentFeatures.cs`, `DashboardOrderFeatures.cs`, `DashboardOrderEndpoints.cs`, lang en/ar,
`permission_catalog.py` + `dashboard-permissions.json`, `SeedData.cs`, `SimulationSeeder.cs`, approved route additions,
`DashboardAuthorizationTests.cs`, `DeliveryAssignmentTests.cs`, `deltas/F-02.json`, matrix rows, open points, FE-40.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | The first draft refused the whole batch (409) when the conditional update changed fewer rows than validated — a branch no test can reach without forcing a race, which the 100% gate would flag. | The write is one conditional statement; an order that moved on in between is skipped and not counted (`data.count`); spec decision 3 records it. |
| 2 | MEDIUM | New keys on the dashboard order resource change every S-046 golden step that prints orders. | Placed after the existing keys; 39 deltas (`deltas/F-02.json`) collected with a temporary uncommitted dump loop, then the S-046 replay passes with no stale delta. |
| 3 | LOW | `assign_delivery` is a new action word: the seeder titled it with the raw word and did not mark it as a control permission (so it would show in the side bar logic as a non-control item). | `SeedData.ActionTitle` "Assign a delivery man to" / "تعيين مندوب لـ"; `IsControlPermission` includes it. |
| 4 | LOW | The sheet loads each order through `ClientOrderLoader` one by one (as the dashboard list does). | A courier's open orders are few; same cost as one dashboard page. |
| 5 | INFO | `qr_value` equals `receipt_code`: the QR only carries the code, so a typed code and a scan confirm the same way in F-03. | Decision 6/7. |

Red demos (`evidence/red/`): R1 delivered orders assignable, R2 inactive man takes orders, R3 paid cash counted as
cash to collect, R4 accountant may assign (catalog key), R5 sheet lists delivered orders.
