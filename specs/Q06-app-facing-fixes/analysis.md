# Analysis: Q-06

| Check | Result |
|---|---|
| Every site behind the eleven rows found | client orders `ClientOrderEndpoints.Index` + `ListClientOrders`, notifications `NotificationEndpoints.Index` (F108); `RatingImages` shared by catalogue reviews and every rating route (F118); `IPushNotifier` and its five callers (F119); store details `ClientCatalogEndpoints` + `ClientMainCategories` (F128); `ProviderOrderEndpoints.Index` + `ListProviderOrders` (F227); `HomeHandlers.OrderRows` (F318); provider order and return notifications (E-45a); `ChangeReturnStatus` + `ReturnLine` printer (DEC-S047-6); `HomeHandlers` daily period (DEC-S053-2); every client product query in `ClientCatalogFeatures`, `FavouriteFeatures`, `CartFeatures`, `CheckoutFeatures` (Q02-N2); `OrderMath.ReturnCredit` (Q04-N2) |
| Consumer side read | Flutter client reads `linkss.next` for paging, routes pushes to Notifications without `notify_type`, crashes on a store category without sub-categories, reads review `images` as a list; Vue Provider orders tabs show "15+" without a total; Vue Admin statistics render the answer's rows |
| Spec ↔ tasks | each decision has a task (T002–T012); each row has a test (new Q06 facts or an updated older test with its Q-06 reason); risk-based red demos for the money, security and filtering fixes |
| One declaration | paging keys: `LaravelPaginator.Pages`; status tabs: `ClientOrderEndpoints.AvailableStatus`; push keys: `PushData.Of`; on-sale rule: `AccountStanding.OnSale` (listings and variants); today: `LaravelPeriods.Today`; credit: `OrderMath.ReturnCredit` |
| Consumer contract | no URL or field renamed or removed; added keys only (`links`, `meta`, `linkss`, a statistics row); value fixes (images list, store id/name, reason, VAT); FE-38 |
| Migration | `ReturnRejectReason`: nullable `return_items.reject_reason` `text` (the AppDbContext long-text convention for every `RejectReason` column); existing rows null, printed `""` |
| Goldens | recorded responses never edited; 147 deltas in `deltas/Q-06.json`; two Q-04 deltas on the same return totals superseded and removed |
| Scope moved | none |

No CRITICAL/HIGH findings open.
