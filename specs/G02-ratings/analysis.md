# Analysis: G-02

| Check | Result |
|---|---|
| Every site found | `OwnAsync`/`MyRate` (shared by client and provider `my_rates`), `DashboardIndex` + `ListDashboardRatings`, `Store` + `StoreRating`; notification pattern `ClientOrderEndpoints.cs:170-182`; `ClientOrderEndpoints.Avatar` (internal, reusable); `RatingImages` shared helper |
| Consumer side read | Vue Provider notification types fall back to `management` for unknown ones (FE-48 needed); Vue Admin ratings screen reads every page (B4); Flutter sends whole stars and reads `client/my_rates` (left unchanged) |
| Spec ↔ plan ↔ tasks | FR-1 → T003; FR-2 → T004; FR-3 → T005; FR-4 → T006, T007; FR-5 → T012; FR-6 → T008, T009; SC → T010–T014 |
| One declaration | rating images `ClientCatalogEndpoints.RatingImages`; avatar `ClientOrderEndpoints.Avatar`; push keys `PushData.Of`; Riyadh window `OrderQueries.Window`; the whole-star bucket declared once and used by filter and counts |
| Consumer contract | additions only (`images`, `user`, `order`, `summary`, new notification type); no key renamed or removed; `client/my_rates` untouched |
| Schema | none |
| Goldens | `S-048/ratings` covers all three routes → `deltas/G-02.json` |
| Test category | existing rating tests are `Category=S048` (`RatingEndpointTests.cs:14`) |
| Scope moved | none |

## Findings applied
- **F1 (medium, applied):** fractional ratings (API accepts `numeric`) would fall outside exact-match star counts; decision 2 buckets by whole star and is used by both filter and summary.
- **F2 (low, applied):** `rate[]` reaches the endpoint as a `PhpMap`, not a list; the plan names the input type.
- **F3 (low, applied):** a summary computed after the star filter would make the tabs show only the open tab's figures; decision 3 fixes the order (test 3, red demo R2).

No CRITICAL/HIGH findings open.
