# FE-31 — Full QC fixes (S-055)

No app change. Three calls the apps already make now work:
1. **Flutter sign-up OTP** — `POST client/verify` without `phone_code` (what the app sends) used to answer 404 in Laravel and in the port; the phone code now comes from `country_id`. Success body unchanged (User with `token`).
2. **Flutter product details** (`release` builds) — `GET v2/client/products/{id}` used to answer 404 (no Laravel branch had it); it now returns the v1 product-details payload.
3. **Any action that sends a push** (order cancel, status changes, …) — a push problem on the server no longer turns a completed action into a 500.
