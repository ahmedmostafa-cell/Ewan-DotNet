# Verification record: G-09 post-G-08 follow-ups

| Check | Command / source | Result |
|---|---|---|
| Baseline | `main` @ 0107fed, CI green (#90) | — |
| Build | `dotnet build Ewan.sln --no-incremental` | 0 warnings, 0 errors |
| G09 facts | integration `--filter-trait Category=G09` | 2/2 green: `ReturnEndpointTests.G09_wallet_lists_name_the_order_of_a_return_credit_and_null_otherwise`, `DashboardPeopleEndpointTests.Provider_lists_filter_by_store_and_parent_category_links_can_be_removed` |
| Affected categories | integration `S049 S050 S033 S047 G08 Q06` | 28/28 green |
| Unit project | `dotnet test --project tests/Ewan.UnitTests/…` | 1651/1651 (incl. `StorageImportTests` G09, `HostCommandsTests` R05, the `OPEN` fence: final story G-09, counts 0 / 156 / 99 / 255) |
| Coverage | gated scope (Domain, Application, Golden, API.Compat) | The one Application change (`DeleteProviderCategory` unknown account) is hit on both branches (G09 test: unknown → false; S033 test: known account) |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean (exit 0) |
| Contract replay | full `dotnet test --project tests/Ewan.ContractTests/…` (52 min) | 115/116: S-052 step 7 (`client/charge`) `data.order` absent → present, the one charge outside S-049/S-050 → added to `deltas/G-09.json`; S-052 replayed alone: green (the scoped run's two cross-story fences are expected; file restored). S-049 and S-050 replayed with their 13 deltas: green |
| e2e | `e2e/` Playwright 1.49.1, local API (this branch, seed small/42), Admin `feature/dotnet-integration` @ 1ee77ea, Provider @ b29a9ef | First full run 41/42 (AD-FN-01 table not visible in 15 s, first admin test, cold Vite compile); AD-FN-01 3× alone green; second full run **42/42** (2.8 min). API log: no 500 (only client-aborted requests, 499) |
| Front-end PRs | Admin #62, Provider #55: `npm run build` on the PR heads | Both build; merged into `feature/dotnet-integration` (1ee77ea, b29a9ef) |
| Red demo | — | Skipped (owner speed rule 3): no money, permission or filtering logic. Removing either change turns its G09 assertion red by construction (500 vs 422; `order` key missing) |
| Open points | `docs/open-points.md` | `E18-DPC`, `E18-WALLET-ORDER`, `E18-C10`, `G09-STORAGE`, `DEC-G09` closed; G-09 delivered and final |

## Deviations
- The full replay ran from binaries built before `StorageImport` was added (the solution build could not overwrite the replay's locked DLLs). `import-storage` is a host command with no HTTP route, so the replay result stands; S-052 was re-run on the final build.
- Running `import-storage` on the Railway demo is the owner's step (blocked-access).

## SC coverage
SC-1 build + format · SC-2 G09 · SC-3 affected categories + unit project · SC-4 Application branch covered · SC-5 replay + `deltas/G-09.json` · SC-6 e2e 42/42 · SC-7 open-points, FE-55, triage, deploy guide.
