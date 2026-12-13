# Verification record: G-03 product responses (B6, B7, B8)

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (same as the baseline build at 19d6238) |
| Pre-change suites | `--filter-trait Category=S035` / `S036` / `S037` | 7/7, 11/11, 3/3. The baseline build finished after the first source edit, so this run already included the additive keys: no S035–S037 test asserts an exact key list, so none needed a G-03 update |
| G03 facts | `--filter-trait Category=G03` (`ProductResponseAdditionsTests`, integration) | 3/3: B6 show + list with and without an offer and the V2 update by `product_detail_id`; B7 store with guide, show + list, `DELETE /api/v2/dashboard/products/images/{size_guide_id}` → both null; B8 V2 store `pending`, in-place edit of a verified product `verified`, revision `pending`, V1 store/update without the key |
| Affected suites | S035, S036, S037, S021 (slider answers print the dashboard list resource), `--coverage` | 7/7, 11/11, 3/3, 29/29 |
| Unit project | `dotnet test --project tests/Ewan.UnitTests --no-build --coverage` | 1637/1637 (includes the OPEN fence, 16/16 on its own) |
| Coverage | `tools/coverage-gate.ps1 -ResultsDirectory TestResults` over G03 + affected suites + unit | No G-03 line is in the gated scope (Domain, Application, API.Compat, Golden). Listed gaps are classes the run did not reach (wallets, withdrawals, staff, payments, `ScenarioRunner`); the full-suite gate is CI. In the G03 Cobertura report every new line is hit: `size_guide_id` (Product, SimpleProduct), `SizeGuideImage` 2/2 branches, `SizeGuide` 2/2, `price`/`offer_price`, `if (v2)` 2/2. Both sides of the `offer_price` and `size_guide_id` null checks are asserted by the G03 facts |
| Goldens | full `Ewan.ContractTests` project; temporary (uncommitted) dump of the unexplained differences | 1st run: 100/116. 16 scenarios differ, and only in the additive keys (142 differences, all `<absent>` → `present`: `size_guide_id` 49, `price` 45, `offer_price` 45, `verification_status` 3 on V2 own-product PUTs in S-037 step 20 and S-038 steps 5 and 18). They are recorded in `deltas/G-03.json`, one reason per decision. 2nd run with the deltas: 116/116 |
| Open points | `docs/open-points.md`, `Category=OPEN` | B6, B7, B8 added as closed rows with their evidence; G-01 … G-05 added to the fence's planned stories (spec decision 5); G-03 delivered; counts updated; fence green |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Red demos | none (plan: additive display fields, owner rule 2026-12-10) | — |
| Contract replay with deltas | `dotnet test --project tests/Ewan.ContractTests --no-build` | 116/116 green (every G-03 delta used, none stale) |
