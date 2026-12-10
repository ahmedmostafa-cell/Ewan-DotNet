# Deep review: F-04 vendor statements and payouts (self-review, loop policy)

Scope read: `VendorStatementFeatures.cs`, `VendorStatementEndpoints.cs`, `Program.cs`, `IAppDb.cs`, lang en/ar,
`permission_catalog.py` + `dashboard-permissions.json`, `SeedData.cs`, `SimulationSeeder.cs`, approved route additions,
`DashboardAuthorizationTests.cs`, `VendorStatementTests.cs`, matrix rows, open points, FE-42.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | First draft made the paginated `countries` list a staff route too. A staff route carries no key, so `countries.index` left the catalog and the seeder dropped the Countries side-bar entry for every role. | The paginated list keeps `countries.index`; the profile picker reads `countries_without_pagination` (FE-42); spec decision 5 records why. |
| 2 | HIGH | Two payouts submitted together could both pass the balance check (read, then insert). | The transaction locks the vendor's user row (`UPDATE … SET updated_at = updated_at`) before reading the balance; the concurrent test asserts exactly one succeeds; red demo R4. |
| 3 | MEDIUM | `type_trans` built the key by concatenation, which the localization coverage test cannot see (it failed on `dashboard.messages.ledger_`). | A switch with the five literal keys. |
| 4 | MEDIUM | Cash correction rows would be counted twice (original + correction). | Only rows no later row corrects are summed (R-01 §7.8); the test seeds 80 corrected to 90 and expects 90. |
| 5 | LOW | Deleted vendors with unpaid earnings would vanish from the list. | Deleted providers stay listed when they have ledger rows. |
| 6 | LOW | Dates: an unreadable `from`/`to` would silently match nothing. | `nullable|date` validation → 422 `errors.from`/`errors.to`. |
| 7 | INFO | The balance is all-time while the other figures follow the period. | By design (what is owed now); FE-42 says so. |
| 8 | LOW | Six cases in the S-016/S-017/S-018/S-022 permission theories pinned the lookups behind their admin keys, which decision 5 replaces. | Removed from those theories (a note points to `VendorStatementTests`, which asserts the staff rule); suites 53/53. |
| 9 | LOW | CI coverage gate: a leftover `StatementPeriod` record was never used (0% lines). | Removed. |

Red demos (`evidence/red/`): see the verification record.
