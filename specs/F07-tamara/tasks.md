# Tasks: F-07 — Tamara

- [x] T001 Ground check (spec table): F-06 flow Tabby-only; ledger ready; no Laravel code.
- [x] T002 Generalise F-06: `IInstallmentGateway` + records (`InstallmentPayments.cs`), `InstallmentHandlers`, `InstallmentEndpoints` (3 routes per gateway), `InstallmentRefundWorker` (`Payments:RefundIntervalSeconds`), `GatewayHttp` shared plumbing; `TabbyGateway` on the contract (status → state).
- [x] T003 `TamaraGateway` + `TamaraOptions` (session, lookup, authorise + capture, cancel, simplified refund, HS256 notification token); DI.
- [x] T004 Checkout pay types from the gateways that are on; `OrderMoney` refunds every instalment method to its gateway.
- [x] T005 Lang: `installments_rejected.{tabby,tamara}`; refund notice names the gateway per language.
- [x] T006 `FakeTamara` + `WithTamara`; `CheckoutEndpointTests.Tamara.cs` (F07, 2 tests); F-06 tests updated for the renames only, passing.
- [x] T007 Red demos R1–R5.
- [x] T008 Runbook "Tamara" + shared refund interval, approved routes (3), register (BA-06 closed, DEC-F07, FE-45), matrix, FE-45.
- [x] T009 Pre-push: unit, format, affected suites, full contract replay.
