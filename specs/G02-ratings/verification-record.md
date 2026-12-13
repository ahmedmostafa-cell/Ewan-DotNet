# Verification record: G-02 ratings for stores and the dashboard (B3, B4, B5)

Branch `g02-ratings` from `main` @ 19d6238. Scope extend-only, no schema change, no new route.

| Check | Command / source | Result |
|---|---|---|
| Baseline (untouched `src/`) | `dotnet build Ewan.sln --no-incremental`; `--filter-trait Category=S048` | 0 warnings; S048 3/3 green (unit and contract projects: no S048 tests) |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (also after each red demo restore) |
| G02 facts | `--filter-trait Category=G02` | 5/5 green (`RatingAdditionsTests`: B3 fields, B4 filter, B4 summary, B5 notify once, B5 store locale) |
| S048 regression | `--filter-trait Category=G02 --filter-trait Category=S048 --coverage` | 8/8 green (5 G02 + 3 S048) |
| Unit project | `dotnet test --project tests/Ewan.UnitTests --coverage` | 1637/1637 green (includes the open-points fence `OPEN`) |
| Coverage | `tools/coverage-gate.ps1` on the merged G02 + S048 + unit results | Every Ratings class in Application (`RatingHandlers`, `RatingStored`, `RatingSummary`, `ListDashboardRatings`, `DashboardRatingsPage`, …) 100% line and branch. The gate's overall FAIL lists only classes of suites not in this scoped run (rate titles, passwords, staff), untouched by G-02; CI's full run is the gate. Endpoint (not gated): the new `??` on the product name (line 104) has both sides covered (Arabic name missing, product deleted) after a test addition |
| Red demos | `evidence/red/R1`, `R2`, `R3` | R1 `FLOOR` → `ROUND` (4.5 counted as 5): B4 filter + summary facts red (2 failures). R2 summary computed after the star filter: B4 summary fact red. R3 notify on every store (ignore `Created`): B5 notify-once fact red. Each restored (byte-compared), touched, rebuilt 0 warnings |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean |
| Goldens | full `Ewan.ContractTests` project | 116/116 green (see "Contract replay" below); 12 deltas in `deltas/G-02.json` (S-048 `ratings`: steps 46, 47, 60 `body:data[*].images/user/order`; steps 52, 53, 54 `body:summary`); no golden edited. The new store push is not a recorded difference: the golden's `sideEffects` for steps 31–33 is an empty list, which shape mode treats as row-count data |
| Traceability | `docs/traceability/matrix.json` | 4 rows `branch:G-02:*` (owner S-048) with test evidence |
| Open points | `docs/open-points.md` | B3, B4, B5 closed, DEC-G02 added; G-01…G-05 added to the fence's planned stories (same edit as G-03); counts updated; fence green in the unit run |

## Deviations from plan.md
- The whole-star bucket is `FLOOR(rate)` (one `Expression` used by the filter and the grouped count) instead of
  `rate >= n && rate < n + 1`; the meaning is the same (decision 7). R1 therefore mutates the bucket to `ROUND` rather than
  dropping an upper bound.
- `FLOOR` of a MySQL `DECIMAL` comes back as `BIGINT`: the bucket is cast to `long` (first run: `InvalidCastException`).
- `ListOwnRatings` needed no change: `RatingView.Rating.OrderId` and `Images` were already loaded.
- `rate=` (empty) is treated as "not sent" (decision 7), so an "all" tab sending an empty value is not emptied.

## Contract replay
`dotnet test --project tests/Ewan.ContractTests --no-build`: **116/116 green** (1h 34m, five worktrees replaying in
parallel on one Docker host). The stale-delta and delta-ownership checks pass, so all 12 `G-02` deltas are used and no
other scenario differs. A first attempt (before the red demos) hung on an unrelated S-018 step with a MySQL command
timeout under that load and was stopped; the rerun above is the record.

## SC coverage
SC-1 build/format · SC-2 G02 facts · SC-3 S048 · SC-4 coverage of Application Ratings classes · SC-5 contract replay ·
SC-6 open-points rows + FE-48.
