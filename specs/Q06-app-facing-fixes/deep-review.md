# Deep review: Q-06 app-facing fixes (self-review, loop policy)

Scope read: `ClientOrderEndpoints.cs`, `ProviderOrderEndpoints.cs`, `ClientOrderFeatures.cs`, `ProviderOrderFeatures.cs`,
`LaravelPaginator.cs`, `NotificationEndpoints.cs`, `ClientCatalogEndpoints.cs`, `ClientCatalogFeatures.cs`,
`FavouriteFeatures.cs`, `CartFeatures.cs`, `CheckoutFeatures.cs`, `AccountStanding.cs`, `SideEffectContracts.cs`,
`FcmPushNotifier.cs`, the five push callers, `ReturnEndpoints.cs`, `ReturnFeatures.cs`, `OrderMath.cs`, `HomeFeatures.cs`,
`Commerce.cs`, `AppDbContext.cs` + migration `ReturnRejectReason`, lang files, every changed test, matrix rows, FE-38.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | The spec planned `reject_reason` as `varchar(255)`; the model convention maps every `RejectReason` property to `text`, and an explicit `HasMaxLength` would have made this one column differ from `orders.reject_reason`. | Followed the convention (`text`, nullable); the 225-character validation still bounds it; decision 8 updated. |
| 2 | MEDIUM | `ReturnCredit` adding a zero VAT turned `0` into `0.00` (decimal scale), which prints as PHP's `0.00` where Laravel printed `0` (the Q-04 negative-zero fact caught it). | VAT is added only when it is non-zero; unit fact for a VAT that rounds to 0.00. |
| 3 | MEDIUM | A refused store's cart lines are hidden but stored; checkout buys only the shown lines and then deletes the whole cart (Laravel's behaviour), so hidden lines are lost at the next checkout. | Accepted and documented (decision 10, FE-38): a store refused at checkout time cannot be bought from; keeping orphan lines past a purchase has no use. |
| 4 | MEDIUM | Q-04's two deltas on `total_price_after_returned` (S-047 steps 55, 58) went stale: the value now also carries the VAT credit. | Removed from `deltas/Q-04.json`; the Q-06 delta reason names both fixes. |
| 5 | LOW | A soft-deleted store's listings were reachable on the product page with `provider` null (an older test pinned it); they now 404 as not on sale. | Intended (a deleted account is not in good standing); the test now asserts the 404 and keeps the no-category and deleted-product paths on a live store. |
| 6 | LOW | The order-list total runs one extra `COUNT` query per page. | Same filter as the page query, indexed on user/provider; acceptable for a list. |
| 7 | LOW | `StoreNameOf` is one more query per status change / return decision. | Notification path only; keeps the store name out of the auth user object. |
| 8 | INFO | The client app reads `linkss` (typo); both `links` and `linkss` are printed. | Decision 1: no app change needed; `links` is ready if the app is ever fixed. |

Red demos (`evidence/red/`, risk-based per the owner's 2026-12-10 rule): R3 iOS push without data, R8 rejection reason
dropped, R9 daily earnings back to "this second", R10 refused stores on sale, R11 no VAT on returns — each turns its
target facts red; sources restored and rebuilt. Cosmetic rows (paging keys, images list, store id/name, statistics row,
store name in texts) are pinned by their facts and the goldens without a red demo.
