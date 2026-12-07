# FE-18 — Coupons: image upload works; used-up coupons leave the client list (S-042)

**Affects:** Vue dashboard (coupons screens), Flutter client app (coupons list, apply coupon) · **Change size:** none required · **Since:** S-042

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the user sees |
|---|---|---|---|
| Dashboard: create a coupon with an image | **500** | 201, image stored | The coupon with its image |
| Dashboard: create with `is_active` or `num_of_used` empty | **500** | 201, defaults kept | The coupon |
| Dashboard: delete a coupon already used at checkout | Deleted | 422 `fail` "something went wrong" | The coupon stays |
| Client: coupons list | Listed used-up coupons | Only coupons with uses left | Fewer, usable coupons |
| Client: per-user limit | Counted orders | Counts checkouts using the coupon | Same in practice |

Kept as Laravel (do not rely on fixing these client-side): `apply_coupon_on` is always `all`; `check_coupon`'s `shipping_price` is the plain shipping, not the cart's figure; a just-created coupon without `is_active` prints `is_active: false` although it is active (reload shows `true`).
