# Analysis: G-03

| Check | Result |
|---|---|
| Sites | `DashboardProductEndpoints.Details`/`Product`/`SimpleProduct`/`SizeGuide`; `OwnProductEndpoints.Save`; update path `DashboardProductFeatures.cs:594-598` |
| Spec ↔ plan ↔ tasks | FR-1 → T003; FR-2 → T004; FR-3 → T005; FR-4 → T009; FR-5 → T006 |
| One declaration | size guide lookup shared by URL and id; money printed as `(double)` like the other resources |
| Contract | additions only; V1 save untouched |
| Goldens | S-035/S-036/S-037 → `deltas/G-03.json` |

## Findings applied
- **F1 (low, applied):** B6 could be read as the store's listing price; decision 1 states the catalogue variant price (what the update endpoint writes).
- **F2 (low, applied):** B8 on a revision: the status is the revision's (`pending`), stated in decision 3.

No CRITICAL/HIGH findings open.
