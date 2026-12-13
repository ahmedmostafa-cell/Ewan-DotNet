# Verification record: G-05 provider lists — opt-in pages, refusal message, oldest first

| Check | Command / source | Result |
|---|---|---|
| Baseline (untouched code) | `dotnet build Ewan.sln --no-incremental`; `--filter-trait Category=S022 S045 S035 S049` | 0 warnings, 0 errors; 36/36 |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (after the change, after the red-demo restore, and before commit) |
| G05 facts | `--filter-trait Category=G05` | 5/5 green: `CategoryEndpointTests.G05_D14_…` (case 1), `WalletEndpointTests.G05_D14_…` (cases 2, 3), `ProviderOrderEndpointTests.G05_D15_…` (case 4), `ProviderOrderEndpointTests.G05_D16_…` (case 5), `OwnProductEndpointTests.G05_D16_…` (case 6, V1 + V2) |
| Affected categories | `--filter-trait Category=G05 S022 S045 S035 S049` | 1st run 40/41: `ProviderOrderEndpointTests.Delivery_posts_the_vendor_earnings_once_and_marks_the_order_paid` pinned the old empty refusal message (S-045 decision 9) — intended D15 change, assertion updated with the G-05 reason. Final run `--filter-trait Category=G05 S045 S035` after the update: 17/17 |
| Unit project | `dotnet test --project tests/Ewan.UnitTests/… --coverage` | 1638/1638 (includes the `OPEN` register fence with the G-05 rows) |
| Coverage | G05 (integration) + whole unit project, `--coverage`, `tools/coverage-gate.ps1` | Every coverable line G-05 changed in `Ewan.Application` is hit with all branches (merged Cobertura per changed line: `OrderMoney.cs` 183–184 both sort directions, `ProviderOrderFeatures.cs` 84, 116, `WalletFeatures.cs` 70–74 paged branch, `OwnProductFeatures.cs` 158–161 after adding `least_popular` to the G05 fact). The gate lists other uncovered lines in these classes, all of them code exercised by suites outside this run (CI runs the whole suite as the gate). Changes in `Ewan.API.Endpoints` are outside the gate scope. |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (one whitespace fix in the wallet test before) |
| Contract replay | `dotnet test --project tests/Ewan.ContractTests/…` (full) | 1st run: one difference, S-045 `provider-orders` step 57 `body:message` ("" → the D15 text) — the intended decision 2 change → `deltas/G-05.json` (1 delta). No recorded request uses `page` on the three provider routes or `sorted=old_to_new`, so decisions 1 and 3 change no golden. Final full run with the delta: 72/72 green |
| Red demos | `evidence/red/R1…R3` (owner rule 2026-12-10: risk-based, filtering/ordering) | R1 `old_to_new` ignored on orders → `G05_D16_old_to_new_lists_the_stores_orders_oldest_first` red; R2 own-products tie-break back to descending → `G05_D16_old_to_new_lists_own_products_oldest_first_in_both_versions` red; R3 `page` ignored on the provider wallet → `G05_D14_provider_wallet_…` red. Each 1 failure of 5; sources restored, touched, rebuilt 0 warnings (`evidence/red/restored-build.txt`) |
| Open points | `docs/open-points.md` | D14, D15, D16 added closed (G-05); `G05-D15-422` added as `wont-fix` (spec decision 7: the fence allows no open row after Z-01); G-01…G-05 added as planned stories (same lines as G-03), G-05 delivered, counts updated |

## Deviations
- **The D15 → 422 follow-up is not an `open` row** (spec decision 7): Z-01 is delivered, and the register fence rejects any open row after it. Recorded as `wont-fix` with the reason; FE-51 asks the Flutter team.
- **Test runs under load:** two runs of the affected categories *with* `--coverage` (plus Q04/Q05) hung with no CPU and an idle database while other worktrees ran Testcontainers suites; both were killed. Coverage was then taken from G05 + the unit project, and the affected categories were run without coverage.
- Traceability rows and `active-stories.txt` are unchanged: G-05 changes no Laravel-branch port and its only golden difference is the registered delta.

## SC coverage
SC-1 build + format · SC-2 G05 5/5 · SC-3 affected categories · SC-4 changed lines covered (gate scope) · SC-5 replay with `deltas/G-05.json` · SC-6 open-points + FE-51.
