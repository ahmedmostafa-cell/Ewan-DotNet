# Verification record: Q-06 app-facing fixes

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Q06 facts | `--filter-trait Category=Q06` (unit + integration) | green: 4 new integration facts (`AppFacingFixesTests`, `SideEffectDatabaseTests.Q06_F119_…`), 3 unit facts (`AppFacingFixesUnitTests`), older facts updated with their Q-06 reason (Home, catalogue, ratings, returns, side effects, money) |
| Affected suites + coverage | Q06 S012 S039 S040 S041 S043 S044 S045 S046 S047 S048 S051 S052 S053 Q02 Q04 (integration) + the whole unit project, `--coverage` | 62/62 integration, 1588/1588 unit. Merged per line: one gap in Q-06 code — the store category list's `OrderBy(n => n.Id)` key never ran with one qualifying main category (LINQ skips keys for a single element; CI would flag it) → the F128 test now gives the store a second main category and asserts the id order; that test alone covers the line. Other uncovered lines listed belong to suites not in this run (coupon check, product verification) or outside the gate (`Ewan.API.Endpoints`, `Ewan.Infrastructure`) |
| Goldens | contract replay, temporary (uncommitted) dump loop | 1st run 109/115, six scenarios differ, all in intended areas (S-044 client orders, S-045 provider orders, S-047 returns, S-048 ratings, S-051 notifications, S-052 dashboard notifications): 147 deltas in `deltas/Q-06.json`, one reason per decision. 2nd run 114/115: two Q-04 deltas on `total_price_after_returned` (S-047 steps 55, 58) stale — the value now also carries the VAT credit — removed (the Q-06 reason names both fixes); S-047 replay then 1/1 |
| Red demos | `evidence/red/R3, R8, R9, R10, R11` (risk-based, owner rule 2026-12-10: money, security, filtering) | every mutation turns its target facts red (R3 1, R8 1, R9 1, R10 2, R11 4 failures); sources restored, rebuilt clean (0 warnings) |
| Traceability | 10 rows `branch:Q-06:*` | evidence resolves in the contract run |
| Open points | `Category=OPEN` | 11 Q-06 rows closed, FE-38 (Z-01) and DEC-Q06 added, counts updated; fence green |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean before push |
| Full suite + coverage gate | CI `build-test` (CI is the gate) | PR #68 run 48472381177: green on the first run (build, every test, 100% line/branch gate, format) |
