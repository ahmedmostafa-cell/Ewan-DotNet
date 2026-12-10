# Tasks: F-06 — Tabby

- [x] T001 Ground check (spec table): no Laravel code; ledger tables ready; Tap pattern to follow; refunds credited the wallet only.
- [x] T002 `ITabbyGateway` + records (Application/Payments); `TabbyGateway` + `TabbyOptions` (Infrastructure), DI.
- [x] T003 `TabbyHandlers`: start, confirm (row lock, re-read, exact amount, capture once), webhook (secret, once), refund run.
- [x] T004 Checkout accepts `tabby` only with the key; `OrderMoney.RefundAsync` requests Tabby refunds instead of crediting the wallet; returns refund every non-cash order.
- [x] T005 `TabbyEndpoints` (3 routes), `TabbyRefundWorker` hosted service, `Program.cs`.
- [x] T006 Lang en/ar (5 keys); `IAppDb.PaymentEvents`.
- [x] T007 `FakeTabby` + `WithTabby`; `CheckoutEndpointTests.Tabby.cs` (F06, 3 tests); matrix resolver reads partial `Type.*.cs` files.
- [x] T008 Red demos R1–R5.
- [x] T009 Runbook "Tabby", approved routes (3), register (BA-05 closed, DEC-F06, FE-44), matrix, FE-44.
- [x] T010 Pre-push: unit, format, affected suites, full contract replay.
