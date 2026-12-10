# FE-46 — Targeted coupons (F-08)

## Dashboard (coupon create / edit)
- Audience picker → `audience`: `everyone` (default) | `users` | `segments`.
- `users`: a user search-select (clients and providers) → `user_ids[]` (required for this mode).
- `segments`: checkboxes → `segments[]` from `new_customers` (clients without a delivered/finished order), `clients`,
  `providers` (required for this mode).
- Without `audience` an update keeps the current targets. The single-coupon answer (show/store/update) now ends with
  `audience`, `user_ids`, `segments` to fill the form.
- Saving an active, unexpired targeted coupon notifies its new recipients (once per chosen user; per added segment).

## Client app
- `GET client/coupons` already returns only the coupons the caller may use (send the token).
- `check_coupon` / checkout may answer 422 "This coupon is not available to you".
- New notification `notify_type: "coupon"`, `notify_id` = coupon id (database list and push): open the coupons screen.
