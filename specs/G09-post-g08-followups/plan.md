# Plan: G-09

| File | Change | FR |
|---|---|---|
| `Features/People/DashboardPeopleFeatures.cs` | Unknown account → `false` (the endpoint's 422 `Failed`) instead of throwing. | FR-1 |
| `Endpoints/Wallets/WalletEndpoints.cs` | `OrderRef(t)` = `{"id": order_id}` or null; used by `Movement` (after `type`) and `DashboardMovement` (replaces the constant null). | FR-2 |
| `Hosting/StorageImport.cs` (new), `Hosting/HostCommands.cs`, `Program.cs` | `import-storage` command: parse, download, prefix strip, zip-slip check, extract. | FR-3 |
| `e2e/tests/admin/functional.spec.ts`, `e2e/tests/provider/functional.spec.ts`, `docs/qc/e2e/report.md` | C10. | FR-4 |
| `docs/open-points.md`, `OpenPointsRegisterTests`, `FE-55`, `fe-reply-2026-12-16-triage.md`, `docs/deploy/README.md`, `deltas/G-09.json` | Rows, final story, handoff, triage, demo package step, replay deltas. | FR-5 |

## Tests (`Category=G09`)
1. `ReturnEndpointTests.G09_wallet_lists_name_the_order_of_a_return_credit_and_null_otherwise` — accepted cash return credit + a movement without order: client `wallet_transations`, `all_transations` and dashboard `transactions/{id}` print `{"id": order}` and `null`.
2. `DashboardPeopleEndpointTests.Provider_lists_filter_by_store_and_parent_category_links_can_be_removed` (S033 + G09) — unknown `user_id` → 422 `fail`, `data` null.
3. `StorageImportTests` (unit) — Laravel prefix + overwrite, prefix variants, zip-slip refuses everything, URL download removed after, HTTP error and non-zip page, missing file / source / storage root. `HostCommandsTests.Parse_…` gains `import-storage`.

## Verification
Build → G09 → affected categories → unit project → format → full contract replay → e2e (local stack, both portals). Red demo: skipped (no money, permission or filtering logic; owner speed rule 3).
