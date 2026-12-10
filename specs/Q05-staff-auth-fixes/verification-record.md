# Verification record: Q-05 staff, authentication and dashboard fixes

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| Q05 facts | `--filter-trait Category=Q05` (unit + integration) | 33/33 green (after one test fix, below) |
| Affected suites | Q05 R03 S009 S017 S018 S020 S022 S023 S024 S026 S027 S028 S029 S030 S031 S032 S035 Q01 Q02 Q03 | 1st run 600/656: 56 tests pinned the replaced behaviour (403 for non-staff, logout as staff, roles never deleted, superadmin 422, any permission name, provider edit-number keeping the old code, Q-02's 403 on step 2) — each updated with its Q-05 reason; 2nd run 696/697, the one failure the new F305 fact expecting `Unauthenticated.` where the API's signed-out answer is "Please log in first" (test and FE-37 corrected); 3rd run 683/683 with coverage |
| Coverage (changed classes) | Cobertura of the affected run, merged | gaps found and closed: `LaravelAuthFilter.IsStoreRoute` (now internal, unit fact for null / non-route / text-less / client / provider / v2 routes), `PermissionNames` (match restructured; `.PUT` / `.DELETE` without a member covered), role-less manager permissions and side bar (integration assertions), golden `JwtValidator` (`exp` branches); every class Q-05 touched at 100% line and branch in the scoped runs; the full gate runs in CI |
| Goldens | S-003 replay (all active stories) | 1st run 19/94: the `{{jwt:N}}` fixture tokens are Laravel-era (no `exp`, `iat` 2025-12-01) and the harness refused any `exp`; harness fixed (replay host lifetime 10 years, fixture age not under replay; `exp` accepted only after `iat`, unit facts); 2nd run 87/94, 7 scenarios differ, all intended: F309 role delete 200, F307 names outside the catalog (`reviews.*`) 422 and the steps after them, F317 superadmin permissions and menu, F310 `x@y.org` accepted, Q02-N1 client token on three store routes 401. The comparer stops at a step's first difference, so a temporary (uncommitted) dump loop collected every layer: 45 deltas in `deltas/Q-05.json`; five Q-03 message deltas on the same steps became stale and were removed (Q-05's supersede them); final run: see the contract row |
| Red demos | `evidence/red/R1..R11` | every mutation turns its target facts red (R1 1, R2 15, R3 1, R4 1, R5 1, R6 1, R7 1, R8 2, R9 2, R10 2, R11 1 failures); sources restored and rebuilt |
| Traceability | 11 rows `branch:Q-05:*`; two renamed tests re-pointed in older rows | evidence resolves in the contract run |
| Contract project | `dotnet test --project tests/Ewan.ContractTests` | 115/115 green (every golden matches or is a registered delta, no stale delta, every matrix row resolves) |
| Full suite + coverage gate | CI `build-test` (CI is the gate) | PR #67 run 48449619931: green (build, every test, 100% line/branch gate, format). Earlier runs caught a Home test still expecting the 500 for a client token on `provider/home`, the register not knowing Q-06, an uncovered SMS branch on `client/add_phone` (new E5 fact) and import ordering — each fixed |

## Review notes

The first draft of the decisions listed the provider category list under F415; the Vue Provider portal reads
`provider/categories` for its product lists, so only adding a product is refused (decision 8). Decision 12 keeps
Country and Category in Laravel's order (lookup first) because Laravel itself looked those up before validating.
