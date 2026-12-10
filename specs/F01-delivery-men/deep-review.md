# Deep review: F-01 delivery men (self-review, loop policy)

Scope read: `DeliveryAgentFeatures.cs`, `DeliveryAgentEndpoints.cs`, `Program.cs`, `IAppDb.cs`, `permission_catalog.py` +
`dashboard-permissions.json`, `SeedData.cs`, `approved-route-additions.md`, `TraceabilityMatrix.cs`,
`DashboardAuthorizationTests.cs`, `DeliveryAgentEndpointTests.cs`, matrix rows, open points, FE-39.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | The table has no soft delete and a plain unique index on `phone`; a soft delete (first draft of decision 4) would have kept the phone taken forever. | Rows without history are deleted; rows with history are refused (deactivate instead). Spec corrected. |
| 2 | MEDIUM | The route-table gate only accepted `S-NNN` owners for approved additions, so F-stories' routes could not be registered (the gate would fail "served but not approved"). | `AdditionRow` accepts `F-NN`; `F-01` added to `active-stories.txt` so the gate also requires the routes to be served. |
| 3 | MEDIUM | The catalog generator only read Laravel's manifest; a hand-edited JSON entry would be lost at the next regeneration. | Generator `ADDITIONS` list; the catalog unit test now equals manifest ∪ dashboard additions (7). |
| 4 | MEDIUM | First red demo R1 stayed green: the seeded courier the test used also had cash collections, so the orders check was never the deciding one. | The test now creates a courier with one assigned order only; R1 red. |
| 5 | LOW | Existing databases get the new permission rows only from the seeder. | Accepted (decision 5): no production yet; the dev server reseeds (R-05). |
| 6 | LOW | `orders_count` is a correlated count per row. | Indexed FK (`orders.delivery_agent_id`); 10 rows per page. |
| 7 | INFO | The validator has no `sometimes`; updates use `nullable` (the cities pattern) and keep null/absent fields. | Tested (PATCH with `is_active` only keeps the phone). |

Red demos (`evidence/red/`): R1 delete ignores orders, R2 accountant may add (catalog key), R3 duplicate phone allowed,
R4 picker lists inactive men — each turns its target facts red; sources restored and rebuilt clean.
