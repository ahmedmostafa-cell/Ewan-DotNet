# Plan: Q-04

- `Application/Payments/TapPayments.cs` — `ITapGateway` (enabled flag, currency, charge lookup), `TapCharge`, `TapLookup`
  (the one place that decides whether an id pays an amount: `Pays`, `Captured`, `MoneyTaken`, `NeedsReview`) and
  `TapVerifier` (asks Tap only when configured; logs every payment it cannot verify). Registered scoped in `AddApplication`.
- `Infrastructure/Payments/TapGateway.cs` — `TapOptions` (section `Tap`: `SecretKey`, `BaseUrl`, `Currency`, `Timeout`) and
  the typed client on the named `HttpClient` "tap": `GET charges/{id}`, Bearer secret key, linked 10 s timeout; any failure
  is "no charge"; keeps only `id/status/amount/currency` as `gateway_response`. Wired in `AddInfrastructure` from
  configuration (`Tap__SecretKey` env).
- `Features/Orders/CheckoutFeatures.cs` — `ConfirmCardPayment`: lookup for a new id; captured money for a paid/cancelled
  order kept unallocated; payable order pays the checkout total, or its own total, or is refused (decisions 1, 3, 4).
  `OrdersAsync`: shipping free by `CartHandlers.FreeShippingAsync` over the checkout subtotal (F125).
- `Features/Carts/CartFeatures.cs` — `FreeShippingAsync` (the setting + `OrderMath.FreeShipping`), used by the cart answer.
- `Features/Wallets/WalletFeatures.cs` — `ChargeWallet`: out-of-limit post keeps the money first (F129), then the
  unchanged validation; verified credit or refusal (+ kept mismatch) (F114); `CheckCharge` + `ChargeLimits`;
  `ChargeRules` / `ChargeMessages` declared once for both routes.
- `API/Endpoints/Wallets/WalletEndpoints.cs` — `POST /api/{client,provider}/charge/check`; approved additions (owner S-049).
- `Application/Orders/OrderMath.cs` — `FreeShipping`, `ReturnCredit`; `ReturnFeatures.CreditedPrice` calls it (E3).
- Config/docs: `docker-compose.yml` (`Tap__SecretKey: ${TAP_SECRET_KEY:-}`), `.env.example`, `docs/deploy/README.md`
  (settings rows, "Tap payment verification" runbook, owner list).
- Tests: unit `Orders/MoneyCorrectnessTests` (worked examples), `Payments/TapVerificationTests` (fake handler, no network);
  integration facts with Trait Q04 in `CheckoutEndpointTests` (card verification, free shipping), `WalletEndpointTests`
  (top-up verification, limits), `ReturnEndpointTests` (coupon share); `Infrastructure/TapTestHost.cs` (`FakeTap`, the
  fixture's API with the key set). The S-047 coupon test is updated to the new formula and renamed.
- Goldens: none edited; `deltas/Q-04.json` from the S-003 replay.
- Docs: `branch:Q-04:*` rows, FE-36, open-points (six rows closed, new rows, delivered line, counts).
