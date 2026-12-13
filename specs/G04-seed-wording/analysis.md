# Analysis: G-04

| Check | Result |
|---|---|
| Sites | demo seed `CatalogueAsync`/`NewCategory`; `CategoryExtraHandlers` (`get_categories_features`); building patch files (8); `ar.json`/`en.json` `validation.attributes`; `DeliveryAgentEndpoints.Destroy` + `DestroyDeliveryAgent`; `RateTitleList` + endpoint |
| Consumer | Vue Admin product form offers whatever `get_categories_features` returns; category list shows the flags; no consumer parses the C11/C12 texts |
| Spec ↔ plan ↔ tasks | FR-1 → T003; FR-2 → T004; FR-3 → T005; FR-4 → T006; FR-5 → T007; FR-6 → T008; FR-7 → T009, T010; FR-8 → T013 |
| One declaration | clothing rule once in the seeder; root lookup reused from `CategoryCatalog` (as `ProductRequestChecks.Root`) |
| Contract | `get_categories_features` may return fewer items (decision 2) — a bug fix under rev 4 §2; texts change; one optional query parameter |

## Findings applied
- **F1 (high, applied):** fixing only the seed leaves the options endpoint offering colours the save refuses for admin-made categories; decision 2 added.
- **F2 (medium, applied):** en.json shows raw keys for the same attributes; decision 4 covers en too.
- **F3 (medium, applied):** the patch repeats C9; decision 3 moves the paint flags to the root and adds a test.

No CRITICAL/HIGH findings open.
