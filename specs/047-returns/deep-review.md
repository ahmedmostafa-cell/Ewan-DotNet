# Deep review: S-047 returns (self-review, loop policy)

Scope read: `ReturnFeatures.cs`, `ReturnEndpoints.cs`, `ClientOrderView.cs` (return on the view, after-returned total), `ClientOrderFeatures.cs` (list `item_returned`), `ClientOrderEndpoints.cs` (`ReturnLine`, shared `NotifyProviderAsync`), `OrderMoney.cs` (`RestockAsync`, bounded `RefundAsync`), `OrderPeople.cs` (`ProviderViewsAsync`), `ProviderOrderFeatures.cs` (call site), `IAppDb.cs`, migration `ReturnFields`, lang ar/en, `Program.cs`, `ReturnEndpointTests.cs`, golden scenario. Frontends: Ewan-Vue-Admin / Ewan-Vue-Provider `feature/ui-unified-shell`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH (Laravel) | A pending order could be returned, then cancelled: stock and money released twice | Only delivered/finished orders are returnable (decision 3); red R1 |
| 2 | HIGH (Laravel) | Acceptance credited the client wallet whether or not money was ever captured, and debited the provider's deposit wallet | Refund bounded by the order's captured allocations (cumulative, per allocation); vendor ledger reversal instead of a provider wallet debit (decision 4); red R5, R6 |
| 3 | HIGH (Laravel) | One request could list the same order line twice (each within the line's quantity), so acceptance restocked more than was sold | `distinct` on `items.*.id` (decision 2) |
| 4 | MEDIUM | Two concurrent decisions on one line could both apply | Conditional `pending → decided` update; a decided line is 404 (decision 8); red R3 |
| 5 | MEDIUM (Laravel) | Missing `items`, unknown line, negative quantity → 500 | Validation failures (decision 2) |
| 6 | MEDIUM (escalated) | E3 coupon-percentage credit (value coupons give odd or negative percentages) | Ported as-is; a negative credit refunds nothing (refund never below zero); red R7 pins the Laravel figure |
| 7 | LOW (Laravel) | `rejected_reason` required but never stored | Reproduced, flagged for the owner (decision 6) |
| 8 | LOW | Images are written before the insert; a lost race leaves orphan files | Accepted (rare; files under `return_orders/`) |
| 9 | LOW | Unfiltered dashboard list total depends on the seed (.NET contract seed ≠ Laravel dump) | Golden uses filtered lists only; tests cover the unfiltered list |

No CRITICAL/HIGH open.
