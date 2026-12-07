# Implementation Plan: S-041
| Path | Content |
|---|---|
| `Features/Carts/CartFeatures.cs` | `ShowCart`, `AddToCart`, `UpdateCartCount`, `DeleteCartItem`, `ClearCart`, `Reorder`; `cartResponse` pricing (coupon, VAT, distance/city shipping, free-shipping threshold) |
| `Endpoints/Carts/CartEndpoints.cs` | the 6 routes; CartResource, CartItemResource, SimpleProductDetailResource, SimpleStoreResource; refusals |
| `Validation/LaravelValidator.cs` | `required_if` (null/boolean strict, others loose) |
| `IAppDb` | `Coupons` |
| Golden `S-041/carts/carts` | recorded from Laravel (34 steps; Laravel's empty-cart 500s left out — decision 1) |
| Integration `CartEndpointTests` (S041) | 3 tests, 100% of the new code alone; unit test for `required_if` |
