# Deep review: S-045 provider orders (self-review, loop policy)

Scope read: `ProviderOrderFeatures.cs`, `OrderMoney.cs` (extracted from S-044), `ClientOrderFeatures.cs` (call sites), `ClientOrderView.cs` (timeline filter), `ClientOrderEndpoints.cs` (shared printer), `ProviderOrderEndpoints.cs`, `IAppDb.cs`, `Program.cs`, `ProviderOrderEndpointTests.cs`, golden scenario. Frontend cross-check: Ewan-Vue-Provider `feature/ui-unified-shell` (PR #43) `orderActions.js`, `orderAnalytics.js`.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH (Laravel) | `preparing`/`in_the_way`/`delivered`/`finished` acted on any order id; `finished` paid the order's provider wallet | Ownership + transition table in one conditional update (decision 1); red R1, R2 |
| 2 | HIGH (Laravel) | Earnings paid to the provider wallet on `finished`, cash orders debited it — contradicts R-01 §7.7/§8.6 | Vendor ledger `sale`/`commission` once on delivery, unique source keys (decision 3); red R4 |
| 3 | HIGH (Laravel) | Reject refunded every wallet order's total and paid card totals regardless of capture | Shared `OrderMoney.ReleaseAsync`: captured, unrefunded allocations only (decision 5); red R5 |
| 4 | MEDIUM (Laravel) | `provider_cancel` always 500; its reason never validated (trailing space) | Works; validated like reject (decision 5); red R6. The new UI already sends `rejected_reason` |
| 5 | MEDIUM | First draft printed the store name in pushes and marked provider steps done in the timeline — both replay-compared, client-visible changes | Kept Laravel's output; escalations E-45a/E-45b (decisions 6, 7) |
| 6 | LOW | Commission uses the order's stored `app_percentage`; Laravel's `app_price` uses the rate on the whole total (incl. shipping/VAT). With no `app_percentage` setting the stored % is 0 while checkout's rate defaults to 1 | By design per R-01 (commission on the sale only); recorded for the accountant story |
| 7 | LOW | One loader query set per order (N+1, ≤15 a page) | Same as S-044; acceptable at page size 15 |
| 8 | INFO | Delivery agents' orders are refused at `delivered` (decision 2); red R3 | — |

Concurrency: every transition is a conditional `UPDATE … WHERE status IN (…)`; a double tap or concurrent client cancel yields 404, never a double refund or double ledger posting (unique `source_key` as a backstop).
No CRITICAL/HIGH open.
