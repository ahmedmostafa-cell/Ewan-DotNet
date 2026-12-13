# Analysis: G-05

| Check | Result |
|---|---|
| Sites | `CategoryEndpoints.Browse`/`ProviderLinks`; `WalletEndpoints.HistoryAsync`/`ListWalletTransactions` (client + provider share them); `ProviderOrderEndpoints.ChangeStatus`/`ChangeProviderOrderStatus` (refusal only for a status without transition, line ~105); `OrderQueries.Page` (shared by client, dashboard, provider lists); own-products sort switch |
| Consumer | Flutter wallet uses client routes without `page` → untouched by decision 1; Vue Provider builds oldest-first by reversing pages (D16) |
| Spec ↔ plan ↔ tasks | FR-1 → T003, T004; FR-2 → T005; FR-3 → T006, T007; FR-4 → T012; FR-5 → T008, T009 |
| One declaration | paging via `LaravelPaginator`; order keys declared once in `OrderQueries`; the own-products tie-break must follow the direction |
| Contract | nothing changes without the new parameters; D15 message text only |

## Findings applied
- **F1 (high, applied):** wallet routes are shared with the client app; decision 1 limits paging to the provider side.
- **F2 (medium, applied):** the own-products list applies `ThenByDescending(Id)` to every sort; the ascending sort needs `ThenBy(Id)` (plan row).
- **F3 (low, applied):** Laravel ignored `old_to_new` for own products; recorded as a fix in decision 3.

No CRITICAL/HIGH findings open.
