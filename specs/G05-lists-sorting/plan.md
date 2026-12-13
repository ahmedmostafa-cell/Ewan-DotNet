# Plan: G-05

| File | Change | FR |
|---|---|---|
| `src/Ewan.API/Endpoints/Categories/CategoryEndpoints.cs` (`Browse`) + its query | When `page` is present (provider user): page the main categories (15) and answer `LaravelPaginator.ResourceCollection(...)` with the same item resource and `status`/`message`; else unchanged. | FR-1 |
| `src/Ewan.API/Endpoints/Wallets/WalletEndpoints.cs` (`HistoryAsync`) + `ListWalletTransactions` | Pass `side == provider && page sent` → handler pages (15, newest first as today) and returns the total; response adds `links`/`meta` via `LaravelPaginator.ResourceCollection`, keeping `balance`/`currency` for `wallet_transations`. | FR-1 |
| `src/Ewan.API/Endpoints/Orders/ProviderOrderEndpoints.cs` (`ChangeStatus`) | `message` = `api.orders.status_not_allowed_for_store` on the refused outcome; keep 200 + `fail`. | FR-2 |
| `Lang/ar.json`, `Lang/en.json` | New key (decision 2). | FR-2 |
| `src/Ewan.Application/Features/Orders/*` | `OrderFilter` (or `ListProviderOrders`) carries `Sorted`; `OrderQueries.Page` gets an ascending variant used only when `old_to_new` (one declaration of the order keys). Endpoint reads `sorted`. | FR-3 |
| `src/Ewan.Application/Features/Products/OwnProductFeatures.cs` (`sorted` switch) | `"old_to_new" => query.OrderBy(p => p.CreatedAt)` with `ThenBy(p => p.Id)` (the shared `ThenByDescending(Id)` must not apply to it). | FR-3 |
| `frontend-handoff/FE-51-lists-sorting.md`, `docs/open-points.md`, `deltas/G-05.json` | Notes, rows, deltas. | FR-4 |

## Tests (`Category=G05`)
1. Provider categories with/without `page`; `meta.total`, `last_page`; second page.
2. Provider `wallet_transations` with `page` → paged + `balance`/`currency` kept; without → unchanged; client route with `page` → unchanged.
3. Provider `all_transations` with/without `page`.
4. Refused status (`status` valid but no transition) → 200, `fail`, message (ar, en).
5. `provider/orders?sorted=old_to_new` → ascending, paging and filters still apply; no `sorted` → newest first.
6. `own_products?sorted=old_to_new` → ascending (V2 and V1); popular sorts unchanged.

## Verification
Build `--no-incremental` → G05 → affected categories → unit project → format → full contract replay. Red demos: R1 old_to_new ignored → test 5 fails; R2 own-products ascending removed → test 6 fails; R3 page ignored on wallet → test 2 fails.
