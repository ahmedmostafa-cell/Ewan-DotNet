# Deep review: S-046 dashboard orders (self-review, loop policy)

Scope read: `DashboardOrderFeatures.cs`, `OrderPeople.cs` (extracted from S-045), `ProviderOrderFeatures.cs` (call site), `DashboardOrderEndpoints.cs`, `ClientOrderEndpoints.cs` (`Item` currency flag), `IAppDb.cs`, `Program.cs`, `DashboardOrderEndpointTests.cs`, golden scenario. Frontend: Ewan-Vue-Admin `feature/ui-unified-shell`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH (Laravel) | Hard delete of any order — paid orders lose their payment/refund/ledger trail (R-01 §7.6–7.7) | Refused with Laravel's fail body when any money or customer record exists (decision 3); red R1, R2 |
| 2 | MEDIUM (Laravel) | Deleting an active order kept its stock reserved forever | Restock via shared `OrderMoney` (decision 3); red R3 |
| 3 | MEDIUM | Eight `||` checks would be eight C# branches needing eight tests | One SQL expression (`SELECT EXISTS … OR …`) |
| 4 | LOW | Test fixture has no Firebase credentials: a push to a device-holding user crashes the request | Tests remove the seller's devices; production has credentials (pre-existing, not S-046) |
| 5 | LOW | A concurrent payment between the check and the delete | The check and the deletes share one transaction; FKs are RESTRICT, so a racing allocation makes the delete fail rather than orphan money |

No CRITICAL/HIGH open.
