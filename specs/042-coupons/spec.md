# Feature Specification: S-042 — coupons (dashboard CRUD, client list, check_coupon)

**Story:** S-042 · **Branch:** `p26-coupons` (stacked on S-041) · **Scope:** hybrid (one migration: two columns made nullable)

## Ground check (exists vs missing)
- Exists: `coupons` (+ `coupon_targets`, `coupon_users`, `coupon_segments`, `coupon_redemptions` from the design), `checkouts`, the S-041 cart pricing (`AnswerAsync`, coupon preview), `LaravelUploads` / `IPublicDisk`, the `coupon.*` dashboard permissions.
- Missing: the 7 routes; `IAppDb` sets for targets/users/segments/redemptions; the validator's `date` and `after`; nullable `max_used_num` / `max_used_for_user` (Laravel's columns are nullable, ours were not).

Laravel (origin/release `Api/Dashboard/Coupon/CouponController`, `CouponRequest`, `CouponResource`, `SimpleCouponResource`, `Api/Client/Coupon/CouponController`, `Client/Coupon/CouponResource`, `CheckCouponRequest`, `CartController@checkCoupon`): dashboard index 15 per page newest first, filtered by `whereDate(start_at|end_at)` and `code`; store 201 `success_add`; update 200 `success_update`, or 422 `something_went_wrong_please_try_again` when the update throws; delete `{status success, data null, messages deleted_successfully}`. Client list 6 per page. `check_coupon` checks activity, usage, per-user usage and the date window (the last failure wins), then prices the cart with the coupon.

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1:** `max_used_num` and `max_used_for_user` are nullable, as in Laravel (migration `CouponLimitsNullable`).
- **Decision 2:** the dashboard image upload works (stored under `images/coupons`, the replaced one deleted). Laravel's `Coupon::create($validated)` wrote an `image` column that does not exist (500).
- **Decision 3:** dates are Riyadh wall-clock input, stored as UTC, printed back in Riyadh (`Y-m-d`, `H:i`).
- **Decision 4:** the client list shows coupons with uses left (`max_used_num > num_of_used`). Laravel compared `max_used_num` with the **string** `'num_of_used'`, i.e. `> 0`, so used-up coupons stayed listed.
- **Decision 5:** on store, a null `is_active` / `num_of_used` keeps the column default (Laravel inserted NULL: 500). A store without `is_active` still prints `is_active: false` (Laravel answers with the in-memory model) while the row is active — parity. On update, nulling a NOT NULL column answers Laravel's caught 422.
- **Decision 6:** a coupon that was redeemed cannot be deleted (422 fail); otherwise its targets, users and segments are deleted with it, then its image.
- **Decision 7:** `apply_coupon_on` is always `all` and `apply_ids` is ignored — Laravel's request forces it; the misspelled `applly_coupon_on` the resource tests is never set, so the product/category lists print empty.
- **Decision 8:** a user's uses are their checkouts that redeemed the coupon (Laravel counted their orders with the code).
- **Decision 9:** kept from Laravel: a null `max_used_num` counts as used up in `check_coupon`; `check_coupon` prints the plain shipping (not the cart's 75% × providers); refusals answer `{status fail, message, data null}` 422.
- **Decision 10:** a coupon without dates (seeded only; Laravel's columns are NOT NULL) prints null dates and is refused as out of its window.

## Requirements
- FR-001: the 7 routes match Laravel's statuses, envelopes, resources and messages (golden).
- FR-002: decisions 1–10.
