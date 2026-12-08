# Plan: S-047

- Migration `ReturnFields` (`returns.emoji`, `return_items.accepted_price`); `IAppDb.ReturnItems`.
- `ClientOrderView.Return` (lines with their order line, images) and `ClientOrderPrices.AfterReturned`; `ClientOrderSummary.Returned` (client list `item_returned`).
- `OrderMoney`: `RestockAsync` extracted; `RefundAsync` refunds what each captured allocation has left, optionally up to a limit, with a caller key and return id.
- `OrderPeople.ProviderViewsAsync` shared by S-045 and the returns.
- `Features/Orders/ReturnFeatures.cs`: `StoreReturn`, `ListProviderReturns`, `ChangeReturnStatus` (E3 price, accept money, status settle), `ListDashboardReturns`, `ShowDashboardReturn`.
- `Endpoints/Orders/ReturnEndpoints.cs` + `ClientOrderEndpoints` (`ReturnLine`, `item_returned`, `total_price_after_returned`, shared `NotifyProviderAsync`).
- Lang: `api.messages.the_order_can_be_returned_after_delivery` (ar/en).
- Golden `S-047/returns` (seed `full+checkout+media`); `ReturnEndpointTests` (Trait S047).
