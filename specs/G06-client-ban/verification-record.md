# Verification record: G-06 dashboard client ban / unban

| Check | Command / source | Result |
|---|---|---|
| Baseline | `main` @ 554bdc2, CI green (#87) | — |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors (after the change, after the red-demo restore, before the full replay) |
| G06 facts | `--filter-trait Category=G06` | 2/2 green: `ClientBanEndpointTests.A_ban_shows_on_the_lists_and_details_refuses_the_app_and_lifts_cleanly`, `ClientBanEndpointTests.A_ban_needs_a_reason_a_client_and_the_ban_permission` |
| Affected categories | `--filter-trait Category=G06 S033 R03` | 9/9 green |
| Unit project | `dotnet test --project tests/Ewan.UnitTests/…` | 1st run 1641/1642: `DashboardAuthorizationTests.The_catalog_covers_exactly_the_manifest_dashboard_routes` pins the number of dashboard additions (18) — updated to 20 with the reason. Final: 1642/1642 (includes the `OPEN` register fence with B9 closed, C17 planned in G-07, final story G-07) |
| Coverage | G06 with `--coverage`, Cobertura per changed line | `DashboardPeopleFeatures.cs` 251–256 (ban), 259–263 (unban), 382–387 (`StandingAsync`) and `PeopleViews.cs` 14–28 all hit, every branch 100% |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| Contract replay | `dotnet test --project tests/Ewan.ContractTests/…` (full) | 1st run 113/116: (a) `RouteTableGateTests.Dotnet_serves_no_route_outside_…` — the additions parser accepted owners `S-NNN`/`F-NN` only, so the G-06 rows were ignored → pattern `[FG]-NN` (analysis F2); (b) S-033 `clients` — the added `is_ban`/`ban_reason` keys (steps 2, 4–8, 11) → `deltas/G-06.json` (14 deltas); (c) S-030 `superadmin-menu` — the super admin's permission list now holds `client.ban` → the three Q-05 `dotNet` values regenerated from the replay. Final full run: **116/116 green** |
| Red demos | `evidence/red/R1…R2` (owner rule 2026-12-10: permission and security logic) | R1 accountant given `client.ban` → `A_ban_needs_a_reason_a_client_and_the_ban_permission` red (403 expected, 200); R2 unban keeps the old reason → `A_ban_shows_…_lifts_cleanly` red. Each 1 failure of 2; sources restored, touched, rebuilt 0 warnings (`evidence/red/restored-build.txt`) |
| Open points | `docs/open-points.md` | B9 closed (G-06), C17 added open for G-07; G-06 and G-07 added to the fence's planned stories, final story G-07, counts 1 / 146 / 100 / 247 |

## Deviations
- The R1 evidence diff also shows the new `"ban"` label line: the mutation was diffed against `HEAD`, where that line is not yet committed. The mutation itself is the `client.ban` entry in `AccountantKeys`; the restore with `git checkout` also removed the label, which was put back before R2 (no build or test ran between).
- Deltas for the scoped iteration were read by temporarily printing all unexplained differences from `GoldenReplayTests` (reverted, file identical to `main`) with `active-stories.txt` limited to S-030/S-033 (restored before the full run; the owner's scoped-replay rule).
- No Laravel branch is ported, so no traceability `branch:` row; the two routes are approved additions owned by G-06, and G-06 is in `active-stories.txt` so the route gate checks they are served.

## SC coverage
SC-1 build + format · SC-2 G06 2/2 · SC-3 S033 + R03 + unit project · SC-4 changed lines covered · SC-5 full replay 116/116 with `deltas/G-06.json` and the refreshed Q-05 values · SC-6 open-points, FE-52, triage.
