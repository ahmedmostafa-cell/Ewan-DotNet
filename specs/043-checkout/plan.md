# Implementation Plan: S-043
| Path | Content |
|---|---|
| `Domain/Model/Commerce.cs` + migration `OrderAppPrice` | `Order.AppPrice` decimal (read the SQL: one `ADD app_price`, default 0) |
| `Features/Orders/CheckoutFeatures.cs` | `PlaceOrder` (pre-checks → validation → stores → per-provider orders, stock, coupon, wallet, notifications) → `CheckoutOutcome`; `ConfirmCardPayment` → `PaymentOutcome` |
| `Features/Orders/ClientOrderView.cs` | loads an order (or checkout projection) for printing: address, items + variants + ratings, history |
| `Features/Carts/CartFeatures.cs` | share `CouponPrice`, `UnitPrice`, `Distance`, the cart loader (internal) |
| `Endpoints/Orders/ClientOrderEndpoints.cs` | the 2 routes; `OrderResource`, `OrderPriceResource`, `OrderItemResource` (reused by S-044) |
| `IAppDb` | `Checkouts`, `Orders`, `OrderItems`, `OrderStatusHistory`, `Payments`, `PaymentAllocations`, `Wallets`, `WalletTransactions` as needed |
| Golden `S-043/checkout/checkout` | recorded from Laravel: single-provider refusals, validation, cash/wallet/card checkout, `is_payment` branches |
| Integration `CheckoutEndpointTests` (S043) | multi-provider projection, wallet totals, coupon once, notifications, stock race, payment scopes, replays |
