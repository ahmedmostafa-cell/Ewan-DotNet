# Implementation Plan: S-042
| Path | Content |
|---|---|
| `Domain/Model/Commerce.cs` + migration `CouponLimitsNullable` | `MaxUsedNum`, `MaxUsedForUser` → `int?` (SQL read: two `MODIFY COLUMN … int NULL`, no backfill) |
| `Features/Coupons/CouponFeatures.cs` | `DashboardCoupons`, `FindCoupon`, `SaveCoupon` (→ `SavedCoupon`), `DestroyCoupon`, `ClientCoupons`, `CouponRefusal` |
| `Features/Carts/CartFeatures.cs` | `CheckCoupon` (refusal, then the cart priced with plain shipping) |
| `Endpoints/Coupons/CouponEndpoints.cs` | the 6 coupon routes; SimpleCouponResource, CouponResource, client CouponResource |
| `Endpoints/Carts/CartEndpoints.cs` | `POST client/check_coupon` |
| `Validation/LaravelValidator.cs` | `date`, `after` (date or field), `LaravelDate` |
| `IAppDb` | `CouponTargets`, `CouponUsers`, `CouponSegments`, `CouponRedemptions` |
| Golden `S-042/coupons/coupons` | recorded from Laravel (39 steps) |
| Integration `CouponEndpointTests` (S042) | 2 tests, 100% of the new code alone; unit test for `date` / `after` |
