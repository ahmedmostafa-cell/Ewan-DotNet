# Coverage matrix — Ewan manual QC suite

Every story, front-end handoff delta and backend endpoint is listed with the cases that cover it and a status:
**COVERED** (a case exercises it through a live screen) · **PARTIAL** (covered, but the screen does not behave as intended — see the linked finding) · **GAP** (no live UI, or the screen calls a route the .NET API does not have). Nothing is silently dropped: an endpoint without any case is listed in section D.

Source of truth for the per-endpoint rows is the **Traceability** table at the end of each functional file; this page aggregates them. Finding ids (F1xx–F5xx) are explained in [README.md](README.md#qc-findings).

## Summary

- Functional cases: **1452** (1218 built · 142 partial · 92 gap) in 13 files; smoke cases in [smoke.md](smoke.md).
- Traceability rows (feature / endpoint): **431** — COVERED 260 · PARTIAL 82 · GAP 87 · N/A 2.
- .NET routes checked (expanded per verb and per client/provider side, incl. retired web routes): **385**; routes with no row in any file: **5** (section D).

| File | Prefix | Cases | built | partial | gap |
|---|---|---|---|---|---|
| [Client app — account](functional/client-app-account.md) | CA1 | 124 | 113 | 7 | 4 |
| [Client app — shopping](functional/client-app-shopping.md) | CA2 | 118 | 94 | 13 | 11 |
| [Client app — orders & wallet](functional/client-app-orders-wallet.md) | CA3 | 104 | 85 | 12 | 7 |
| [Provider portal — account](functional/provider-portal-account.md) | PP1 | 168 | 151 | 13 | 4 |
| [Provider portal — catalogue & orders](functional/provider-portal-catalogue-orders.md) | PP2 | 129 | 113 | 9 | 7 |
| [Admin — shell & dashboard](functional/admin-shell-dashboard.md) | AD1 | 155 | 132 | 13 | 10 |
| [Admin — access control](functional/admin-access-control.md) | AD2 | 110 | 90 | 10 | 10 |
| [Admin — reference data](functional/admin-reference-data.md) | AD3 | 148 | 117 | 15 | 16 |
| [Admin — settings & content](functional/admin-settings-content.md) | AD4 | 68 | 58 | 7 | 3 |
| [Admin — products](functional/admin-products.md) | AD5 | 83 | 65 | 9 | 9 |
| [Admin — clients & providers](functional/admin-people.md) | AD6 | 72 | 60 | 8 | 4 |
| [Admin — orders & finance](functional/admin-orders-finance.md) | AD7 | 81 | 68 | 11 | 2 |
| [Admin — role matrix](functional/admin-role-matrix.md) | RB | 92 | 72 | 15 | 5 |
| [Admin — delivery & finance](functional/admin-delivery-finance.md) | AD8 | 57 | 7 | 0 | 50 |
| [Client app — payments & delivery](functional/client-app-payments-delivery.md) | CA4 | 27 | 5 | 1 | 21 |
| [Provider portal — finance & delivery](functional/provider-portal-finance-delivery.md) | PP3 | 7 | 3 | 2 | 2 |

## A. Story coverage (S-016 … S-054, R-03/R-04)

The port specs state their requirements as "same routes, shapes and messages as Laravel" plus the reviewed behaviour changes; the user-observable acceptance points are therefore the story's endpoints (section C) and its FE-handoff deltas (section B). Status: COVERED = every traced row covered; PARTIAL = at least one PARTIAL/GAP row next to covered ones; GAP = nothing testable through a live screen.

| Story | Scope | Files (prefix) | Rows | COVERED | PARTIAL | GAP | Status |
|---|---|---|---|---|---|---|---|
| S-016 | countries | AD1, AD2, AD3, AD6, CA1, PP1, RB | 15 | 11 | 3 | 1 | **PARTIAL** |
| S-017 | cities | AD3, CA1, CA2, PP1, RB | 13 | 12 | 1 | 0 | **PARTIAL** |
| S-018 | districts | AD3, PP1, RB | 10 | 7 | 1 | 2 | **PARTIAL** |
| S-019 | content pages | AD4, AD6, CA1, RB | 20 | 19 | 1 | 0 | **PARTIAL** |
| S-020 | settings | AD4, CA1, RB | 18 | 12 | 4 | 2 | **PARTIAL** |
| S-021 | sliders (no spec folder, not implemented in .NET) | AD3, RB | 3 | 0 | 0 | 3 | **GAP** |
| S-022 | categories | AD1, AD3, PP1, PP2, RB | 18 | 11 | 3 | 4 | **PARTIAL** |
| S-023 | colors sizes | AD3, RB | 15 | 11 | 2 | 2 | **PARTIAL** |
| S-024 | features | AD3, RB | 8 | 7 | 0 | 1 | **PARTIAL** |
| S-025 | rate titles reject reasons | AD3, RB | 11 | 7 | 1 | 3 | **PARTIAL** |
| S-026 | client auth | CA1 | 11 | 9 | 0 | 2 | **PARTIAL** |
| S-027 | client account | CA1, CA2 | 17 | 13 | 2 | 2 | **PARTIAL** |
| S-028 | provider auth | AD5, AD6, PP1 | 12 | 8 | 4 | 0 | **PARTIAL** |
| S-029 | provider account | PP1 | 11 | 4 | 2 | 5 | **PARTIAL** |
| S-030 | staff auth managers | AD1, AD2, RB | 22 | 7 | 4 | 11 | **PARTIAL** |
| S-031 | roles permissions | AD2, RB | 13 | 8 | 4 | 1 | **PARTIAL** |
| S-032 | permission labels categories | AD2, RB | 14 | 12 | 1 | 1 | **PARTIAL** |
| S-033 | dashboard clients providers | AD1, AD5, AD6, AD7, RB | 17 | 12 | 4 | 1 | **PARTIAL** |
| S-034 | provider products | PP1, PP2, RB | 8 | 1 | 2 | 5 | **PARTIAL** |
| S-035 | provider own products | PP1, PP2 | 9 | 5 | 2 | 2 | **PARTIAL** |
| S-036 | dashboard products | AD1, AD5, AD6, RB | 16 | 7 | 2 | 7 | **PARTIAL** |
| S-037 | dashboard products v2 | AD1, AD5, AD7, RB | 16 | 5 | 4 | 7 | **PARTIAL** |
| S-038 | product verification | AD5, RB | 5 | 3 | 1 | 1 | **PARTIAL** |
| S-039 | client catalogue | AD3, CA1, CA2 | 16 | 8 | 3 | 5 | **PARTIAL** |
| S-040 | favourites | CA2 | 3 | 2 | 0 | 1 | **PARTIAL** |
| S-041 | carts | AD4, CA2, CA3 | 9 | 6 | 0 | 3 | **PARTIAL** |
| S-042 | coupons | AD7, CA2, RB | 9 | 7 | 2 | 0 | **PARTIAL** |
| S-043 | checkout | AD4, CA2, CA3 | 5 | 5 | 0 | 0 | **COVERED** |
| S-044 | client orders | AD6, CA3 | 5 | 4 | 1 | 0 | **PARTIAL** |
| S-045 | provider orders | AD6, PP1, PP2 | 8 | 4 | 3 | 1 | **PARTIAL** |
| S-046 | dashboard orders | AD1, AD7, RB | 7 | 4 | 3 | 0 | **PARTIAL** |
| S-047 | returns | AD4, AD7, CA3, PP2, RB | 9 | 5 | 1 | 3 | **PARTIAL** |
| S-048 | ratings | AD7, CA2, CA3, PP2, RB | 11 | 5 | 2 | 4 | **PARTIAL** |
| S-049 | wallets | AD4, AD6, CA3, PP1, RB | 13 | 9 | 3 | 1 | **PARTIAL** |
| S-050 | withdrawals | AD1, AD7, CA3, PP1, RB | 9 | 5 | 1 | 3 | **PARTIAL** |
| S-051 | notifications | CA3, PP1 | 11 | 6 | 3 | 2 | **PARTIAL** |
| S-052 | dashboard notifications | AD1, RB | 7 | 4 | 3 | 0 | **PARTIAL** |
| S-053 | home statistics | AD1, PP1, PP2 | 3 | 1 | 1 | 1 | **PARTIAL** |
| S-054 | web routes | AD1 | 2 | 1 | 0 | 1 | **PARTIAL** |
| R-03 | roles & permissions enforcement (specs/R03-roles-permissions) | AD1, AD2, RB | 12 | 0 | 5 | 7 | **PARTIAL** |
| R-04 | harness cleanup / deleted-account tokens (FE-2) | AD1, CA1 | 2 | 2 | 0 | 0 | **COVERED** |

## B. Front-end handoff deltas (FE-1 … FE-30)

Each documented behaviour change of the .NET backend must be exercised by at least one case. IDs below are the cases whose text cites the handoff.

| Handoff | Change | Case IDs | Status |
|---|---|---|---|
| FE-1 | Dashboard permissions are now enforced (R-03) | AD1-008, AD1-009, AD1-183, AD1-200, AD2-132, RB-125 | PARTIAL |
| FE-2 | A deleted account's token is logged out (R-04) | AD1-024, AD2-083, CA1-057, CA1-143, PP1-063, PP1-I10 | PARTIAL |
| FE-3 | Countries: four small behaviour changes (S-016) | AD3-017, AD3-022, AD3-023, AD3-025, AD3-031, CA1-144 | PARTIAL |
| FE-4 | Cities: two small behaviour changes (S-017) | AD3-053 | PARTIAL |
| FE-5 | Districts: edits accept partial data; in-use deletes refused (S-018) | AD3-065, AD3-069, AD3-070, PP1-037, PP1-046, PP1-120, PP1-I09 | PARTIAL |
| FE-6 | Colors & sizes: in-use deletes refused; creates answer 201 (S-023) | AD3-118, AD3-127 | PARTIAL |
| FE-7 | Features: adding values without a list (S-024) | AD3-133, AD3-139 | PARTIAL |
| FE-8 | Reject reasons: clearing a name on update (S-025) | AD3-155, AD3-156 | PARTIAL |
| FE-9 | Permission labels and categories: in-use deletes refused (S-032) | AD2-046, AD2-048, AD2-056, AD2-057, AD2-059, AD2-113, RB-122 | PARTIAL |
| FE-10 | Provider products: clothes catalogue, protected deletes (S-034) | PP2-069 (image delete); every other FE-10 delta has no live UI — the provider portal does not use the store-listing routes | GAP |
| FE-11 | Provider own products: scoped edits, offers, revisions (S-035) | PP2-014, PP2-022, PP2-063, PP2-066, PP2-067 | COVERED |
| FE-12 | Dashboard products and dashboard provider (S-036) | AD5-012, AD5-015, AD5-019, AD5-020, AD5-026, AD5-052, AD5-060, AD5-069, AD6-040, AD6-043, AD6-048, AD6-050 | PARTIAL |
| FE-13 | Dashboard products V2: verified stores, revision approval by edit, permissions (S-037) | AD5-012, AD5-058, AD5-075 | PARTIAL |
| FE-14 | Product verification (V2): permissions, private codes, a working change list (S-038) | AD5-041, AD5-042, AD5-043 | PARTIAL |
| FE-15 | Client catalogue: fewer 500s, private search history, search shows only verified products (S-039) | AD3-209, CA2-030, CA2-041, CA2-042, CA2-051, CA2-055 | PARTIAL |
| FE-16 | Client favourites: no change needed (S-040) | CA2-067 | COVERED |
| FE-17 | Client cart: no more 500 on an empty cart; delete only your own lines (S-041) | CA2-054, CA2-076, CA2-077, CA2-080 | PARTIAL |
| FE-18 | Coupons: image upload works; used-up coupons leave the client list (S-042) | AD7-049, AD7-060, AD7-062, AD7-079, CA2-087 | PARTIAL |
| FE-19 | Checkout: multi-store carts charge and confirm the whole checkout (S-043) | AD7-020, CA2-109, CA2-114, CA2-116, CA2-117, CA2-118, CA3-038 | PARTIAL |
| FE-20 | Client orders: list, details, cancel (S-044) | AD7-080, CA3-015, CA3-024, CA3-027, CA3-029, CA3-031 | PARTIAL |
| FE-21 | Provider orders and status changes (S-045) | PP1-I06, PP2-097, PP2-104, PP2-105, PP2-107, PP2-110, PP2-113 | PARTIAL |
| FE-22 | Dashboard orders (S-046) | AD7-004, AD7-007, AD7-008, AD7-023, AD7-026 | PARTIAL |
| FE-23 | Returns (S-047) | AD7-028, CA3-046, CA3-056 | PARTIAL |
| FE-24 | Ratings (S-048) | AD5-082, AD7-035, CA2-056, CA3-065, CA3-066, CA3-070, CA3-071 | PARTIAL |
| FE-25 | Wallets (S-049) | AD6-030, AD6-031, CA3-096, CA3-098, PP1-170, PP1-176 | PARTIAL |
| FE-26 | Dashboard withdrawals (S-050) | AD7-040, AD7-041, AD7-042, AD7-043, PP1-I04 | PARTIAL |
| FE-27 | Client and provider notifications (S-051) | CA3-077 | COVERED |
| FE-28 | Dashboard notifications (S-052) | AD1-100, AD1-108 | PARTIAL |
| FE-29 | Dashboard statistics, provider home, provider reject reasons (S-053) | AD1-038, AD1-041, AD1-051 | COVERED |
| FE-30 | Web routes (S-054) | AD1-170 … AD1-175 (retired web routes, browser/API fallback rows) | COVERED |

## C. Feature / endpoint matrix (by functional file)

### C.CA1 — Client app — account ([functional/client-app-account.md](functional/client-app-account.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/client/countries | S-016 | CA1-002, CA1-092, CA1-144 | COVERED |
| GET /api/client/all_cities | S-017 | CA2 (providers city filter) | COVERED (in CA2) |
| GET /api/client/country/{country_id}/cities | S-017 | CA1-093, CA1-145 | COVERED |
| GET /api/client/main_category | S-039 | CA1-008 | GAP (no live UI — F102) |
| POST /api/client/register | S-026 | CA1-010, CA1-018…024, CA1-087 | COVERED |
| POST /api/client/verify | S-026 | CA1-011, CA1-012, CA1-025, CA1-034 | COVERED |
| POST /api/client/resend_code | S-026 | CA1-014, CA1-015 | COVERED |
| POST /api/client/edit_number | S-026 | CA1-016, CA1-017 | COVERED |
| POST /api/client/login | S-026 | CA1-030…041, CA1-127 | COVERED (email mode PARTIAL — F101) |
| POST /api/client/forgot_password | S-026 | CA1-045, CA1-046 | COVERED |
| POST /api/client/check_code | S-026 | CA1-045, CA1-049 | COVERED |
| POST /api/client/reset_password | S-026 | CA1-045, CA1-047, CA1-048 | COVERED |
| POST /api/client/logout | S-026 | CA1-055, CA1-059 | COVERED |
| POST /api/client/social-login | S-026 | CA1-150 | GAP (not in .NET, no UI) |
| POST /api/contributor/fcm_update | S-026 | CA1-151 | GAP (not in .NET — FN-2) |
| GET /api/client/profile | S-027 | — | GAP (no live UI calls it; the app uses the stored user) |
| POST /api/client/profile | S-027 | CA1-061…068 | COVERED |
| POST /api/client/add_phone | S-027 | CA1-070…073 | PARTIAL (F104) |
| POST /api/client/verify_phone | S-027 | CA1-071, CA1-072 | COVERED |
| POST /api/client/edit_password | S-027 | CA1-075…079 | COVERED |
| POST /api/client/is_allow_notification | S-027 | CA1-080, CA1-081 | COVERED |
| POST /api/client/update_lang | S-027 | CA1-082 | COVERED |
| DELETE /api/client/delete_my_account | S-027 | CA1-085…088 | COVERED |
| GET /api/client/count_of_values | S-027 | CA1-120, CA1-121 | PARTIAL (guest — F124) |
| GET /api/client/addresses | S-027 | CA1-090 | COVERED |
| POST /api/client/addresses | S-027 | CA1-091…097 | COVERED |
| PUT /api/client/addresses/{address} (app: POST + `_method=put`) | S-027 | CA1-098 | COVERED |
| GET /api/client/addresses/{address} | S-027 | — | GAP (no live UI) |
| DELETE /api/client/addresses/{address} | S-027 | CA1-100, CA1-101 | COVERED |
| POST /api/client/addresses/{address_id}/is_default | S-027 | CA1-099 | COVERED |
| GET /api/client/about | S-019/S-020 | CA1-106, CA1-109, CA1-110 | COVERED |
| GET /api/client/terms | S-019/S-020 | CA1-107 | COVERED |
| GET /api/client/policy | S-019/S-020 | CA1-108 | COVERED |
| GET /api/client/contact | S-020 | CA1-111, CA1-112 | COVERED |
| POST /api/client/contact | S-020 | CA1-113…117 | PARTIAL (F104) |
| GET /api/client/return_policy | S-020 | — | GAP (no live UI; product details shows `return_policy` from the product payload) |
| 401 for deleted accounts (FE-2) | S-027 / R-04 | CA1-057, CA1-058, CA1-143 | COVERED |

### C.CA2 — Client app — shopping ([functional/client-app-shopping.md](functional/client-app-shopping.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/client/home | S-039 | CA2-001…007 | COVERED |
| GET /api/client/providers | S-039 | CA2-010…013, CA2-017 | COVERED |
| GET /api/client/all_cities | S-017 | CA2-013 | COVERED |
| GET /api/client/providers/{user} | S-039 | CA2-014, CA2-016 | PARTIAL (F128) |
| GET /api/client/get_categories (and `?provider_id=`) | S-039 | CA2-014, CA2-020 | COVERED |
| GET /api/client/categories/{id} | S-039 | CA2-021…023 | COVERED |
| GET /api/client/category/{category_id}/filter | S-039 | CA2-024…027, CA2-030 | PARTIAL (F106) |
| GET /api/client/category/{id}/products (+ `links.next`) | S-039 | CA2-021…032 | PARTIAL (F107) |
| GET /api/client/products/search | S-039 | CA2-036, CA2-037, CA2-042, CA2-043 | COVERED |
| GET /api/client/get_search_history | S-039 | CA2-038, CA2-041 | COVERED |
| GET /api/client/clear_search_history | S-039 | CA2-040, CA2-041 | COVERED |
| GET /api/v2/client/products/{id} (app) | S-039 | CA2-050…057 | GAP (not in .NET — F100) |
| GET /api/client/products/{id} (v1; exists, app does not call it) | S-039 | — | GAP (no live UI on `release`) |
| GET /api/client/provider/{user}/category/{category}/products | S-039 | — | GAP (no live UI) |
| GET /api/client/provider_categories/{provider_id} | S-039 | — | GAP (no live UI) |
| GET /api/client/rates/{provider_product_detail_id} | S-048 | CA2-056 | GAP (reachable only via product details — F100) |
| POST /api/client/products/{id}/fav | S-040 | CA2-060, CA2-061, CA2-063, CA2-065, CA2-067 | COVERED |
| GET /api/client/favourites | S-040 | CA2-062…066 | COVERED |
| GET /api/v2/client/favourites, POST /api/v2/client/products/{id}/fav | S-040 | — | GAP (no live UI; app uses v1) |
| POST /api/client/carts (`_method=GET` get cart) | S-041 | CA2-071, CA2-076, CA2-077 | COVERED |
| POST /api/client/carts (`_method=POST` add) | S-041 | CA2-053, CA2-054 | GAP (blocked — F100) |
| PUT /api/client/carts/update_count (app: POST + `_method=PUT`) | S-041 | CA2-072…074 | COVERED |
| DELETE /api/client/carts/{item_id} (app: POST + `_method=DELETE`) | S-041 | CA2-075, CA2-076 | COVERED |
| DELETE /api/client/carts (clear) | S-041 | — | GAP (no live UI) |
| GET /api/client/carts (plain GET) | S-041 | — | GAP (app always uses POST + `_method=GET`) |
| POST /api/client/carts/reorder/{order_id} | S-041 | CA2-070, CA2-079 | COVERED |
| POST /api/client/check_coupon | S-042 | CA2-090…093, CA2-098 | PARTIAL (F120) |
| GET /api/client/coupons | S-042 | CA2-085…089 | COVERED |
| POST /api/client/orders (checkout) | S-043 | CA2-100…119 | COVERED (multi-store PARTIAL — blocked by F100) |
| POST /api/client/orders/{id}/is_payment | S-043 | CA2-111, CA2-113 | COVERED (F114) |
| GET /api/client/addresses (shipping step) | S-027 | CA2-100, CA2-101 | COVERED |
| Tap goSell SDK + `payment_mode.json` | S-043 | CA2-111, CA2-112 | COVERED (sandbox only) |

### C.CA3 — Client app — orders & wallet ([functional/client-app-orders-wallet.md](functional/client-app-orders-wallet.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/client/orders (+ status tabs, paging) | S-044 | CA3-001…008, CA3-111 | PARTIAL (F108) |
| GET /api/client/orders/{id} | S-044 | CA3-010…015 | COVERED |
| POST /api/client/orders/cancel_order/{order_id} | S-044 | CA3-020…031 | COVERED (multi-store PARTIAL — F100) |
| GET /api/client/reject_reasons | S-044 | CA3-020, CA3-030 | COVERED |
| POST /api/client/orders/{id}/is_payment | S-043 | CA3-035…038 | COVERED (F114) |
| POST /api/client/carts/reorder/{order_id} | S-041 | CA3-040, CA3-041 | COVERED |
| POST /api/client/return_orders | S-047 | CA3-045…055 | PARTIAL (F109) |
| POST /api/provider/change_return_status/{item_id} (refund on accept) | S-047 | CA3-056 | GAP (no web UI — F130) |
| POST /api/client/rates | S-048 | CA3-060…066, CA3-071 | PARTIAL (F111, F126) |
| GET /api/client/rate_titles | S-048 | CA3-061 | COVERED |
| GET /api/client/my_rates | S-048 | CA3-067, CA3-068, CA3-070 | COVERED |
| GET /api/client/rates/show/{rate_id} | S-048 | CA3-131 | GAP (no live UI) |
| GET /api/client/notifications | S-051 | CA3-075…077, CA3-082, CA3-083 | PARTIAL (F108) |
| GET /api/client/notifications/{notification} | S-051 | CA3-078, CA3-079 | COVERED |
| DELETE /api/client/notifications/{notification} | S-051 | CA3-080 | COVERED |
| DELETE /api/client/delete_all_notifications | S-051 | CA3-081 | GAP (no live UI — F112) |
| GET /api/client/notifications/unread_notifications_count | S-051 | CA3-130 | GAP (no live UI — F112) |
| FCM push (server → device) | S-051 | CA3-084…087 | PARTIAL (F119) |
| GET /api/client/wallet_transations | S-049 | CA3-090, CA3-092 | COVERED |
| GET /api/client/all_transations | S-049 | CA3-091 | COVERED |
| POST /api/client/charge | S-049 | CA3-093…096 | PARTIAL (F129; duplicate id API-only) |
| POST /api/client/withdrawals | S-049 | CA3-097…105 | PARTIAL (F113) |
| Admin withdrawal accept/reject (dashboard) → app balance | S-050 | CA3-106, CA3-107, CA3-127 | COVERED |

### C.PP1 — Provider portal — account ([functional/provider-portal-account.md](functional/provider-portal-account.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| POST /api/provider/login | S-028 | PP1-001..019, 180..182 | PARTIAL (F201, F202, F204) |
| POST /api/provider/first_step_for_register | S-028 | PP1-020..028 | COVERED |
| POST /api/provider/verify | S-028 | PP1-029..033, PP1-011 | COVERED |
| POST /api/provider/resend_code | S-028 | PP1-034 | COVERED |
| POST /api/provider/edit_number | S-028 | PP1-035, PP1-036 | COVERED |
| POST /api/provider/second_step_for_register | S-028 | PP1-037..046, PP1-012 | COVERED |
| GET /api/provider/category_tree | S-022/S-034 | PP1-037, PP1-043 | COVERED |
| GET /api/provider/countries | S-016 | PP1-002, PP1-037, PP1-120 | COVERED |
| GET /api/provider/country/{country_id}/cities | S-017 | PP1-037, PP1-038, PP1-120 | COVERED |
| GET /api/provider/city/{city_id}/districts | S-018 (FE-5) | PP1-037, PP1-046, PP1-120 | COVERED |
| POST /api/provider/forgot_password | S-028 | PP1-050..053 | COVERED |
| POST /api/provider/check_code | S-028 | PP1-054..056 | PARTIAL (F200) |
| POST /api/provider/reset_password | S-028 | PP1-057..059 | PARTIAL (blocked by F200 for 966) |
| POST /api/provider/logout | S-028 | PP1-060..062, PP1-065 | COVERED |
| (any) 401 → login, deleted account | FE-2 | PP1-019, PP1-063, PP1-I10 | COVERED |
| GET /api/provider/profile | S-029 | PP1-074, PP1-110 | COVERED |
| POST /api/provider/profile | S-029 | PP1-111..116 | COVERED |
| GET /api/provider/provider_data | S-029 | PP1-117 | COVERED |
| POST /api/provider/provider_data | S-029 | PP1-118..125 | PARTIAL (F212) |
| POST /api/provider/edit_password | S-029 | PP1-126..128 | COVERED |
| POST /api/provider/update_lang | S-029 | PP1-192, PP1-195 | PARTIAL (F208) |
| DELETE /api/provider/delete_my_account | S-029 | PP1-129 | GAP (no live UI, F210) |
| POST /api/provider/is_allow_notification | S-029 | PP1-130 | GAP (no live UI) |
| POST /api/provider/add_phone | S-029 | PP1-130 | GAP (no live UI) |
| POST /api/provider/verify_phone | S-029 | PP1-130 | GAP (no live UI) |
| GET /api/provider/count_of_values | S-029 | — | GAP (no live UI) |
| GET /api/provider/home | S-053 (FE-29) | PP1-090..094, 098..099, 103..104 | COVERED |
| GET /api/provider/orders (alerts, charts, search) | S-045 | PP1-095, 097, 100..102, 077..078 | COVERED |
| GET /api/v2/provider/own_products (alerts, onboarding, search) | S-035 | PP1-096, 098, 078 | COVERED |
| GET /api/provider/notifications | S-051 (FE-27) | PP1-140, 141, 144, 145, 152, 153 | COVERED |
| GET /api/provider/notifications/{notification} | S-051 | PP1-142, 146, 150 | COVERED |
| DELETE /api/provider/notifications/{notification} | S-051 | PP1-147, PP1-148 | COVERED |
| DELETE /api/provider/delete_all_notifications | S-051 | PP1-149 | COVERED |
| Notification type routing (client / provider / product_verification / management) | S-051 | PP1-142, 143, 151, I12 | PARTIAL (F205) |
| GET /api/provider/wallet_transations | S-049 | PP1-160, 164, 165 | COVERED |
| GET /api/provider/all_transations | S-049 | PP1-160..164 | COVERED |
| POST /api/provider/withdrawals | S-049/S-050 (FE-25/26) | PP1-165..174, I01..I04 | COVERED |
| POST /api/provider/charge | S-049 (FE-25) | PP1-176 | GAP (hidden on purpose) |
| GET /api/provider/about, terms, policy; GET/POST contact | S-0xx help | — | GAP (no live UI) |
| Shell: sidebar, quick dock, global search, error pages | UI | PP1-070..083 | COVERED (PP1-079 PARTIAL, F214) |
| Language / RTL | all | PP1-190..197 | PARTIAL (F208, F213) |

### C.PP2 — Provider portal — catalogue & orders ([functional/provider-portal-catalogue-orders.md](functional/provider-portal-catalogue-orders.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/provider/categories/{category_id?} (categories page, filters, form tree) | S-022 | PP2-001..007, 016, 051, I14 | COVERED |
| GET /api/provider/provider/categories, /provider/categories/{id} | S-022 | — | GAP (no live UI) |
| GET /api/v2/provider/own_products (lists, tabs, counts, incomplete, search) | S-035 | PP2-010..020, 025, 026 | COVERED |
| GET /api/v2/provider/own_products/{id} (edit form, details extras) | S-035 | PP2-060, 071, 072, 032 | PARTIAL (F218) |
| POST /api/v2/provider/own_products (add) | S-035 | PP2-040..054 | COVERED |
| PUT/PATCH /api/v2/provider/own_products/{id} (edit, revision, offer, code, images) | S-035 (FE-11) | PP2-061..070 | PARTIAL (F215) |
| DELETE /api/provider/own_products/{id} (row + bulk delete) | S-035 (FE-11) | PP2-021..024, 073 | COVERED |
| GET /api/provider/own_products (V1 list), POST/PUT V1 | S-035 | — | GAP (no live UI; portal uses V2) |
| GET /api/provider/products/{product} (details page) | S-034 | PP2-030..034 | PARTIAL (F214) |
| GET /api/provider/products, POST /api/provider/products, PUT/PATCH/DELETE /api/provider/products/{product} | S-034 (FE-10) | — | GAP (no live UI) |
| DELETE /api/provider/product_detail/{id} | S-034 (FE-10) | — | GAP (no live UI) |
| DELETE /api/provider/products/images/{image} | S-034 (FE-10) | PP2-069 | GAP (no live UI; F215) |
| GET /api/provider/category/{id}/products, GET /api/provider/category/{id}/filter, GET product_categories | S-034 (FE-10) | — | GAP (no live UI) |
| GET /api/provider/search, get_search_history, clear_search_history | S-034 | — | GAP (no live UI; top-bar search is client-side) |
| Product variants (colours/sizes/features) | S-035 | PP2-055 | GAP (F216) |
| GET /api/provider/orders (list, tabs, filters, export, pager) | S-045 | PP2-080..093, 098 | PARTIAL (F221, F227) |
| GET /api/provider/provider_clients (client filter) | S-045 | PP2-083 | COVERED |
| GET /api/provider/orders/{order} | S-045 | PP2-100, 114..119 | COVERED |
| POST /api/provider/change_status/{order_id} | S-045 (FE-21) | PP2-094..097, 101..113 | PARTIAL (F219, F220) |
| Order timeline (`order_status`) | S-045 | PP2-116 | PARTIAL (F222) |
| Print invoice / picking list | UI | PP2-117, 118, 154 | COVERED |
| POST /api/provider/orders, PUT/PATCH/DELETE /api/provider/orders/{order} (500 by design) | S-045 | — | GAP (no live UI; never called) |
| GET /api/provider/reject_reasons | S-053 (FE-29) | PP2-120 | GAP (F225) |
| Return items on the order (`return_order_items`) | S-047 (FE-23) | PP2-130, 131, I11 | COVERED |
| GET /api/provider/return_orders, GET return_orders/{id}, POST change_return_status/{item_id}, POST delete_return_order/{id} | S-047 (FE-23) | PP2-132, 133 | GAP (F223) |
| GET /api/provider/my_rates | S-048 (FE-24) | PP2-134 | GAP (F224) |
| Product verification (admin) → portal tabs / client app | S-035 | PP2-I01..I05 | COVERED |
| Language / RTL | all | PP2-150..154 | COVERED |

### C.AD1 — Admin — shell & dashboard ([functional/admin-shell-dashboard.md](functional/admin-shell-dashboard.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| POST /api/dashboard/login | S-030 | AD1-001..015, AD1-026, AD1-027 | COVERED |
| POST /api/dashboard/logout | S-030 | AD1-020..022, AD1-025 | PARTIAL (F305) |
| GET /api/dashboard/profile | S-030 | AD1-030, AD1-130 | COVERED |
| POST /api/dashboard/update_profile | S-030 | AD1-131..137 | PARTIAL (F310) |
| POST /api/dashboard/change_password | S-030 | AD1-138..142, AD1-182 | PARTIAL (F308) |
| GET /api/dashboard/statistics | S-053 | AD1-030..042, AD1-050..052 | PARTIAL (F301, F318) |
| GET /api/dashboard/notifications (`type`, `page`) | S-052 | AD1-090..093, AD1-101..105 | COVERED |
| GET /api/dashboard/unread-notification-count | S-052 | AD1-090, AD1-091 | COVERED |
| GET /api/dashboard/notifications/{id} (marks read) | S-052 | AD1-094, AD1-106..108 | PARTIAL (F311) |
| POST /api/dashboard/{id}/read_notification | S-052 | AD1-103 | COVERED |
| DELETE /api/dashboard/notifications/{id} | S-052 | AD1-097, AD1-109, AD1-110 | COVERED |
| POST /api/dashboard/notifications (broadcast) | S-052 | AD1-111..126 | PARTIAL (F300, F316) |
| GET /api/dashboard/clients_without_pagination (send form picker) | S-033 | AD1-115..117 | COVERED |
| GET /api/dashboard/countries (profile phone code) | S-016 | AD1-130, AD1-143 | PARTIAL (F304) |
| GET /api/dashboard/orders?status=pending / orders (alerts, charts, search) | S-046 | AD1-043..045, AD1-061, AD1-062 | COVERED |
| GET /api/dashboard/orders/{id} (search by number) | S-046 | AD1-062 | COVERED |
| GET /api/v2/dashboard/products (alerts `needs_verification`, search `keyword`) | S-037 | AD1-043, AD1-063 | PARTIAL (F301, F302) |
| GET /api/dashboard/products?keyword= (chart pictures) | S-036 | AD1-044 | COVERED |
| GET /api/dashboard/withdrawals?status=pending (alerts) | S-050 | AD1-043, AD1-192 | COVERED |
| GET /api/dashboard/category?keyword= (search) | S-022 | AD1-064, AD1-067 | COVERED |
| GET /api/dashboard/client?keyword= (search) | S-033 | AD1-065 | COVERED |
| GET /api/dashboard/provider?keyword= (search) | S-033 | AD1-066 | COVERED |
| GET /api/dashboard/admin_side_bar | S-030 / R-03 | AD1-200 (see AD2-131) | GAP (no live UI) |
| GET /api/dashboard/get_my_permissions | S-030 / R-03 | AD1-200 (see AD2-130) | GAP (no live UI) |
| GET /api/dashboard/get_my_control_permissions | S-030 / R-03 | AD1-200 (see AD2-130) | GAP (no live UI) |
| Rate limiter (60 / min, refusal rendered as 403) | S-010 | AD1-053 | PARTIAL (F312) |
| Dashboard permission gate (403 → Access-denied page) | R-03 | AD1-051, AD1-052, AD1-160, AD1-183 | PARTIAL (F300) |
| Deleted-account token → 401 | R-04 / FE-2 | AD1-024 | COVERED |
| GET /test | S-054 | AD1-170 | COVERED (API fallback) |
| GET / , GET\|POST /dashboard/login, GET /activate/{code}, POST /setPassword, GET /password/reset, POST /password/email, GET /password/reset/{token}, POST /password/reset, POST /logout, GET\|POST /broadcasting/auth | S-054 | AD1-171..175 | GAP (no UI; API fallback) |
| GET /api/dashboard/provider_data, GET /api/dashboard/categories (`/profile/provider`) | — | AD1-144 | GAP (missing in .NET; dead screen) |
| Saved views (browser-only, no endpoint) | — | AD1-080..085 | COVERED |
| Quick-actions dock (browser-only) | — | AD1-075..079 | PARTIAL (F300) |

### C.AD2 — Admin — access control ([functional/admin-access-control.md](functional/admin-access-control.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/role (`page`) | S-031 | AD2-001, AD2-091, AD2-100 | COVERED |
| POST /api/dashboard/role | S-031 | AD2-003..009 | COVERED |
| GET /api/dashboard/role/{role} | S-031 | AD2-010, AD2-016..018 | COVERED |
| PUT/PATCH /api/dashboard/role/{role} (sent as POST + `_method=PUT`) | S-031 | AD2-010, AD2-011, AD2-121 | COVERED |
| DELETE /api/dashboard/role/{role} | S-031 | AD2-013..015 | PARTIAL (F309) |
| GET /api/dashboard/role_not_paginated (admin form) | S-031 | AD2-070, AD2-097 | COVERED |
| GET /api/dashboard/permission (`page`) | S-031 | AD2-020, AD2-021, AD2-093 | COVERED |
| POST /api/dashboard/permission | S-031 | AD2-022..029 | PARTIAL (F307) |
| GET /api/dashboard/permission/{permission} | S-031 | AD2-030, AD2-035 | COVERED |
| PUT/PATCH /api/dashboard/permission/{permission} | S-031 | AD2-030..032 | PARTIAL (F307) |
| DELETE /api/dashboard/permission/{permission} | S-031 | AD2-033, AD2-034 | COVERED |
| GET /api/dashboard/permission_not_paginated | S-031 | AD2-136 | GAP (no live UI) |
| GET /api/dashboard/permission_category_not_paginated (role & permission forms) | S-032 | AD2-003, AD2-022, AD2-092, AD2-123 | COVERED |
| GET /api/dashboard/permission_label (`page`) | S-032 | AD2-040, AD2-095 | COVERED |
| POST /api/dashboard/permission_label | S-032 | AD2-041..043, AD2-096 | COVERED |
| GET /api/dashboard/permission_label/{id} | S-032 | AD2-044 | COVERED |
| PUT/PATCH /api/dashboard/permission_label/{id} | S-032 | AD2-044 | COVERED |
| DELETE /api/dashboard/permission_label/{id} | S-032 | AD2-045..047, AD2-058, AD2-059 | COVERED |
| GET /api/dashboard/permission_label_not_paginated (category form) | S-032 | AD2-054, AD2-094 | COVERED |
| GET /api/dashboard/permission_category (`page`) | S-032 | AD2-050, AD2-102 | COVERED |
| POST /api/dashboard/permission_category | S-032 | AD2-051..054 | COVERED |
| GET /api/dashboard/permission_category/{id} | S-032 | AD2-055 | COVERED |
| PUT/PATCH /api/dashboard/permission_category/{id} | S-032 | AD2-055 | COVERED |
| DELETE /api/dashboard/permission_category/{id} | S-032 | AD2-056..059 | COVERED |
| Side-bar ordering of new label/category (`ordering` = last) | S-032 | AD2-048, AD2-060 | GAP (no live UI; API fallback) |
| GET /api/dashboard/managers (`keyword`, `page`) | S-030 | AD2-065..069, AD2-097 | COVERED |
| POST /api/dashboard/managers | S-030 | AD2-070..078, AD2-084 | COVERED |
| GET /api/dashboard/managers/{manager} | S-030 | AD2-079, AD2-085, AD2-098 | COVERED |
| PUT/PATCH /api/dashboard/managers/{manager} | S-030 | AD2-079..082, AD2-086 | COVERED |
| DELETE /api/dashboard/managers/{manager} | S-030 / FE-2 | AD2-083, AD2-084 | COVERED |
| GET /api/dashboard/managers/{manager}/active | S-030 | AD2-133 | GAP (no live UI; AN-9 call removed) |
| GET /api/dashboard/managers_without_pagination | S-030 | AD2-134 | GAP (no live UI) |
| GET /api/dashboard/users | S-030 | AD2-135 | GAP (no live UI) |
| GET /api/dashboard/get_my_permissions | S-030 / R-03 | AD2-130, AD2-132 | GAP (no live UI) |
| GET /api/dashboard/get_my_control_permissions | S-030 / R-03 | AD2-130, AD2-132 | GAP (no live UI) |
| GET /api/dashboard/admin_side_bar | S-030 / R-03 | AD2-048, AD2-060, AD2-131, AD2-132 | GAP (no live UI) |
| GET /api/dashboard/countries (admin form phone code) | S-016 | AD2-070, AD2-075 | COVERED |
| Permission gate: role/permission/permission_category/permission_label/managers keys superadmin-only | R-03 / FE-1 | AD2-090..105 | PARTIAL (F300) |

### C.AD3 — Admin — reference data ([functional/admin-reference-data.md](functional/admin-reference-data.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/countries | S-016 | AD3-001…007 | COVERED |
| POST /api/dashboard/countries | S-016 | AD3-010…018, 027 | COVERED |
| GET /api/dashboard/countries/{country} | S-016 | AD3-019, 028 | COVERED |
| PUT/PATCH /api/dashboard/countries/{country} (POST + _method=PUT) | S-016 | AD3-020…025 | COVERED |
| PUT /api/dashboard/countries/{country} null-keeps / 9.5 rounding | S-016 / FE-3 | AD3-017, 023 | GAP (no UI path) |
| DELETE /api/dashboard/countries/{country} | S-016 / FE-3 | AD3-030…033 | PARTIAL (F402) |
| GET /api/dashboard/countries_without_pagination | S-016 | AD3-043, 200 | COVERED |
| GET /api/dashboard/country/{country}/cities | S-016 | AD3-202 (admin Providers form) | COVERED |
| GET /api/client/countries, GET /api/provider/countries | S-016 | AD3-200, 201 | COVERED |
| GET /api/dashboard/cities | S-017 | AD3-040…042 | COVERED |
| POST /api/dashboard/cities | S-017 | AD3-043…048 | COVERED |
| GET /api/dashboard/cities/{city} | S-017 | AD3-049, 054 | COVERED |
| PUT/PATCH /api/dashboard/cities/{city} | S-017 / FE-4 | AD3-049…051 | COVERED |
| DELETE /api/dashboard/cities/{city} | S-017 / FE-4 | AD3-052, 053 | PARTIAL (F402) |
| GET /api/dashboard/cities_without_pagination | S-017 | AD3-061, 063 | COVERED |
| GET /api/dashboard/city/{city}/districts | S-017 | AD3-203 | COVERED |
| GET /api/client/all_cities, GET /api/client/country/{country_id}/cities, GET /api/provider/country/{country_id}/cities | S-017 | AD3-202, 204, 205 | COVERED |
| GET /api/dashboard/districts | S-018 | AD3-060…062 | COVERED |
| POST /api/dashboard/districts | S-018 | AD3-063, 064 | COVERED |
| GET /api/dashboard/districts/{district} | S-018 | AD3-065 | COVERED |
| PUT/PATCH /api/dashboard/districts/{district} | S-018 / FE-5 | AD3-065, 066, 070 | COVERED (null case GAP) |
| District map area | S-018 | AD3-067 | GAP (F408) |
| DELETE /api/dashboard/districts/{district} | S-018 / FE-5 | AD3-068, 069 | PARTIAL (F402) |
| GET /api/dashboard/districts_without_pagination | S-018 | AD3-222 | GAP (no live UI) |
| GET /api/provider/city/{city_id}/districts | S-018 | AD3-203 | COVERED |
| GET /api/dashboard/category | S-022 | AD3-080…085 | COVERED (search PARTIAL F413) |
| POST /api/dashboard/category | S-022 | AD3-086…091 | COVERED |
| GET /api/dashboard/category/{category} | S-022 | AD3-081, 092, 099 | COVERED |
| PUT/PATCH /api/dashboard/category/{category} | S-022 | AD3-092…096 | COVERED (F421) |
| DELETE /api/dashboard/category/{category} | S-022 | AD3-097, 098 | PARTIAL (F412) |
| GET /api/dashboard/category_tree | S-022 | AD3-090, 093, 121 | COVERED |
| GET /api/dashboard/get_all_main_category | S-022 | AD3-171, 222 | GAP (only Sliders, itself a gap) |
| GET /api/dashboard/get_all_category | S-022 | — (Products screens, other area) | GAP in this area (covered by products file) |
| GET /api/dashboard/get_categories_features | S-022 / S-023 | AD3-206, 213 | COVERED |
| GET /api/dashboard/category/{id}/get_root | S-022 | AD3-222 | GAP (no live UI) |
| GET /api/client/main_category, GET /api/client/provider_categories/{provider_id} | S-022 | AD3-208 | COVERED |
| GET /api/provider/categories/{category_id?}, GET /api/provider/provider/categories(/{category_id}), GET /api/provider/provider_clients | S-022 | AD3-207 | PARTIAL (F415) |
| Category flags have_color / have_size / provider_add_product | S-022 | AD3-086, 206, 207 | PARTIAL (F415) |
| GET /api/dashboard/color | S-023 | AD3-110, 111 | COVERED |
| POST /api/dashboard/color (201) | S-023 / FE-6 | AD3-112…115 | COVERED |
| GET /api/dashboard/color/{color} | S-023 | AD3-116 | COVERED |
| PUT/PATCH /api/dashboard/color/{color} | S-023 | AD3-116 | COVERED |
| DELETE /api/dashboard/color/{color} | S-023 / FE-6 | AD3-117, 118 | PARTIAL (F402) |
| GET /api/dashboard/colors_without_pagination | S-023 | AD3-222 | GAP (no live UI) |
| GET /api/dashboard/size | S-023 | AD3-120 | COVERED |
| POST /api/dashboard/size (201) | S-023 / FE-6 | AD3-121…124 | COVERED |
| GET /api/dashboard/size/{size} | S-023 | AD3-125 | COVERED |
| PUT/PATCH /api/dashboard/size/{size} | S-023 | AD3-125 | COVERED |
| DELETE /api/dashboard/size/{size} | S-023 / FE-6 | AD3-126, 127 | PARTIAL (F402) |
| GET /api/dashboard/sizes_without_pagination | S-023 | AD3-222 | GAP (no live UI) |
| GET /api/dashboard/feature | S-024 | AD3-130, 131 | COVERED (search F414) |
| POST /api/dashboard/feature | S-024 | AD3-132…134 | COVERED |
| GET /api/dashboard/feature/{feature} | S-024 | AD3-135 | COVERED |
| PUT/PATCH /api/dashboard/feature/{feature} | S-024 / FE-7 | AD3-135…137 | COVERED |
| DELETE /api/dashboard/feature/{feature} | S-024 | AD3-138 | COVERED |
| POST /api/dashboard/feature/{feature}/values | S-024 / FE-7 | AD3-139 | GAP (no live UI) |
| DELETE /api/dashboard/feature/{feature}/values/{value} | S-024 | AD3-135 | COVERED |
| GET /api/client/category/{category_id}/filter (feature names) | S-039 / FE-15 | AD3-209 | COVERED |
| GET /api/dashboard/reject_reason | S-025 | AD3-150, 151 | COVERED |
| POST /api/dashboard/reject_reason | S-025 | AD3-152…154 | COVERED |
| GET /api/dashboard/reject_reason/{reject_reason} | S-025 | AD3-157, 159 | COVERED |
| PUT/PATCH /api/dashboard/reject_reason/{reject_reason} | S-025 / FE-8 | AD3-155…157 | COVERED (empty-name API case GAP) |
| DELETE /api/dashboard/reject_reason/{reject_reason} | S-025 | AD3-158, 212 | COVERED |
| GET /api/dashboard/all_reject_reason | S-025 | AD3-222 | GAP (no live UI) |
| GET /api/client/reject_reasons, GET /api/provider/reject_reasons | S-025 | AD3-210, 211 | PARTIAL (F416, F417) |
| GET/POST /api/dashboard/rate_titles, GET/PUT/PATCH/DELETE /api/dashboard/rate_titles/{rate_title} | S-025 | AD3-220, 221 | GAP (no live UI, F411) |
| GET /api/client/rate_titles | S-025 | — (client rating screen, ratings file) | COVERED elsewhere |
| GET/POST /api/dashboard/slider, GET/PUT/DELETE /api/dashboard/slider/{slider}, POST/PUT /api/v2/dashboard/slider | S-021 | AD3-170…174, 214 | GAP (not implemented in .NET, F410) |
| GET /api/dashboard/providers_without_pagination, GET /api/v2/dashboard/category/{id}/products (slider pickers) | S-021 | AD3-171, 172 | GAP (form unusable) |
| Permissions countries/cities/districts/category/color/size/feature/reject_reason .* | FE-1 | AD3-180…186 | PARTIAL (F400) |
| File upload via /api/general/attachments | — | (not used: every form sends the image inside its own save request) | N/A |

### C.AD4 — Admin — settings & content ([functional/admin-settings-content.md](functional/admin-settings-content.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| Settings hub (no API call) | S-020 | AD4-001…004, 082 | COVERED |
| GET /api/dashboard/about | S-019 | AD4-010, 014, 015 | COVERED (F418) |
| POST /api/dashboard/about (201) | S-019 / FE-6 | AD4-021, 023…028 | COVERED |
| GET /api/dashboard/about/{about} | S-019 | AD4-031, 032 | COVERED |
| PUT/PATCH /api/dashboard/about/{about} | S-019 | AD4-031 | COVERED |
| DELETE /api/dashboard/about/{about} | S-019 | AD4-041, 081 | COVERED |
| GET /api/dashboard/terms | S-019 | AD4-011, 013, 014 | COVERED |
| POST /api/dashboard/terms (201) | S-019 / FE-6 | AD4-020, 026 | COVERED |
| GET /api/dashboard/terms/{term} | S-019 | AD4-029, 032 | COVERED |
| PUT/PATCH /api/dashboard/terms/{term} | S-019 | AD4-029, 030 | COVERED |
| DELETE /api/dashboard/terms/{term} | S-019 | AD4-040, 042 | COVERED |
| GET /api/dashboard/privacy | S-019 | AD4-011, 012 | COVERED |
| POST /api/dashboard/privacy (201) | S-019 / FE-6 | AD4-027, 092 | COVERED |
| GET /api/dashboard/privacy/{privacy} | S-019 | AD4-084 | COVERED |
| PUT/PATCH /api/dashboard/privacy/{privacy} | S-019 | AD4-033 (pattern), 029 | COVERED |
| DELETE /api/dashboard/privacy/{privacy} | S-019 | AD4-012 | COVERED |
| GET /api/dashboard/settings | S-020 | AD4-050…054, 121 | COVERED |
| POST /api/dashboard/settings | S-020 | AD4-060…073 | PARTIAL (F404, F406) |
| Non-editable settings (vat_percentage, shipping_on, shipping_price, email, ios_link, android_link) | S-020 | AD4-051, 074 | GAP (F407) |
| GET /api/client/about, GET /api/provider/about | S-020 | AD4-100 | COVERED (provider web has no About page) |
| GET /api/client/terms, GET /api/provider/terms | S-020 | AD4-101, 042 | COVERED |
| GET /api/client/policy, GET /api/provider/policy | S-020 | AD4-102 | PARTIAL (F419) |
| GET /api/client/contact, GET /api/provider/contact | S-020 | AD4-104, 105 | PARTIAL (F420) |
| POST /api/client/contact, POST /api/provider/contact | S-020 | AD4-110 | COVERED |
| GET /api/client/return_policy | S-020 | AD4-103 | COVERED (app reads it through the product details) |
| Setting effects: vat_percentage (cart), max_charge (wallet), allowed_days_for_return (returns), app_percentage (checkout), min_provider_wallet (checkout) | S-020 / S-041 / S-043 / S-047 / S-049 | AD4-106…109, 063 | COVERED |
| Permissions settings.* / about.* / terms.* / privacy.* | FE-1 | AD4-080…085 | PARTIAL (F400) |
| File upload via /api/general/attachments | — | (not used: About images are sent inside the section save) | N/A |

### C.AD5 — Admin — products ([functional/admin-products.md](functional/admin-products.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/v2/dashboard/products (verification_status, keyword, category_id, provider_id, page) | S-037 | AD5-001…018, AD5-035, AD5-074 | COVERED |
| GET /api/v2/dashboard/products — unknown `sort` | S-036/S-037 | AD5-019 | GAP (no live UI) |
| GET /api/v2/dashboard/products — `needs_verification` (Home ops alerts) | S-037 | AD7 home alerts case | COVERED |
| GET /api/dashboard/products (legacy list) | S-036 | AD5-021, AD5-022 | PARTIAL |
| GET /api/dashboard/products/{product} | S-036 | AD5-025…029 | COVERED |
| GET /api/v2/dashboard/products/{product} | S-037 | AD5-055…063 | COVERED |
| POST /api/v2/dashboard/products | S-037 | AD5-046…053 | COVERED |
| PUT /api/v2/dashboard/products/{product} (incl. revision approval) | S-037 | AD5-055…062 | PARTIAL (F508, F509) |
| POST /api/dashboard/products, PUT/PATCH /api/dashboard/products/{product} (v1 save) | S-036 | — | GAP (no live UI; the shell saves through v2) |
| DELETE /api/dashboard/products/{product} | S-036 | AD5-064…066 | COVERED |
| DELETE /api/v2/dashboard/products/{product} | S-037 | — | GAP (no live UI; lists delete through v1) |
| DELETE /api/{v2/}dashboard/products/images/{image} | S-036/S-037 | AD5-061, AD5-069 | GAP |
| DELETE /api/{v2/}dashboard/products/{product}/details/{detail} | S-036/S-037 | AD5-067 | GAP |
| PATCH /api/{v2/}dashboard/products/{product}/details/{detail} | S-036/S-037 | AD5-068 | GAP |
| GET /api/{v2/}dashboard/products_without_paginate | S-036/S-037 | — | GAP (no live UI) |
| GET /api/{v2/}dashboard/category/{id}/products | S-036/S-037 | AD5-020 | GAP (Sliders form only) |
| GET /api/v2/dashboard/verification/products/{id} (changes, codes hidden) | S-038 | AD5-027, AD5-028, AD5-040…044 | PARTIAL (F514) |
| GET /api/v2/dashboard/verification/stats | S-038 | AD5-045 | GAP |
| POST /api/v2/dashboard/verification/products/{id}/verify | S-038 | AD5-023, AD5-030, AD5-031, AD5-034…037, AD5-039 | COVERED |
| POST /api/v2/dashboard/verification/products/{id}/reject | S-038 | AD5-024, AD5-032…034, AD5-038 | COVERED |
| GET /api/dashboard/get_all_category, providers_without_pagination, category_tree, get_categories_features (lookups) | S-028/S-033 | AD5-014…016, AD5-046, AD5-051 | COVERED |
| POST verification/products/{id}/update-status, products/{id}/update-status, products/{id}/toggle-active-product (dead code in legacy list) | — | — | GAP (dead UI, never reachable; not in .NET) |
| Dashboard permissions on product routes (403 → access-denied page) | FE-1 / S-037 | AD5-070…075 | PARTIAL (F500, F501) |

### C.AD6 — Admin — clients & providers ([functional/admin-people.md](functional/admin-people.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/client (keyword, country_id, status, page) | S-033 | AD6-001…007, AD6-059 | PARTIAL (F500 for accountant) |
| GET /api/dashboard/client/{client} | S-033 | AD6-009, AD6-013, AD6-021, AD6-061 | COVERED |
| POST /api/dashboard/client | S-033 | AD6-014…020, AD6-025 | COVERED |
| PUT/PATCH /api/dashboard/client/{client} | S-033 | AD6-021…024 | COVERED |
| DELETE /api/dashboard/client/{client} | S-033 | AD6-026, AD6-027 | COVERED |
| GET /api/dashboard/clients_without_pagination | S-033 | (Orders/Returns filters — AD7) | COVERED |
| GET /api/dashboard/client_orders/{id} | S-044 | AD6-011, AD6-012, AD6-071 | COVERED |
| GET /api/dashboard/provider (keyword, country_id, city_id, status, page) | S-033 | AD6-034…036, AD6-055, AD6-060 | PARTIAL (F500, F511) |
| GET /api/dashboard/provider/{provider} | S-036 | AD6-037, AD6-042, AD6-062 | COVERED |
| POST /api/dashboard/provider (provider_phone) | S-036 | AD6-043…047, AD6-051, AD6-052 | COVERED |
| PUT/PATCH /api/dashboard/provider/{provider} (keeps phone code; missing → 404) | S-036 | AD6-048…050 | COVERED |
| DELETE /api/dashboard/provider/{provider} | S-033 | AD6-053 | COVERED |
| GET /api/dashboard/providers_without_pagination | S-033 | (Products/Orders/Returns filters) | COVERED |
| GET /api/dashboard/provider_orders/{id} | S-045 | AD6-038 | COVERED |
| GET /api/dashboard/provider_products/{id} (+ keyword) | S-036 | AD6-039, AD6-040 | PARTIAL (keyword: GAP, F512) |
| POST /api/dashboard/delete_provider_category | S-033 | AD6-054 | GAP (no live UI) |
| GET /api/dashboard/transactions/{user_id} | S-049 | AD6-010, AD6-037, AD6-061 | COVERED |
| POST /api/dashboard/charge/{user_id} | S-049 | AD6-028…033, AD6-041, AD6-063 | COVERED |
| POST change-provider-status/{id}, providers/{id}/toggle-active-user, DELETE providers/{id} (legacy requests page) | — | AD6-056, AD6-057 | GAP (route missing in .NET; F511) |
| POST change-user-status/{id} | — | AD6-008 | GAP (retired; not called by the unified shell) |
| Lookups GET countries_without_pagination, cities_without_pagination, countries, category_tree, country/{id}/cities, city/{id}/districts | S-016…S-019, S-028 | AD6-004, AD6-035, AD6-043, AD6-059, AD6-060 | PARTIAL (refused for accountant, F500) |
| Dashboard permissions (403 → access-denied page) | FE-1 | AD6-058…064 | PARTIAL (F500, F501) |

### C.AD7 — Admin — orders & finance ([functional/admin-orders-finance.md](functional/admin-orders-finance.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/dashboard/orders (status, match_order_code, pay_type, user_id, provider_id, from/to_date, page) | S-046 | AD7-001…014, AD7-063, AD7-066 | PARTIAL (F518) |
| GET /api/dashboard/orders/{order} | S-046 | AD7-015…021, AD7-078 | COVERED |
| DELETE /api/dashboard/orders/{order} (money refusal, stock return, bulk) | S-046 | AD7-022…027, AD7-067 | PARTIAL (F502) |
| GET /api/dashboard/return_orders (user_id, provider_id, dates, page) | S-047 | AD7-028…030, AD7-068 | COVERED |
| GET /api/dashboard/return_orders/{return_order} | S-047 | AD7-031, AD7-032 | COVERED |
| DELETE delete_return_order/{id} (old admin delete) | S-047 | AD7-028 | GAP (removed from UI; no dashboard route — FE-23) |
| GET /api/dashboard/rates (from_date, to_date, page) | S-048 | AD7-033, AD7-034, AD7-069 | COVERED |
| GET /api/dashboard/rates/{rate} | S-048 | — | GAP (no live UI) |
| DELETE /api/dashboard/rates/{rate} (average updated) | S-048 | AD7-035, AD7-069 | COVERED |
| GET /api/dashboard/withdrawals (status, page) | S-050 | AD7-037, AD7-038, AD7-043, AD7-044, AD7-063 | COVERED |
| GET /api/dashboard/withdrawals/{withdrawal} | S-050 | AD7-045 | GAP (no live UI) |
| POST /api/dashboard/change_status/{id} (accept / reject / balance / race) | S-050 | AD7-039…042, AD7-070, AD7-076, AD7-077 | PARTIAL (F504) |
| POST /api/dashboard/withdrawals, PUT/PATCH/DELETE /api/dashboard/withdrawals/{withdrawal} | S-050 | AD7-045 | GAP (500 kept; no UI) |
| GET /api/dashboard/coupon (code, start_at, end_at, page) | S-042 | AD7-046…048 | COVERED |
| GET /api/dashboard/coupon/{coupon} | S-042 | AD7-049, AD7-057 | COVERED |
| POST /api/dashboard/coupon (image, defaults) | S-042 | AD7-049…056, AD7-060 | COVERED |
| PUT/PATCH /api/dashboard/coupon/{coupon} | S-042 | AD7-057…059 | COVERED |
| DELETE /api/dashboard/coupon/{coupon} (used coupon refused) | S-042 | AD7-061, AD7-062 | PARTIAL (F502) |
| GET /api/client/coupons, POST /api/client/check_coupon (app side) | S-042 | AD7-079 | COVERED (integration) |
| GET /api/dashboard/clients_without_pagination, providers_without_pagination (filters) | S-033 | AD7-006, AD7-029 | COVERED |
| GET /api/v2/dashboard/products?needs_verification=1 (Home alerts) | S-037 | AD7-063, AD7-064 | PARTIAL (F500) |
| Dashboard permissions (403 → access-denied page) | FE-1 | AD7-065…072 | PARTIAL (F500, F501) |

### C.RB — Admin — role matrix ([functional/admin-role-matrix.md](functional/admin-role-matrix.md))

| Feature / endpoint | Story | Case IDs | Status |
|---|---|---|---|
| Dashboard gate: staff-only, active, not banned (client/provider token → 403) | R-03 / FE-1 | RB-001..007 | PARTIAL (F305) |
| Gate: staff routes (statistics, profile, change_password, notifications list/show/read/delete, unread count, side bar, my permissions, logout) | R-03 | RB-010..020 | PARTIAL (F301, F304) |
| POST /api/dashboard/notifications (`notifications.store`) | S-052 / R-03 | RB-016, RB-017 | PARTIAL (F300) |
| /api/dashboard/products*, /api/v2/dashboard/products*, /api/v2/dashboard/verification/* (`products.*`) | S-036 / S-037 / S-038 | RB-030..035 | COVERED |
| /api/dashboard/category*, category_tree, get_all_category, get_all_main_category, get_categories_features (`category.*`) | S-022 | RB-036, RB-037 | COVERED |
| /api/dashboard/size*, sizes_without_pagination (`size.*`) | S-023 | RB-038, RB-039 | COVERED |
| /api/dashboard/feature*, feature/{id}/values* (`feature.*`) | S-024 | RB-040, RB-041 | COVERED |
| /api/dashboard/color*, colors_without_pagination (`color.*`) | S-023 | RB-042, RB-043 | COVERED |
| GET /api/dashboard/orders, GET /orders/{id} (`orders.index/show`) | S-046 | RB-050, RB-053 | COVERED |
| DELETE /api/dashboard/orders/{id} (`orders.destroy`) | S-046 | RB-051, RB-052 | PARTIAL (F300) |
| GET /api/dashboard/return_orders, /return_orders/{id} (`return_orders.*`) | S-047 | RB-054 | COVERED |
| GET /api/dashboard/rates (`rates.index`); GET /rates/{id} | S-048 | RB-055 | COVERED (show: no live UI) |
| DELETE /api/dashboard/rates/{id} (`rates.destroy`) | S-048 | RB-056, RB-057 | PARTIAL (F300) |
| /api/dashboard/provider*, provider_orders/{id}, provider_products/{id}, providers_without_pagination, delete_provider_category (`provider.*`) | S-033 / S-034 | RB-060..063, RB-070 | PARTIAL (F303) |
| /api/dashboard/client*, client_orders/{id}, clients_without_pagination (`client.*`) | S-033 | RB-064..067 | PARTIAL (F303) |
| GET /api/dashboard/transactions/{user_id} (`wallet.index`) | S-049 | RB-062, RB-066 | COVERED |
| POST /api/dashboard/charge/{user_id} (`wallet.update`) | S-049 | RB-068, RB-069 | PARTIAL (F300) |
| GET /api/dashboard/withdrawals, POST /change_status/{id} (`withdrawals.index/update`) | S-050 | RB-075..077, RB-108 | COVERED |
| GET/POST/PUT/DELETE /api/dashboard/withdrawals/{id} (`withdrawals.store/show/update/destroy`) | S-050 | — | GAP (no live UI) |
| /api/dashboard/slider*, /api/v2/dashboard/slider* (`slider.*`) | S-021 | RB-080 | GAP (not implemented in .NET) |
| /api/dashboard/coupon* (`coupon.*`) | S-042 | RB-081, RB-082 | COVERED |
| GET/POST /api/dashboard/settings (`settings.index/store`) | S-020 | RB-086, RB-087 | COVERED |
| /api/dashboard/about*, terms*, privacy* (`about.*`, `terms.*`, `privacy.*`) | S-019 | RB-088, RB-089 | COVERED |
| /api/dashboard/countries*, countries_without_pagination, country/{id}/cities (`countries.*`) | S-016 | RB-090, RB-091, RB-102..105 | COVERED |
| /api/dashboard/cities*, cities_without_pagination, city/{id}/districts (`cities.*`) | S-017 | RB-090, RB-091, RB-106 | COVERED |
| /api/dashboard/districts*, districts_without_pagination (`districts.*`) | S-018 | RB-090, RB-091 | COVERED |
| /api/dashboard/reject_reason*, all_reject_reason (`reject_reason.*`) | S-025 | RB-092, RB-093 | COVERED |
| /api/dashboard/rate_titles* (`rate_titles.*`) | S-025 | — | GAP (no live UI) |
| /api/dashboard/managers* (`managers.*`) | S-030 | RB-095..097, RB-120 | PARTIAL (F300) |
| /api/dashboard/role*, permission*, permission_category*, permission_label* | S-031 / S-032 | RB-095..097, RB-100..109, RB-122 | PARTIAL (F300) |
| GET /api/dashboard/users (`users.index`) | S-030 | RB-126 | GAP (no live UI) |
| GET /api/dashboard/admin_side_bar, get_my_permissions, get_my_control_permissions | S-030 / R-03 | RB-125 | GAP (no live UI) |
| Rate limiter (refusal rendered as 403) | S-010 | RB-119 | PARTIAL (F312) |

## D. .NET routes with no row in any functional file

Cross-check of the full .NET route table (`src/Ewan.API/Endpoints/**`) against every Traceability row. These routes have no case and no live screen:

| Route | Why | Status |
|---|---|---|
| `DELETE /api/v2/provider/own_products/{own_product}` | V1 / V2 own-product variant that no live screen calls (the provider portal uses V2 list/save/show and V1 delete) — S-035 | GAP |
| `GET /api/provider/own_products/{own_product}` | V1 / V2 own-product variant that no live screen calls (the provider portal uses V2 list/save/show and V1 delete) — S-035 | GAP |
| `GET /health` | Operational health probe (`/health` → `ok`); not a user feature. Checked once in the README setup (API is up). | N/A (setup check) |
| `PATCH /api/provider/own_products/{own_product}` | V1 / V2 own-product variant that no live screen calls (the provider portal uses V2 list/save/show and V1 delete) — S-035 | GAP |
| `PUT /api/provider/own_products/{own_product}` | V1 / V2 own-product variant that no live screen calls (the provider portal uses V2 list/save/show and V1 delete) — S-035 | GAP |

## E. Live front-end calls with no .NET route (the screen or action fails)

| Front-end · screen / action | Call | Cases | Finding | Status |
|---|---|---|---|---|
| Client app · product details (and everything reached from it: add to cart, variants, size guide, reviews screen) | `GET /api/v2/client/products/{id}` (release build; FN-1) | CA2-050 … CA2-057, CA2-007, CA2-068, CA2-080, CA2-117 | F100 | GAP |
| Client app · start-up push-token sync | `POST /api/contributor/fcm_update` (FN-2; failure is silent) | CA1-151 | F122 | GAP |
| Client app · social login (buttons commented out) | `POST /api/client/social-login` | CA1-150 | F121 | GAP |
| Admin · Sliders (in the menu): list, add, edit, delete | `/api/dashboard/slider*`, `/api/v2/dashboard/slider*` (S-021 not ported) | AD3-170 … AD3-174, RB-080 | F410 / F315 | GAP |
| Admin · `/providers/requests` (URL-only): accept / reject / activate / delete | `change-provider-status/{id}`, `providers/{id}/toggle-active-user`, `DELETE providers/{id}` (AN-5/6/7) | AD6-055 … AD6-057 | F511 | GAP |
| Admin · `/profile/provider` (URL-only) | `GET/POST dashboard/provider_data`, `dashboard/categories` | AD1-144 | F314 | GAP |
| Admin · legacy guest pages `/auth/register`, `forget-password`, `reset-password`, `verify`, `edit-phone`, `check-code`, `details` (URL-only, links commented out) | `dashboard/first_step_for_register`, `verify`, `resend_code`, `edit_number`, `second_step_for_register`, `forgot_password`, `check_code`, `reset_password` | AD1-201 | — | GAP (excluded from functional depth) |

## F. Screens excluded as dead / never existing (listed, not tested)

| Front-end | Excluded | Why |
|---|---|---|
| Vue Admin | menu-setup/**, store-setup/** (POS), deals, stories, brands, banks, facility, shipping companies, themes, zones, structure, members, services, UN goals, events, blogs, home/about/governance CMS, contacts, support tickets, joins, reports, `/wallet/*` admin ledger | Not routed on `feature/ui-unified-shell` (removed with the unified shell); their endpoints never existed in Laravel or .NET (10-contract-reconciliation §2.2.b) |
| Vue Provider | `/wallet/charge-form`, deals, wholesalers, menu-setup, store-setup, the admin-copy modules | Not routed on `feature/ui-unified-shell` (PN-1 … PN-3 no longer reachable); the hidden top-up stays hidden per FE-25 |
| Flutter client | flash sale / offers / remind-me, installment payment, Paymob and PayTabs, stepper deep links, dynamic links | Dead code (never dispatched or commented out — 09 §3.10, 10 §2.1 FN-3 … FN-6) |
| Provider app (Flutter) | the "provider app" named in FE-10/FE-11 | Not part of this QC scope; the Vue provider portal is the provider front-end tested here |

## G. Features added after the first suite (F-01 … F-08, Z-01)

| Story | Feature | File | Case IDs | Status |
|---|---|---|---|---|
| F-01 | Delivery men list / add / edit / deactivate / delete | [admin-delivery-finance](functional/admin-delivery-finance.md) | AD8-001…012 | GAP (FE-39) |
| F-02 | Assign / unassign, courier filter, delivery sheet with QR | admin-delivery-finance | AD8-013…021 | GAP (FE-40) |
| F-03 | Client confirms receipt (code / QR) | [client-app-payments-delivery](functional/client-app-payments-delivery.md) | CA4-001…008 | GAP (FE-41; timeline COVERED) |
| F-03 | Staff mark delivered; store cannot deliver a courier order | admin-delivery-finance, [provider-portal-finance-delivery](functional/provider-portal-finance-delivery.md) | AD8-022…024, PP3-003…006 | PARTIAL (FE-41, F205, F220) |
| F-04 | Vendor statements and payouts | admin-delivery-finance | AD8-025…032 | GAP (FE-42) |
| F-05 | Cash collections | admin-delivery-finance | AD8-033…040 | GAP (FE-43) |
| F-05 | Own withdrawal lists and decision notices | all three | AD8-041, AD8-042, CA4-019, CA4-020, PP3-001, PP3-002, PP3-007 | PARTIAL (notices COVERED; lists GAP FE-43) |
| F-06 | Tabby | client-app-payments-delivery | CA4-009…014 | GAP (FE-44) |
| F-07 | Tamara | client-app-payments-delivery | CA4-015…018 | GAP (FE-45) |
| F-08 | Coupon audience (admin) | admin-delivery-finance | AD8-043…050 | GAP (FE-46) |
| F-08 | Targeted coupons in the app (list, redeem, notice) | client-app-payments-delivery | CA4-021…025 | COVERED (notice PARTIAL FE-46) |
| Z-01 | Cities: country column and filter | admin-delivery-finance | AD8-051, AD8-052 | GAP (FE-47 F422) |
| F-01…F-05 | New permission keys and roles | admin-delivery-finance | AD8-053…055 | PARTIAL |

## H. Status of every QC finding today (from `docs/open-points.md`)

The findings F1xx–F5xx in the files above were raised on the first run. Since then the Q-, F- and Z-stories closed
them: the backend fixes are in, and the front-end-only ones are listed in `frontend-handoff/FE-47-consolidated.md`.
Read a finding's status here before logging a failure: **closed** = fixed (retest, the case should now pass);
**wont-fix** = known (front-end work in FE-47, or a recorded Laravel-parity decision) — a failing case is expected.

| Finding | Summary | Closed by | Status | Evidence |
|---|---|---|---|---|
| F100 | `GET /api/v2/client/products/{id}` missing, so product details never opened in the `release` app | S-055 | closed | S-055 Q2, PR #60: route in `ClientCatalogEndpoints.cs`; `AppJourneyTests.A_new_client_buys_the_store_delivers_and_the_client_rates_it`; FE-31 |
| F101 | Client e-mail login sends neither e-mail nor phone, so it always fails | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F102 | Main-category stepper is never opened | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F103 | App and server password rules use different special characters | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F104 | Client phone change and contact form require 10–23 digits; 9-digit Saudi numbers refused | Q-01 | closed | Q-01, PR #63: phone change takes `phone_number_by_country`, contact 8–23; `PhoneDigitRuleTests.Phone_change_accepts_a_nine_digit_saudi_phone`, `…Co… |
| F105 | On a 401 the app shows Login but keeps the stored user | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F106 | Client product list: colour/size/feature filters commented out | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F107 | Page 2+ of a filtered product list drops the filters (`links.next` carries only `page`) | Q-03 | closed | Q-03 PR #65, decision 1: `PageUrl` in `LaravelPaginator.cs` keeps the query on every paginated list; `SmallFixesTests.Page_two_of_a_filtered_produc… |
| F108 | My Orders and Notifications never load page 2 (orders send no next link; `linkss` typo) | Q-06 | closed | Q-06 PR #68, decision 1: `client/orders` adds `links`, `meta` and a `linkss` copy; notifications add `linkss` (FE-38) |
| F109 | Return/Rate shown only for finished orders; FE-23 allows returns once delivered | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F110 | App checks misspelt `provider_rejected`, so Repeat Order is missing on store-rejected orders | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F111 | No re-rating and half stars disabled (FE-24) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F112 | No unread badge and no "delete all" for notifications | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F113 | Withdrawal account number sent with display spaces, exceeds the server's 18 characters | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F114 | Card payments and wallet top-ups trust the Tap id without verifying with Tap (= E1) | Q-04 | closed | Q-04 PR #66, decisions 1–4: Tap verification behind `Tap:SecretKey` (`TapGateway`, `TapLookup`); `CheckoutEndpointTests.With_the_tap_key_set_a_card… |
| F115 | A failed or cancelled Tap payment still shows the Confirmation screen | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F116 | "Cancel the order" on the Bill screen only navigates back | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F117 | Some app toasts are hard-coded in English | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F118 | Review `images` print as an object keyed "1","2"… (checked: `ClientCatalogEndpoints.RatingImages` still does), which broke the reviews screen | Q-06 | closed | Q-06 PR #68, decision 2: review `images` print as a list |
| F119 | Tapping a push always opens Notifications; the .NET push has no `notify_type`, so order screens do not refresh | Q-06 | closed | Q-06 PR #68, decision 3: every push carries `notify_type`, `notify_status`, `notify_id` in its FCM data |
| F120 | Cart coupon preview accepts inactive or expired codes; refused only at checkout | S-041 | wont-fix | Laravel parity kept: S-041 decision 4 (PR #45), preview applies any existing code; checkout refuses it (`CheckoutEndpointTests.Refusals_come_in_Lar… |
| F121 | Social login: UI commented out, route not in .NET | S-026 | wont-fix | Out of scope by design: backend design §11 and review R1-12 ("social login dropped"); the app's UI is commented out |
| F122 | `POST contributor/fcm_update` not in .NET (fails silently) | Q-03 | closed | Q-03 PR #65, decision 4: approved addition `POST /api/contributor/fcm_update` (owner S-027); `SmallFixesTests.The_apps_push_token_refresh_is_record… |
| F123 | Login and OTP need a push token, so the emulator must have Google Play | S-026 | wont-fix | Laravel parity kept: `device_token` is required on login/verify (S-026 goldens, PR #30); a test-environment note, not a defect. Decision recorded u… |
| F124 | Guest cart badge always 0 (inverted guest-token condition) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F125 | Free-shipping threshold shown in the cart is not applied at checkout (E-43a) | Q-04 | closed | Q-04 PR #66, decision 6: one rule `OrderMath.FreeShipping` via `CartHandlers.FreeShippingAsync` for cart and checkout; `CheckoutEndpointTests.Check… |
| F126 | A 0-star review gets a late server error | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F127 | A 1-character checkout note gets a late server error | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F128 | `providers/{id}` answers `user_id` 0 / `store_name` null; the app crashes on a store category without sub-category | Q-06 | closed | Q-06 PR #68, decision 4: store details print the store id and name; `get_categories?provider_id` omits mains without a linked sub-category |
| F129 | Top-up limits checked only after Tap has charged the card: charged but not credited | Q-04 | closed | Q-04 PR #66, decision 5: `POST {client,provider}/charge/check` (approved addition) before the charge; out-of-limit money kept unallocated for revie… |
| F130 | Provider portal has no screen to accept or reject returns (= F223) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: Vue Provider) |
| F200 | Provider reset-password `check_code` requires 10–23 digits; 9-digit Saudi numbers refused | Q-01 | closed | Q-01, PR #63: country digit count (sign-up rule); `PhoneDigitRuleTests.Provider_password_reset_finishes_for_a_nine_digit_saudi_phone`, `…Provider_c… |
| F201 | A client account signing in to the provider portal can complete provider registration and becomes a provider | Q-02 | closed | Q-02, PR #64: provider login refuses non-provider accounts (200 `status: fail`, `not_provider_account`), step 2 answers 403; `ProviderAccessTests.A… |
| F202 | Staff sign-in on the provider portal shows a generic "Sign-in failed" | Z-01 | closed | Z-01 PR #77: fixed in the front end — Ewan-Vue-Provider@cb2093a `src/views/auth/Login.vue:92-96` shows the server message (code check, FE-47) |
| F203 | A provider banned or deactivated while signed in keeps working until logout | Q-02 | closed | Q-02, PR #64: `auth:api` refuses inactive/banned clients and providers with login's 403 body (logout exempt); staff already refused per request (R-… |
| F204 | Provider sign-in errors (402/403) flash the error pages | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F205 | Provider notifications for new orders, cancellations and returns show as "Management" with no link | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F206 | Provider cannot see their withdrawal requests, statuses or reject reasons | F-05 | closed | F-05 PR #73 (decision 6): `GET provider/withdrawals` (and `client/withdrawals`) lists the account's own requests with status and reject reason; `Ca… |
| F207 | No provider notification on withdrawal accept/reject | F-05 | closed | F-05 PR #73 (decision 7): accepting or rejecting writes a `WithdrawalStatusNotification` and pushes it in the requester's locale (reason included);… |
| F208 | Provider language switch saves the language being left | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F209 | Provider login takes a phone only, though the API accepts e-mail | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F210 | No provider screens for delete account, notification toggle, extra phone, counters, help pages | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F211 | Provider "unread" notifications are tracked per browser | S-051 | wont-fix | Laravel parity kept: S-051 decision 1 (PR #55), opening the list marks every notification read; FE-27 |
| F212 | Provider sign-up wants a 9-digit store phone, Profile › Store wants 10–23 digits | Q-01 | closed | Q-01, PR #63: store phone takes the country digit count, as sign-up step 2; `PhoneDigitRuleTests.Store_phone_takes_the_digit_count_of_the_phone_cod… |
| F213 | "Pending changes" refusal on product edit is English-only | Q-03 | closed | Q-03 PR #65, decision 5: key `dashboard.verification.pending_changes_first` (en/ar); `LocalizationCoverageTests` |
| F214 | Provider `products/{id}` looks the id up as an unscoped store listing: wrong product or another store's listing | Q-02 | closed | Q-02, PR #64: `{id}` is the product id, answered with the store's own listing (404 otherwise); `ProviderAccessTests.Provider_product_details_take_t… |
| F215 | Removing a saved image on provider Edit product is not saved (the image delete route of S-034 is never called) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F216 | Provider product form has no colour/size/feature variants | Z-01 | wont-fix | Laravel parity kept (Z-01 decision 3): provider-owned products are one price and quantity in the API (`OwnProductFeatures` rules); variants come fr… |
| F217 | Provider product lists have no "view details" action and no export | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F218 | `GET own_products/{id}` not limited to the owner: the edit form loads another store's product | Q-02 | closed | Q-02, PR #64: V1 and V2 show only the store's own product (404 otherwise); `ProviderAccessTests.The_own_product_edit_form_loads_only_the_stores_own… |
| F219 | Orders in `exit_from_the_store` show no action buttons although the API allows the next steps | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F220 | A stale second Accept says "saved, but the server reported an error" instead of not found | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F221 | Provider orders Payment filter has no Wallet option | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F222 | Order timeline marks only "pending" as done (= E8, E-45b) | F-03 | closed | F-03 PR #71: the timeline marks done every step the order's history holds, whoever made it (decision 6); `ReceiptConfirmationTests.The_timeline_mar… |
| F223 | Provider portal has no returns list or return decision | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F224 | No provider ratings screen | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F225 | Provider reject/cancel dialogs are free text only | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F226 | Dead accept/reject buttons on the provider product page call a missing route | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F227 | Provider orders list has no total: tabs show "15+", pager is previous/next only | Q-06 | closed | Q-06 PR #68, decision 5: `provider/orders` adds `links` and `meta` (total, last page) |
| F228 | A provider withdrawal request notifies no staff | F-05 | closed | F-05 PR #73 (decision 8): a provider's request notifies every staff account like a client's; same test |
| F229 | Every provider product save lands on "Pending review" | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F300 | Admin portal has no role-aware UI; FE permission keys differ from the API keys (= F400, F501; FE-1 optional improvement) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F301 | Home calls products/orders/withdrawals for every role, so the accountant and custom roles bounce to access denied | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: PARTLY) |
| F302 | Admin global search queries every group; a 403 on one group navigates to access denied | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F303 | Accountant cannot open the Clients/Providers lists: their country/city filters need `countries.index` / `cities.index` (backend: lookups for staff) | F-04 | closed | F-04 PR #72 (decision 5): the lookups behind the Clients/Providers filters (`countries_without_pagination`, `country/{id}/cities`, `cities_without_… |
| F304 | Accountant cannot open their own Profile: the phone-code picker needs `countries.index` (backend: lookups for staff) | F-04 | closed | F-04 PR #72 (decision 5): `countries_without_pagination` is a staff route for the profile phone-code picker (the paginated `countries` list stays t… |
| F305 | A deactivated staff member or an app token gets 403 everywhere, logout included, and is stuck | Q-05 | closed | Q-05 PR #67, decision 2: logout is catalogued `authenticated` (any valid token signs out); an account that is not active, unbanned staff gets 401 f… |
| F306 | Stale help texts on the Roles page and the category delete confirmation | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F307 | Permissions form offers Laravel-era route names: UI-created permissions grant nothing, editing a seeded one breaks it | Q-05 | closed | Q-05 PR #67, decision 3: `PermissionNames.Resolve` turns the form's Laravel-era names (`slider/.GET`, `client/*/.PUT`, `cashout-requests/*/accept/.… |
| F308 | Raw translation keys or Arabic text in the English UI (≈ F403) | Q-03 | closed | Q-03 PR #65, decision 5 (instances listed in `specs/Q03-small-fixes/spec.md`); `LocalizationCoverageTests`, `SmallFixesTests.English_answers_are_en… |
| F309 | A role can never be deleted, even an unused one (Laravel's always-true check kept) | Q-05 | closed | Q-05 PR #67, decision 4: `DeleteRole` deletes a role no manager holds (its permission links go with it); a held role keeps Laravel's 422 `has_users… |
| F310 | Admin profile save requires an e-mail ending in `@letters.com`; seeded `@ewan.test` staff cannot save | Q-05 | closed | Q-05 PR #67, decision 5: profile e-mail rule required, email, unique (any valid address, `@ewan.test` included) |
| F311 | Notification show/read/delete accept any staff member's notification (FE-28 says own only) | Q-02 | closed | Q-02, PR #64: own notification only (404 otherwise); `ProviderAccessTests.A_staff_member_shows_reads_and_deletes_only_their_own_notifications` |
| F312 | The 60-requests-per-minute limit answers 403, which looks like access denied | S-010 | wont-fix | Laravel parity kept: 429 answers 403 as Laravel's handler did (design §12 R2-7, S-008/S-010); the apps rely on the status. Decision recorded under … |
| F313 | Error-page URLs swapped (`/402` and `/403`) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F314 | `/profile/provider` is a dead URL-only page | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F315 | = F410 sliders, seen in the role matrix | S-021 | closed | Same fix as F410: S-021 PR #59, `SliderEndpointTests` |
| F316 | "Selected users" in Send notification lists clients only | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F317 | For superadmin `get_my_permissions` answers 422 and `admin_side_bar` answers `[]` | Q-05 | closed | Q-05 PR #67, decision 6: the superadmin holds every permission: `get_my_permissions`, `get_my_control_permissions` and `admin_side_bar` list them a… |
| F318 | Orders in `exit_from_the_store` are counted nowhere on Home | Q-06 | closed | Q-06 PR #68, decision 6: Home statistics add an `exit_from_the_store_orders` row |
| F400 | = F300, no role-aware UI (reference-data screens) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F401 | Route permission keys differ from the API keys; cancel-reason add/edit keys swapped | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F402 | A refused in-use delete shows an empty "Sorry!" pop-up: API sends `messages`, dialog reads `message` (= F502) | Z-01 | closed | Z-01 PR #77: fixed in the front end — Ewan-Vue-Admin@55cb22a `src/components/ew/api.js:78` reads `messages`, `Deleter.vue:115` (code check, FE-47) |
| F403 | English "something went wrong" text is Arabic (= F503) | Q-03 | closed | Q-03 PR #65, decision 5: en `dashboard.messages` translated; `SmallFixesTests.English_answers_are_english_and_arabic_answers_stay_arabic` |
| F404 | Raw translation keys as toasts (`dashboard/api.update.fail`, settings save) | Q-03 | closed | Q-03 PR #65, decision 5: missing keys added in both languages; `LocalizationCoverageTests.Every_key_the_api_answers_has_an_english_and_an_arabic_li… |
| F405 | Country delete confirmation still says cities stay linked | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F406 | `min_provider_wallet` rule is `max:0`, so any positive minimum is refused | Q-03 | closed | Q-03 PR #65, decision 2: `between:-1000000,1000000` (`SettingFeatures.MinProviderWalletRule`); `SmallFixesTests.A_positive_minimum_store_wallet_sav… |
| F407 | VAT, shipping mode/price, contact e-mail and app-store links cannot be edited from the dashboard | Q-05 | closed | Q-05 PR #67, decision 7: `settings` validates and saves `vat_percentage` (0–100), `shipping_on` (distance/city), `shipping_price` (≥0), `email`, `i… |
| F408 | District form has no map/polygon area | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F409 | The form allows whole digit counts only, so FE-3's 9.5 rounding is unreachable from the UI | S-016 | wont-fix | Not a defect: FE-3 rounding is the backend's guard for other callers (S-016, PR #21); whole digit counts are the intended UI. Decision recorded und… |
| F410 | Admin Sliders screen failed: S-021 not ported (= F315) | S-021 | closed | S-021 PR #59: `SliderEndpoints.cs` (v1 CRUD, V2 store/update); `SliderEndpointTests`; FE-32 |
| F411 | Rate titles have a backend but no admin screen | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F412 | Deleting a main category has no in-use guard: sub-categories become main, products keep the link | Q-03 | closed | Q-03 PR #65, decision 3: 422 `dashboard.messages.category_in_use` (`DestroyCategory`); `SmallFixesTests.A_category_with_sub_categories_or_products_… |
| F413 | Category search is `(level AND name) OR description` | Q-03 | closed | Q-03 PR #65, decision 6: `level AND (name OR desc)`; `SmallFixesTests.The_sub_category_search_stays_inside_its_parent`; FE-35 |
| F414 | Feature search matches the whole name only | Q-03 | closed | Q-03 PR #65, decision 7: `%keyword%`; `SmallFixesTests.The_feature_search_matches_part_of_a_name` |
| F415 | Category flag `provider_add_product` is stored but never read | Q-05 | closed | Q-05 PR #67, decision 8: own-product store/update accept only a category with `provider_add_product` (422 `category_ids.*` otherwise); `provider/ca… |
| F416 | Client cancel dialog loads reasons without a type, so provider reasons show too | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F417 | Provider reject dialog is free text and never offers the dashboard's provider reasons | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Provider@cb2093a: NOT FIXED) |
| F418 | Content lists sort by ordering only within the page | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F419 | App shows Privacy under a menu item labelled "Return policy" | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F420 | App Contact Us ignores phone, WhatsApp, address and Snapchat/TikTok | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Flutter@15ae214: NOT FIXED) |
| F421 | Switching a sub-category to main fails with the colour/size error | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F422 | Cities list has no country column or filter | Z-01 | closed | Z-01 PR #77: `GET dashboard/cities` items add `country_id` and take `?country_id=` (`CityEndpointTests.Dashboard_list_names_each_citys_country_and_… |
| F500 | Background calls the accountant may not make (filters, Home alerts, search) answer 403 and push it to access denied | F-04 | closed | F-04 PR #72 (decision 5): backend part = staff lookups; calls to routes the role has no key for (Home verification alert, product search) stay 403 … |
| F501 | = F300: buttons shown to every role, refusal only after the click | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F502 | = F402: empty delete pop-up on refused order/coupon deletes | Z-01 | closed | Z-01 PR #77: fixed in the front end (= F402) — Ewan-Vue-Admin@55cb22a `src/components/ew/api.js:78` (code check, FE-47) |
| F503 | = F403 (orders/finance messages) | Q-03 | closed | Q-03 PR #65, decision 5: handler texts from `api.errors.*` per language (`LaravelErrors`); `LocalizationCoverageTests.Error_answers_follow_the_requ… |
| F504 | Two staff accept the same withdrawal: the second gets a toast but the list does not reload (FE-26) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F505 | Legacy `/products` list sends `status=`, which the API ignores | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F506 | Legacy list: a failed Verify shows a success toast; Reject has no required reason | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: PARTLY) |
| F507 | Admin product form has no price, offer, stock, limit, features or size-guide fields | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F508 | Removing an existing image in the admin edit form only hides it | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F509 | Edit product: colour/size options empty until a category is re-ticked | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F510 | No UI to delete a variant or add stock; dead call targets `feature/{id}/details/{id}` | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F511 | `/providers/requests` calls routes .NET lacks and lists every provider | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F512 | Provider page's Products tab has no search (FE-12 fix unused) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F513 | Verify/reject success messages are English-only | Q-03 | closed | Q-03 PR #65, decision 5: keys `dashboard.verification.{product_verified,product_rejected,update_verified,update_rejected,apply_failed}`; `SmallFixe… |
| F514 | Image and size-guide changes show as URL text, not thumbnails | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F515 | Products-area and other backend features have no UI (stats, `products_without_paginate`, `withdrawals/{id}`, …) | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F516 | Banned clients are not marked; no ban/unban action | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F517 | Forms require fields the API treats as optional | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F518 | A single date shows as an active filter on Orders, though dates filter only in pairs | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
| F519 | Wallet transfer accepts 0 < amount < 1; the API requires at least 1 | Z-01 | wont-fix | front-end only, handoff FE-47 delivered (Z-01 PR #77; current state Ewan-Vue-Admin@55cb22a: NOT FIXED) |
