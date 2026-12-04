# 00 — Ewan: System & Business Analysis (entry point)

> **Audience:** solution architect and business analyst for the Laravel → .NET rewrite. Read this document first.
> **Hard constraint:** the three frontends must need **zero changes**: Flutter client app, Vue Admin and Vue Provider.
> **Sources:** analysis reports 02–11 in `analysis/` (map in §10.2). Citations use the form `NN§x.y`, meaning report NN, section x.y.
> - Where two reports disagree, this document checks the Laravel source and records the resolution in §0.2.
> - Report **10 §0.4** and report **11** correct earlier reports. When they conflict with older text, they win.
> - Findings marked **[SRC]** were confirmed directly in source while writing this document (branch `chore/speckit-init`, 2026-12-04).
> **Read-only:** no project file was changed. Secrets are not reproduced.

---

## 0. How to read this document

### 0.1 Conventions
| Term | Meaning |
|---|---|
| **LIVE** | Reachable from a routed screen that renders the trigger (10§0.1). |
| **DEAD** | Unreachable code, commented-out code, or a trigger that never renders. |
| **UNUSED** | A backend route that no frontend calls. |
| **URL-only** | A routed screen with no menu link. It can only be opened by typing the URL. |
| **404 today** | The frontend calls a path that Laravel has no route for. |
| **Admin `D:`** | `/api/dashboard/…` |
| **Admin `V2:`** | `/api/v2/dashboard/…` |
| **Admin `G:`** | `/api/general/…` |
| **Provider** | `/api/provider/…` and `/api/v2/provider/…` |
| **Client** | `/api/client/…` and `/api/v2/client/…` |

### 0.2 Conflicts between reports and how they were resolved
| # | Conflict | Resolution (evidence) |
|---|---|---|
| C1 | 07§2 calls the admin token "Laravel Passport". | **Wrong.** All API auth is `tymon/jwt-auth` with HS256 and no `exp` (06§1.2, `config/jwt.php`). There is no Passport package (06§8 composer list). |
| C2 | 09§1.3 says the Firebase RTDB base-URL lookup is dead. | It is dead only on Flutter `release`/HEAD. On the `main` line (the 2025-10 production line), `BASE_URL = result.data` from `base_url_client.json`. So it is a **live cut-over lever** for installed `main` builds (10§0.3e, 10§0.4). |
| C3 | 09§3.4 C10: product details uses `GET v2/client/products/{id}`. | That route **does not exist on any Laravel branch**. `release` builds therefore get a 404 on product details. `main` builds call v1 (10 FN-1). |
| C4 | 07§6.10: `DELETE products/images/{id}` exists only in v2. | It exists in **both** v1 (`routes/api/dashboard.php:120`) and v2 (10§0.4). |
| C5 | 07§0.8: only 4 live admin calls lack a route. | About **60 admin path templates** (10§2.2), which is **168 of 309** live method+path combinations (11§5.1), have no Laravel route. On the provider side it is about **193 of 218** (11§5.1). |
| C6 | 07§6.3: category and slider `toggle-*` switches are LIVE. | They sit inside `<!-- -->`, so they are DEAD-UI (10§0.4). |
| C7 | 05§2 / 06§5: `app_percentage` defaults to **15** at order creation. | `setting()` returns `false` when the key is missing, and `false ?? 15` is still `false`. So **0** is stored in `order_prices.app_percentage`, while `appPrice()` uses its own default of **1 %**. That matches 02§5.18. **[SRC]** `app/Traits/OrderOperation.php:324`. |
| C8 | 08§II.3 shows the provider UI flow as `pending → preparing → in_the_way → delivered → finished` and allows cancel from `in_the_way`/`delivered`. | The backend also has `exit_from_the_store`, which is accepted only from `preparing`. `provider_cancel` is refused for `delivered`/`finished`/`client_cancel`/`provider_reject`, and in any case it **always fails with 500**. **[SRC]** `Api/Provider/Order/OrderController.php:115-160, 309-311`. |
| C9 | 10 rule 27 says `urd` is "accepted on input". | Laravel's translatable locales are **only `ar`, `en`** (`config/translatable.php:13-16`). No `urd` handling exists anywhere in `app/` **[SRC]**. The Vue `urd[...]` fields are silently dropped. "Accepted" means "does not error". |
| C10 | 09§6: the Flutter reorder button checks `provider_rejected`. | The stored value is `provider_reject` (05§4) **[SRC grep]**, so the reorder button never appears for provider-rejected orders. This is a client-side defect (R-81). |
| C11 | 03§5.2 and 08 asked whether a provider mobile app exists. | The Vue provider portal uses 34 v1 + 4 v2 provider routes. Flutter uses none. 39 provider routes have no consumer in scope, and their shape suggests a former provider mobile app (10§0.4, 10§5.1). Still an open question (§9 Q5). |
| C12 | 08 describes provider self-registration but does not say whether admin approval is required. | `first_step_for_register` sets `is_admin_active_user=0`. That flag is checked only by `User::scopeActive()`, and `scopeActive()` is used only in dead code (`Api/Help/HomeController`). **[SRC grep]**. So **a self-registered provider is not blocked by any admin approval**, and the admin approval endpoint `change-provider-status` returns 404 (R-54). |

---

## 1. Executive summary

**What Ewan is.** Ewan (إيوان, "Ewan-Q", Al-Qassim) is a **Saudi multi-vendor B2C marketplace**.
- Shoppers browse a catalogue of products offered by many stores (providers) and fill one cart that can mix several stores.
- At checkout the platform splits the cart into **one order per store**. The orders share a `match_order_code`.
- Customers pay cash, by card (Tap Payments on the device) or from an in-app wallet.
- Each store moves its orders through a fulfilment lifecycle.
- The platform takes a commission (`app_percentage`) and settles store earnings through wallets, with withdrawal requests.
- Currency is SAR. The `api.messages.EGP` key renders "ر.س"/"SAR" (06§7).
- The codebase grew out of agency templates: a ride-hailing app ("ma7ta"), a restaurant POS and a corporate CMS. Large parts of it are therefore dead (§7).

**Who uses it**
| Actor | Channel | Backend prefix |
|---|---|---|
| Client (shopper) and guests | Flutter app `ewan_client` (Android `com.ewanapp.ewan`, iOS) | `/api/client`, `/api/v2/client` |
| Provider (store, also called "wholesaler" in the UI) | Vue Provider SPA (Vercel) | `/api/provider`, `/api/v2/provider` |
| Admin / superadmin | Vue Admin SPA (Vercel) | `/api/dashboard`, `/api/v2/dashboard` |

**System size**
| Metric | Value | Source |
|---|---|---|
| Laravel routes (`route:list`) | **362** in total: client 78 + v2 2; dashboard 176 + v2 16; provider 73 + v2 5; web/legacy 12 | 10§0.1 |
| Routes used by live frontend code | **257** live, plus 1 kept only for older Flutter builds | 10§0.2 |
| Routes referenced only by dead code | 5 | 10§0.2 |
| Routes no frontend calls | 87 (recommendation: port them all) | 10§0.2, §5 |
| Live FE calls with **no** backend route (404 today) | Flutter 2 live; Admin ≈60 path templates (168 method+path); Provider ≈75 templates (≈193 method+path) | 10§0.2, 11§5.1 |
| Database tables | **79** (84 migrations, 73 models, 13 observers) | 05§1 |
| Flutter app | 38 named routes / ≈40 screens; 281 Dart files, 30,190 lines | 09§1.4, §10 |
| Vue Admin | ≈60 routed screen groups; 321 live / 205 dead code files | 07§1.4, 10§0.1 |
| Vue Provider | 8 sidebar areas plus ≈40 URL-only admin-copy screens; 282 live / 181 dead files | 08§1.3, 10§0.1 |
| Automated tests | **None** (only skeleton examples) | 06§8 |
| Scheduled jobs / queue workers / realtime | None (queue is `sync`; no cron; no live broadcasting) | 06§5 |

**Headline risks**
1. **No server-side authorization.** Any valid JWT, including a client's, can call every admin and provider endpoint (06§1.4, 04§3.3.2).
2. **Money can be created from nothing** through several paths:
   - unverified Tap `source_id` / `transaction_id` (02§4.5, 10 rule 37);
   - client cancel refunds an **unpaid** card order (02§5.19);
   - any provider can mark **any** order `finished`, and can do it repeatedly, crediting its wallet each time (03§4.20).
3. **JWTs never expire** (06§1.2).
4. **Most Vue screens beyond the core flows have no backend.** That is about 168 of 309 admin calls and about 193 of 218 provider calls (11§5.1). This is a scope decision, not a port.

---

## 2. Actors and roles

All actors are rows in one `users` table, told apart by `users.user_type` (05§4, 06§1.1). Auth is JWT for every actor.

| Actor | `user_type` | How created | What they can do (live) | Evidence |
|---|---|---|---|---|
| **Guest** | none (identified by `guest_token` = device id) | Implicit | Browse the home page, catalogue, search and favourites; use a cart. The cart and favourites merge into the account on login, register or verify. | 09§0 rule 15, 10 rule 35 |
| **Client** | `client` | Self-register in Flutter with phone OTP | Account and addresses; browse and search; favourites; cart; coupons; checkout (cash/card/wallet); orders; cancel while `pending`; return; rate; wallet (view, top-up, withdraw); notifications; contact form; delete account | 02§4, 09§3/§5 |
| **Provider (store)** | `provider` (plus a `providers` row) | Self-register in two steps in the Vue Provider portal (OTP, then store data and categories), or created by an admin | Store profile and `is_open`; own products (v2, with re-verification of edits); incoming orders and status changes; wallet (ledger, charge, withdrawal request); notifications | 03§2, 08§2 |
| **Admin** | `admin` with `users.role_id` | Created by a superadmin or admin (`managers`) | Catalogue reference data; product moderation (verify/reject); providers and clients; orders (read and delete only); returns (read only); coupons; withdrawals (accept/reject); wallet charge/debit; notification broadcast; settings and CMS; RBAC editing; statistics | 04§2, 07§2 |
| **Superadmin** | `superadmin` | Seeded (`admin@info.com`) | As admin. Bypasses RBAC by design (`User::hasPermissions`, which is dead code anyway). | 05§3.1, 05§5 |
| Driver / courier | `driver` | **No working flow.** The ride-hailing template is dead (`routes/api.php` is fully commented out; `DriverMiddleware` does not exist). | Planned in S-COUR (`specs/002-courier-delivery`), not implemented | 06§9.2 |
| Accountant | (role "Accountant" planned) | Planned in S-ACCT (`specs/003-accountant-invoicing`), not implemented | Invoices, settlements, finance report | 06§9.3 |
| Consultant | `consultant` | Template leftover referenced in dead code only | — | 05§4 |
| "Wholesaler" / "Retailer" | UI vocabulary only | Providers are labelled wholesalers (تاجر جملة) in the Vue UI. The `facility-types` `provider`/`wholesale` labels are inverted. Facility types have **no backend**. | — | 07§5, 08§5 |

**How permissions work in practice**
- **Server side.** Live routes use only `auth:api` and `setLocale`.
  - `ClientMiddleware`, `ProviderMiddleware` and `AdminMiddleware` are not attached to any live route.
  - `User::hasPermissions()` checks a `permissions.route_name` column that has been dropped.
  - Provider login does not check `user_type`. The admin login request requires the email to belong to an `admin`/`superadmin` user, but the token it issues is just as unrestricted as any other.
  - Evidence: 06§1.3–1.4, 04§3.3, 05§3.1.
- **Client side.** Both SPAs fetch permissions through `permission_not_paginated` / `get_my_permissions`, but that call is commented out. Every permission check therefore returns `true`, and every logged-in user sees every screen (07§2.5, 08§1.3).

---

## 3. Business capability map (bounded contexts)

Notation for endpoint counts: **C** = client (Flutter), **P** = provider (Vue Provider), **A** = admin (Vue Admin). A count is routes **used live / defined** for that consumer, derived from the 10§1 matrix. Defect IDs (`R-nn`) refer to the register in §8.

```mermaid
flowchart LR
  subgraph Identity
    IAM[Identity and Auth]
    RBAC[Roles and Permissions]
  end
  subgraph Catalogue
    CAT[Categories]
    REF[Colors Sizes Features]
    PROD[Products and SKUs]
    LIST[Provider listings]
    VER[Product verification v2]
  end
  subgraph Commerce
    CART[Cart and Pricing]
    CPN[Coupons]
    ORD[Orders]
    RET[Returns]
    RATE[Ratings]
  end
  subgraph Money
    WAL[Wallet and Ledger]
    WD[Withdrawals]
  end
  subgraph Engagement
    NOTI[Notifications]
    CMS[CMS Settings Sliders]
    GEO[Locations]
    CON[Contacts]
  end
  IAM --> CART
  PROD --> LIST --> CART --> ORD
  CPN --> CART
  ORD --> RET
  ORD --> RATE
  ORD --> WAL
  RET --> WAL
  WAL --> WD
  ORD --> NOTI
  VER --> PROD
  GEO --> CART
```

### 3.1 Identity and authentication
- **Purpose.** Phone-or-email plus password login, with SMS OTP, for all actor types. Guests are identified by a device id. A JWT session lasts until logout.
- **Entities.** `users`, `profiles`, `devices`, `social_logins` (dead), `update_phones`, `password_resets` (dead), `providers` (store profile, 1:1 with a user) (05§1.1, §1.5).
- **Endpoints.**
  - C 23/23 used of the auth and profile set: register, verify, resend_code, edit_number, login, logout, forgot/check_code/reset_password, profile, add_phone, verify_phone, edit_password, update_lang, is_allow_notification, delete_my_account, count_of_values (10§1 #3–80).
  - P 13 used: first/second_step_for_register, verify, resend_code, edit_number, login, logout, forgot/check/reset, profile GET/POST, provider_data GET/POST, edit_password, update_lang.
  - A 6: login, logout, profile, update_profile, change_password.
- **Key rules.**
  - The OTP is `1111` unless the setting `use_sms_service=enable`, in which case it is a random 4-digit code sent through OurSMS with a `966` prefix (06§1.3, §4.4).
  - Client login answers **402** for bad credentials. Admin login answers **403**.
  - A provider whose registration is incomplete gets a **403** that carries a working `token` and `register_complete_step` (06§1.3, 10 rule 19).
  - The token is minted on login, verify, provider step 2, and on **every** `profile` GET/POST (10 rule 23).
  - Every Flutter response that returns a user must include `data.token`, or the app silently logs the user out (09§0 rule 14).
  - The guest cart and favourites merge on login, register and verify (02§4.1).
- **Known defects.** R-01, R-02, R-03, R-07, R-08, R-09, R-10, R-36, R-60.

### 3.2 Roles and permissions (RBAC)
- **Purpose.** Admin roles that drive the admin sidebar. **Nothing is enforced** (see §2).
- **Entities.** `roles` (+`role_translations`), `permissions` (+tr), `permission_labels` (+tr), `permission_categories` (+tr), `permission_role`, `users.role_id` (05§1.1).
- **Endpoints.**
  - A 25 used: role, permission, permission_category and permission_label CRUD plus `*_not_paginated`.
  - 4 unused: `admin_side_bar`, `get_my_permissions`, `get_my_control_permissions`, `managers/{id}/active`.
  - P: role/admin screens are URL-only copies with no backend (10§2.3b).
- **Key rules.**
  - Role delete always returns **422 with `status:"success"`** (10 A-5).
  - The permission tree (`front_route_name`, `show_in_side_bar`, `icon`) exists **only in production data**. There are no seeders (05§5).
- **Known defects.** R-01, R-38, R-65, R-73.

### 3.3 Catalogue: categories, colours, sizes, features, products and variants
- **Purpose.** An admin-managed category tree with filterable attributes, and products with SKUs.
- **Two catalogue generations exist** (05§2 narrative):
  - **V1 (admin catalogue).** An admin creates `products` and their `product_details` (SKU: colour, size, features, price, offer_price, stock). Providers "carry" a product through `provider_products` and set their own price and stock per SKU in `provider_product_details`. **Customers buy `provider_product_details`.**
  - **V2 own products (2024+).** `products.provider_id` marks a product owned by a store. Creating one also writes a `provider_products` row and a `provider_product_details` row, so the V1 cart and order pipeline keeps working.
- **Entities.** `categories` (self-tree, `have_color`, `have_size`, `provider_add_product`), `colors`, `sizes`, `category_sizes`, `features`, `feature_values`, `category_features`, `products` (+`parent_id`, `verification_*`), `product_translations`, `product_details`, `product_media`, `category_products`, `provider_products`, `provider_product_details`, `category_provider` (V2 store↔category), `provider_categories` (legacy), `favourite_products`, `searches` (05§1.4).
- **Endpoints.**
  - C ≈16 used: home, providers, providers/{user}, get_categories, categories/{id}, main_category, category/{id}/products, category/{id}/filter, products/search, v1 products/{id} (legacy builds), search history ×2, favourites ×2, rate_titles. Plus `v2/client/products/{id}`, which returns **404** (R-46).
  - A ≈45 used: category, color, size and feature CRUD; `category_tree`; `get_all_*`; `get_categories_features`; v1 product list/show/delete; v2 product create/update/show.
  - P: `categories`, `category_tree`, and v2 `own_products` list/create/show/update, plus v1 delete (10§1).
- **Key rules.**
  - Colour and size are allowed only if the **root** category has `have_color`/`have_size`. All of a product's categories must share one root. A sub-category cannot set `have_color` or `have_size` (04§2.7, 2.15; 03 OwnProductRequest).
  - Customers see only products with `verification_status='verified' AND parent_id IS NULL AND is_active=1` (05§2). Search, home and v1 product details leak unverified products (R-41).
  - Product list page size is 16. Sorts: `top_rate`, `price_low_to_high`, `price_high_to_low`, `new_arrival`, `most_popular`, `recommended`. Filters: price, colours, sizes, features (02§4.10).
  - `offer_price < price`. `percentage = offer_price / price × 100`, which divides by zero when the price is 0 (05§3.3).
- **Known defects.** R-41, R-42, R-46, R-47, R-48, R-49, R-58, R-68, R-75.

### 3.4 Product verification (v2 "pending copy")
- **Purpose.** Admin moderation of provider-owned products. Edits to an already-verified product wait as a **pending child copy** until an admin approves them.
- **Entities.** `products.parent_id`, `verification_status` (`pending|verified|rejected`), `verification_date`, `verification_comment`, `verified_by`. Trackable fields are defined in `config/trackable_product_fields.php` (05§1.4, 06§5).
- **Endpoints.**
  - P: `v2/own_products` GET/POST/GET{id}/PATCH, plus v1 DELETE.
  - A: `V2:verification/products/{id}` GET, `/verify`, `/reject`, plus `verification/stats` (unused).
  - 10§1 #333–352.
- **Key rules.** See flow §4.5.
  - A new own product starts as `pending`.
  - Editing a `pending` or `rejected` product updates it in place. A `rejected` product goes back to `pending`.
  - Editing a `verified` product with trackable changes creates a child (`parent_id`, `pending`).
  - If a pending child already exists, the edit returns 422 with `has_pending_update:true`.
  - Admin **verify** applies the child to the parent, deletes the child, and notifies the provider (DB + FCM).
  - Admin **reject** stores the reason and notifies the provider. The child is kept.
  - Evidence: 03§2 E77, 04§2.16.
- **Known defects.** R-22, R-47, R-49.

### 3.5 Cart, pricing and checkout
- **Purpose.** A guest or user cart that can span several stores. Pricing covers VAT, coupon, shipping and commission. Checkout splits the cart into one order per store.
- **Entities.** `carts`, `cart_products` (`provider_id` added in 2025-03), `orders`, `order_items`, `order_prices`, `order_coupons` (05§1.6).
- **Endpoints.** C 9 used: `carts` GET/POST via **POST + `_method`**, update_count, delete item, reorder, check_coupon, coupons, orders POST, `orders/{id}/is_payment`. `DELETE carts` is unused (10§1 #13–18, 24, 31, 50, 54).
- **Key rules** (02§4.7, §4.9; 06§5; **[SRC]** `OrderOperation.php:271-375`):
  1. Pre-checks run inside the request's `rules()`: cart not empty; stock; coupon valid; wallet balance ≥ total (shipping excluded); address owned; `pay_type ∈ {cash, card, wallet}`.
  2. The store must be open (`is_open`), and the provider's wallet must be above `min_provider_wallet` (the "arrears" gate). Both checks look only at **`cart.provider`**, a single provider (R-15).
  3. One `orders` row is created per provider. All share `match_order_code = rand(100000,999999)`.
  4. Order items take a price snapshot: the offer price when `is_offer`. Stock is decremented on the provider SKU and on the **first** `product_details` row of the product.
  5. Shipping depends on the `shipping_on` setting:
     - `distance`: haversine km × `shipping_price`;
     - `city`: `city.shipping_price × providerCount × 75 %`;
     - free when the coupon is `free_shipping` or subtotal ≥ `total_product_for_discount_shipping`.
  6. Coupon: the whole-cart discount is applied to **each** provider order, and `num_of_used++` happens per order (R-16).
  7. VAT = `vat_percentage` (default 1 %) of the subtotal before discount. `total = max(subtotal−discount, 0) + shipping + VAT`. `app_price` = `app_percentage` (default 1 %) of the total.
  8. The cart is deleted.
  9. **Only the latest order** is wallet-debited, marked `paid`, notified to its provider and returned to the app (R-15).
  10. Card payment: the app runs the Tap SDK, then posts `transactionId` to `orders/{id}/is_payment`, which marks the order paid **without verification** (R-04).
- **Known defects.** R-04, R-15, R-16, R-17, R-18, R-19, R-20, R-21, R-27, R-37.

### 3.6 Orders and lifecycle
- **Purpose.** Per-store fulfilment, client cancellation, admin monitoring.
- **Entities.** `orders` (`status`, `is_payment`, `pay_type`, `transactionId`, `order_status_times`, `match_order_code`, `reject_reason_id`, `item_returned`), `order_items`, `order_prices`, `reject_reasons` (05§1.6).
- **Endpoints.**
  - C 5 used: orders list/show, cancel_order, is_payment, reject_reasons.
  - P 4 used: orders, orders/{id}, change_status/{id}, provider_clients. Five more are unused and five return 500 (missing methods).
  - A 3 used: orders list, show, DELETE. **There is no admin status-change endpoint** (04§2.17, 07§3).
- **Key rules.** State machine in §4.3. Notifications: each provider transition notifies the client (DB + FCM). A client cancel notifies the provider (DB + FCM). Order creation notifies the provider (DB only) and all admins (`ManagementNotification`) (03 E42, 02§3).
- **Known defects.** R-05, R-06, R-23, R-24, R-25, R-34, R-35, R-79.

### 3.7 Returns
- **Purpose.** A client requests a partial or full return of a finished order. The store accepts or rejects each item.
- **Entities.** `return_orders`, `return_order_items` (`pending|accepted|rejected`), `order_items.returned_*`, `order_prices.returned_price` (05§1.6).
- **Endpoints.**
  - C 1: `POST return_orders`.
  - P **0 used**: `change_return_status`, `return_orders`, `return_orders/{id}` and `delete_return_order` all exist but no frontend calls them.
  - A 2 used (read only): `return_orders` list/show. The admin delete calls `DELETE delete_return_order/{id}`, which returns **404** (10 AN-1).
- **Key rules.**
  - One return per order, within `allowed_days_for_return`.
  - `returned_price = item.price × qty`. The items are created inside `ReturnOrderObserver`, with no quantity validation.
  - On accept, card and wallet orders refund the client wallet and debit the provider wallet (02§4.7, 03 E43, 05§3.6).
- **Business gap.** **No live screen can accept or reject a return.** Returns are created but never processed (R-28).
- **Known defects.** R-26, R-28, R-29, R-30.

### 3.8 Coupons
- **Entities.** `coupons` (`discount_type value|percentage`, `max_discount`, `max_used_num`, `max_used_for_user`, `start_at`, `end_at`, `apply_coupon_on`, `apply_ids`, `addtion_options=free_shipping`), `order_coupons` (05§1.6).
- **Endpoints.** C 2: `coupons` (list), `check_coupon`. A 5: coupon CRUD.
- **Key rules.**
  - Checks in order: active → not exhausted (a NULL max counts as exhausted) → per-user limit → date window (02§4.12).
  - The admin form forces `apply_coupon_on='all'`, so scoped coupons are impossible (04 item 28).
  - Planned S-CPN adds audience targeting (06§9.1).
- **Known defects.** R-16, R-39.

### 3.9 Wallet, ledger, withdrawals, charge, arrears
- **Entities.** `wallets` (balance, double), `wallet_transactions` (`type charge|withdrawal`, before/after, `transaction_id`, `bank_data`), `withdrawals` (`pending|accepted|rejected`, **`amount` varchar**) (05§1.7).
- **Endpoints.**
  - C 4: `wallet_transations`, `all_transations`, `charge`, `withdrawals`.
  - P 3 used: `all_transations`, `charge`, `withdrawals`.
  - A 4 used: `transactions/{user}`, `charge/{user}`, `withdrawals`, `change_status/{withdrawal}`. Also called but failing: `POST withdrawals` returns **500**; `all_transations` and `charge` with no id return **404** (10 AN-2/3/4).
- **Ledger events** (03 E42/E43; **[SRC]** provider and client `OrderController`, `ReturnOrderController`):

| Event | Wallet effect |
|---|---|
| Wallet checkout | client −total (`withdrawal`) |
| Client top-up (`charge`) | client +amount; the Tap id is not verified |
| Provider top-up (`charge`) | provider +amount; the `transaction_id` is typed by hand |
| Order `finished`, non-cash | provider +(total − app_price) |
| Order `finished`, cash | provider −app_price (may go negative, which creates "arrears") |
| `provider_reject` / `provider_cancel` on a paid card order or a wallet order | client +total |
| `client_cancel` on a card or wallet order | client +total (**even when unpaid**) |
| Return item accepted (card/wallet) | client +price, provider −price |
| Admin `charge/{user}` | ± amount (`type`), up to `max_charge` |
| Admin accepts a withdrawal | user −amount |

- **Arrears.** There is no arrears entity or endpoint. "Arrears" is the computed flag `is_pay_his_arrears = !(wallet.balance <= min_provider_wallet)`, and that flag is computed for the **viewing** user. The setting `min_provider_wallet` (validated `max:0`) also blocks checkout from a store in debt (03§2.A, 04§2.21, 02§4.7).
- **Known defects.** R-04, R-05, R-06, R-31, R-32, R-33, R-40, R-56, R-61.

### 3.10 Ratings
- **Entities.** `provider_product_rates` (rate 1–5, `review`, `emoji`, `rate_title_id`, images through `app_media`), `rate_titles` (05§1.6).
- **Endpoints.**
  - C 4: `rates` POST, `rates/{detail}`, `my_rates`, `rate_titles`.
  - A 1 used: `rates` list. The delete is DEAD-UI. `rate_titles` CRUD ×5 is unused.
- **Key rules.** The average is recomputed on save. The client may rate only after `finished` (a Flutter UI rule; 09§6). The server checks **nothing**: not ownership, not delivery, not duplicates (02§4.4).
- **Known defects.** R-14, R-44.

### 3.11 Notifications
- **Entities.** Laravel `notifications` table (UUID id, FQCN `type`, JSON `data`), `devices` (FCM tokens) (05§1.1, 06§4.3).
- **Endpoints.**
  - C 3 used of 5.
  - P 3 used. The list call **marks everything read** and is polled on every route change.
  - A 4 used: list (with `unread_count`), show (marks read), delete, POST broadcast (10§1).
- **Key rules.**
  - FCM HTTP v1 pushes carry **only title and body**. The language comes from `users.locale`. Huawei tokens are never pushed. Android channel is `home_food`.
  - The `data` layouts in the DB differ per notification class. `sender_data` is an object in order notifications but a JSON **string** in management notifications (06§4.2–4.3).
  - Flutter taps always open the notifications tab. The in-app list routes by `key`, `key_id` and `order_id` (09§4.1).
  - Broadcast: `type ∈ all|client|provider|user`. One DB row is written per recipient, then FCM is called synchronously (04§2.23).
- **Known defects.** R-43, R-45, R-59.

### 3.12 Locations
- **Entities.** `countries` → `cities` (`is_shipping`, `shipping_price`) → `districts`, all translatable, each with an optional polygon `area`. `addresses` (05§1.2).
- **There is no "areas" entity.** "Area" is a polygon column. Admin "zones" have no backend (04§2.4–2.6, 10§2.2b).
- **Endpoints.**
  - C 3: countries, country/{id}/cities, all_cities, plus addresses ×5.
  - P 3: countries, cities, districts.
  - A 17: CRUD plus lookups.
- **Key rules.**
  - `PhoneNumberByCountry`: for `966`, exactly 9 digits; for `20`, 10 digits.
  - Polygons are sent as `area[i][lat|lng]` and returned as `[{lat,lng}]` including the closing point (06§5, 05§3.5).
- **Known defects.** R-50 (country update rewrites every user's `phone_code`), R-71.

### 3.13 CMS, settings, sliders, static pages
- **Entities.** `abouts`, `terms`, `privacies` (+tr, per-locale image), `sliders` (`type provider|category`, `product_ids`), `settings` (key/value, no unique key), `reject_reasons`, `rate_titles` (05§1.3).
- **Endpoints.**
  - C 6: about, policy, terms, contact GET, home sliders, return_policy (unused).
  - A ≈27: about, privacy, terms and slider CRUD; settings GET/POST.
  - The **website CMS** (`home-hero-*`, `about-*`, blogs, events, governance, services, UN goals, members, structure) has **no backend** (10§2.2b).
- **Key rules.**
  - `setting()` returns `false` when a key is missing, and code depends on that.
  - Settings keys are listed in 05§4 and 06§8.
- **Known defects.** R-52, R-53, R-57.

### 3.14 Contacts and support
- **Entities.** `contacts`. There are no ticket tables (10§0.3d).
- **Endpoints.**
  - C: `contact` GET/POST.
  - A: `contacts*`, `tickets*`, `ticket-types*` and `join-request` all return **404**. Socket.io has no server.
- **Business gap.** Messages from the client contact form are stored, but **no screen can read them** (10§2.2 note). See R-55.

### 3.15 Statistics and reports
- A: `statistics` returns 18 tiles: counts, plus earnings computed as `SUM(app_price)` over finished orders. The "daily" earnings tile is always null, and the tile `id` is random (04§2.3, item 18).
- `reports` returns **404**.
- Planned S-ACCT finance reports are not implemented (06§9.3).

---

## 4. End-to-end business flows

### 4.1 Client registration, OTP and login (02§4.1, 06§1.3, 09§3.2)
1. The app calls `POST client/register` (multipart). The server creates the user with `is_active=0`, a profile and a wallet, and sets `verified_code` to 1111 or a random code. **No SMS is sent.** The code is echoed back in `dev_message`.
2. The app calls `POST client/verify` with `phone`, `country_id`, `code`, `device_token`, `type` and `guest_token`. The server activates the user, stores the device, mints a JWT, and merges the guest cart and favourites.
3. Optional: `resend_code` stores `1111` but sends a random code when SMS is enabled, so the two can differ. `edit_number` sends an SMS but keeps the old stored code.
4. The app calls `POST client/login` with phone or email, `password`, `device_token`, `type`, `guest_token` and `locale`:
   - bad credentials → 402;
   - unverified → 403 with `is_verify:false`, and a new OTP is issued (the app routes to the OTP screen);
   - inactive or banned → 403;
   - success → the user object including `token`.
5. Forgot password: `forgot_password` (returns `data.code`) → `check_code` (200 even when the code is wrong) → `reset_password`.
6. `logout` deletes the device row and blacklists the token's `jti`.

```mermaid
sequenceDiagram
  participant App as Flutter app
  participant API as Laravel API
  participant SMS as OurSMS
  App->>API: POST client/register (phone, password, guest_token)
  API-->>App: 200 dev_message = OTP (no SMS sent)
  App->>API: POST client/verify (phone, code, device_token)
  API->>API: activate user, save device, merge guest cart and favourites
  API-->>App: 200 data = User with token (JWT, no exp)
  App->>API: POST client/login (phone, password)
  alt bad credentials
    API-->>App: 402
  else not verified
    API->>SMS: send OTP when use_sms_service is enable
    API-->>App: 403 is_verify false
  else ok
    API-->>App: 200 data = User with token
  end
```

### 4.2 Browse → cart → checkout → payment (02§4.7/4.9, 09§3.6, [SRC])
1. Home (`client/home`) shows sliders, root categories and 5 random products. Then the category product list, filters (`category/{id}/filter`) and search.
2. Product details are fetched with `GET client/products/{id}` on `main` builds. `release` builds call the v2 path, which returns 404.
3. Add to cart: `POST client/carts` with `_method=POST`, `provider_product_detail_id` and `quantity`. The stock check runs in validation. The cart may mix stores.
4. Load the cart: `POST client/carts` with `_method=GET`. The response root carries the invoice: subtotal, coupon, VAT, shipping, total.
5. Apply a coupon: `POST client/check_coupon` with `code`.
6. Choose an address (`client/addresses`), then `POST client/orders` with `address_id`, `pay_type`, `code` and `note`. The server splits the cart per provider (§3.5).
7. When `pay_type=card`: the app reads the Tap mode from Firebase RTDB `payment_mode.json`, runs the goSell SDK, and on success posts `POST client/orders/{id}/is_payment` with `transactionId = source_id`. The order is marked paid **without verification**.
8. When `pay_type=wallet`: the server debits the wallet at order creation, for the latest order only.

```mermaid
sequenceDiagram
  participant App as Flutter app
  participant API as Laravel API
  participant RTDB as Firebase RTDB
  participant Tap as Tap goSell SDK
  App->>API: POST client/carts _method=POST (detail id, qty)
  App->>API: POST client/check_coupon (code)
  API-->>App: cart invoice (subtotal, coupon, VAT, shipping, total)
  App->>API: POST client/orders (address_id, pay_type, code)
  API->>API: validate stock, coupon, wallet balance
  API->>API: for each provider in cart create order with shared match_order_code
  API->>API: decrement stock, add order_prices and order_coupons, delete cart
  API->>API: wallet debit and notify only for the LATEST order
  API-->>App: data = latest Order
  opt pay_type is card
    App->>RTDB: GET payment_mode.json
    App->>Tap: start session SAR amount
    Tap-->>App: SUCCESS source_id
    App->>API: POST client/orders/{id}/is_payment transactionId
    API->>API: mark paid, no gateway verification
  end
```

### 4.3 Order lifecycle state machine (as implemented)
| Transition | Actor and endpoint | Server guard **[SRC]** | Side effects | Notification |
|---|---|---|---|---|
| (create) → `pending` | Client `POST orders` | cart and request validation | stock −, coupon used, `order_status_times=[{pending}]` | Provider DB only; all admins `ManagementNotification` (`notify_type:"order"`) |
| `pending` → `client_cancel` | Client `POST orders/cancel_order/{id}` with `status=client_cancel` | own order **and** `pending` | stock restored; card or wallet → client +total (even when unpaid) | Provider DB + FCM |
| `pending` → `provider_reject` | Provider `POST change_status/{id}` | own order **and** `pending` | stock restored; paid card or wallet → client +total | Client DB + FCM |
| → `preparing` | Provider | **none**: only `Order::firstOrFail()`, i.e. some order exists | — | Client DB + FCM |
| `preparing` → `exit_from_the_store` | Provider | own order **and** `preparing` | — (the message text says "in_the_way") | Client DB + FCM |
| → `in_the_way` | Provider | only that the provider has *some* order | — | Client DB + FCM |
| → `delivered` | Provider | only that the provider has *some* order | `is_payment='paid'` | Client DB + FCM |
| → `finished` | Provider | only that the provider has *some* order; **repeatable** | non-cash: provider +(total−app_price); cash: provider −app_price | Client DB + FCM |
| → `provider_cancel` | Provider | not in `finished`/`client_cancel`/`provider_reject`/`delivered` | **always 500** (`update()` called on an int id) | — |

Notes:
- The `order_status_times` mutator is never fed after `pending`, because `status_times` is not a column and Laravel drops it (05§3.2).
- The timeline shown to users (`order_status[]`) is computed from that JSON (02§3).
- Customer list filters also use the virtual keys `canceled` and `returned` (05§4).
- The admin cannot change order status (07§3).

```mermaid
stateDiagram-v2
  [*] --> pending: client checkout
  pending --> client_cancel: client (guarded)
  pending --> provider_reject: provider (guarded)
  pending --> preparing: provider (NO guard)
  preparing --> exit_from_the_store: provider (guarded)
  exit_from_the_store --> in_the_way: provider (no state guard)
  preparing --> in_the_way: provider UI path (no state guard)
  in_the_way --> delivered: provider sets is_payment paid
  delivered --> finished: provider wallet settlement
  preparing --> provider_cancel: intended, always 500 today
  in_the_way --> provider_cancel: intended, always 500 today
  client_cancel --> [*]
  provider_reject --> [*]
  finished --> [*]
  note right of finished
    Any provider can force any order
    to preparing, in_the_way, delivered
    or finished, repeatedly (R-05)
  end note
```

The Vue Provider UI sends `pending → preparing → in_the_way → delivered → finished`, and sends reject/cancel as multipart. Its reject/cancel buttons **never fire**, because of an undeclared variable (08 OR-02/04; R-79).

### 4.4 Returns (02§4.7, 03 E43, [SRC] `ReturnOrderController.php`)
1. The Flutter app offers a return only on a `finished` order that has no existing return (09§6).
2. `POST client/return_orders` with `order_id`, `text`, `emoji`, `items[i][id]`, `items[i][quantity]` and `images[i]`. The server checks ownership, one return per order, and the `allowed_days_for_return` window.
3. `ReturnOrderObserver::created` creates `return_order_items` with status `pending` and `returned_price = price × qty`. Sets `orders.item_returned=1` and notifies the provider (DB + FCM).
4. The provider decides per item with `POST provider/change_return_status/{item_id}` and `status=accepted|rejected`. **No frontend calls this today.**
   - On accept: update the item and the order prices, restore stock, and for card or wallet orders credit the client and debit the provider. The refund with a coupon is `returned_price × coupon_percentage / 100`, which is the wrong formula (R-29).
   - On reject: the reason is discarded.
5. The admin can only list and view returns.

```mermaid
sequenceDiagram
  participant C as Client app
  participant API as Laravel API
  participant P as Provider (no live UI)
  C->>API: POST client/return_orders (order_id, items, images)
  API->>API: observer creates return_order_items pending
  API-->>P: DB and FCM notification
  P->>API: POST provider/change_return_status/{item} accepted or rejected
  alt accepted and order paid by card or wallet
    API->>API: client wallet plus price, provider wallet minus price, restock
  end
  API-->>C: DB and FCM notification
```

### 4.5 Provider onboarding and product approval (03§2, 08§3, 04§2.16)
1. `POST provider/first_step_for_register` creates the user with `user_type=provider`, `is_active=0`, `is_admin_active_user=0` and `register_complete_step=1`. No wallet yet. The OTP is echoed in `dev_message`.
2. `POST provider/verify` checks the OTP and returns a **register token**.
3. `POST provider/second_step_for_register`, authenticated with the register token, sends `store_name`, location, image and `category_ids[]` (children only). The server creates the `providers` row, syncs `category_provider` and `provider_categories`, creates a wallet (a new row every time), sets `register_complete_step=2` and mints a JWT.
4. **There is no admin approval gate** (C12). There is no Wathq or commercial-registration check in the live flow. Wathq appears only in the admin-copy "wholesalers" screens, through a broken relative URL (10 PN-2).
5. Products (v2):

```mermaid
stateDiagram-v2
  [*] --> pending: provider POST v2 own_products
  pending --> verified: admin verify
  pending --> rejected: admin reject (reason)
  rejected --> pending: provider edits product
  pending --> pending: provider edits in place
  verified --> verified_with_child: provider edits tracked fields
  state verified_with_child {
    [*] --> child_pending
    child_pending --> child_applied: admin verify (child copied to parent, child deleted)
    child_pending --> child_rejected: admin reject (child kept)
  }
  verified_with_child --> verified: approval applied
  note right of verified_with_child
    A second edit while a child is pending
    returns 422 with has_pending_update true
  end note
```

Notifications: `ProductVerificationApproved` and `ProductVerificationRejected` go to the provider (DB + FCM, `notify_type:"product_verification"`) (06§4.3).

### 4.6 Wallet top-up, withdrawal and arrears (02§4.5, 03 E47–50, 04§2.22)
1. Top-up. Client: Tap SDK then `POST client/charge` with `amount` and `transaction_id=source_id`. Provider: `POST provider/charge` with a hand-entered `transaction_id`. Either way the wallet is credited at once with **no verification**, up to `max_charge` (default 10000).
2. Withdrawal request: `POST {client|provider}/withdrawals` with `amount` and bank fields. Validation checks the balance and that no other request is pending. The balance is **not** held. Admins are notified (`ManagementNotification`). `currency` is hard-coded to `'EGP'`.
3. The admin accepts or rejects with `POST dashboard/change_status/{withdrawal_id}`:
   - accept re-checks the balance, writes a `withdrawal` transaction with `bank_data`, and decrements the wallet;
   - reject requires `rejected_reason`;
   - the user is **not** notified, because the code is commented out.
4. Admin manual adjustment: `POST dashboard/charge/{user_id}` with `type=charge|withdrawal`.
5. Arrears: cash orders push the provider balance down by `app_price` at `finished`. Once the balance is ≤ `min_provider_wallet`, checkout from that store fails with "provider not available". The provider clears it by topping up through `charge`.

```mermaid
sequenceDiagram
  participant U as Client or Provider
  participant API as Laravel API
  participant A as Admin
  U->>API: POST charge (amount, transaction_id)
  API->>API: wallet plus amount, no gateway check
  U->>API: POST withdrawals (amount, bank data)
  API->>API: check balance and no pending request, balance NOT held
  API-->>A: ManagementNotification
  A->>API: POST dashboard/change_status/{id} accepted or rejected
  alt accepted
    API->>API: re-check balance, ledger withdrawal, wallet minus amount
  end
```

### 4.7 Ratings (02§4.4, 09§3.7)
1. On a `finished` order, Flutter shows "rate" per item. `GET client/rate_titles`, then `POST client/rates` with `rate` (may be 0), `order_id`, `provider_product_detail_id`, `emoji`, `review` and `images[i]`.
2. The server saves the rate, the observer stores the images, and the averages are recomputed. There are **no** checks.
3. `GET client/rates/{detail}` returns ROOT counters and percentages. Any review with images makes the Flutter screen crash, because `images` is an object (10 F-3).
4. The admin lists rates. The delete action is DEAD-UI.

### 4.8 Admin notification broadcast (04§2.23, 07§3)
1. Admin `POST dashboard/notifications` with `title`, `body`, `type=all|client|provider|user` and `user_ids[i]`.
2. The server writes one `ManagementNotification` row per recipient (`notify_type:"management"`, `sender_data` as a JSON string), then calls `pushFcmNotes` synchronously: one HTTP call per device token, OAuth minted per send.
3. Flutter shows the push. Tapping it opens the notifications tab.

```mermaid
sequenceDiagram
  participant A as Vue Admin
  participant API as Laravel API
  participant DB as notifications table
  participant FCM as FCM HTTP v1
  A->>API: POST dashboard/notifications (title, body, type, user_ids)
  API->>DB: insert ManagementNotification per recipient
  loop each android or ios device token
    API->>FCM: OAuth token then messages:send (title and body only)
  end
  API-->>A: 200
```

---

## 5. Data overview

### 5.1 ER summary by context (full schema in 05§1; ER diagram in 05§2)
| Context | Tables (79 total) | Notes |
|---|---|---|
| Identity and access | users, profiles, devices, social_logins, update_phones, password_resets, roles(+tr), permissions(+tr), permission_labels(+tr), permission_categories(+tr), permission_role, loging_actions(+tr), notifications | One `users` table for every actor; `providers` is a 1:1 extension |
| Providers | providers, provider_categories (legacy, FK → providers.id), category_provider (V2, FK → users.id) | **Identity split**: every other `provider_id` references `users.id` (05§6.1-5) |
| Geography | countries(+tr), cities(+tr), districts(+tr), addresses | MySQL `polygon` areas (NetTopologySuite needed) |
| Catalogue | categories(+tr), colors(+tr), sizes(+tr), category_sizes, features(+tr), feature_values(+tr), category_features, products(+tr), product_details, product_media, category_products, provider_products, provider_product_details, favourite_products, searches | Customers buy `provider_product_details` |
| Cart and orders | carts, cart_products, coupons, orders, order_items, order_prices, order_coupons, return_orders, return_order_items, provider_product_rates, rate_titles(+tr), reject_reasons(+tr) | `match_order_code` groups a checkout (no index) |
| Wallet | wallets, wallet_transactions, withdrawals | Balance is updated in place; the ledger records before/after |
| CMS | abouts(+tr), terms(+tr), privacies(+tr), sliders(+tr), settings, app_media (polymorphic), contacts | `app_media` uses FQCN type strings |
| Framework | jobs, failed_jobs | Not needed in .NET (05§6.3-7) |

Planned additions, not implemented (06§9):
- S-CPN: `coupons.audience_type`, `target_segments`, `coupon_user`.
- S-COUR: `orders.delivery_*`, `courier_profiles`.
- S-ACCT: `invoices`, `invoice_items`, `invoice_sequences`.

### 5.2 Enums and status values glossary (05§4, 02§3, 04§3, 07§5, 08§5)
| Field | Values (exact spellings are contract) |
|---|---|
| `users.user_type` | `superadmin`, `admin`, `client`, `provider` (+ `driver`, `consultant` dead; `accountant` planned) |
| `orders.status` | `pending`, `preparing`, `exit_from_the_store`, `in_the_way`, `delivered`, `finished`, `client_cancel`, `provider_reject`, `provider_cancel`. List filter pseudo-keys: `canceled`, `returned` |
| Order statuses shown by Vue only (template, never stored) | `admin_accept`, `admin_rejected`, `admin_cancel`, `admin_processing`, `admin_shipping`, `admin_delivered`, `admin_in_progress`, `accepted`, `refused`, `rejected`, `cancelled`, `completed`, `ready_to_finish` |
| `order_status[].status` (timeline) | `done`, `in_progress`/`current`, `waiting` |
| `orders.is_payment` | `not_paid` (default), `paid` |
| `orders.pay_type` | `cash`, `card`, `wallet` (Vue also labels `online`, `visa_master`) |
| `return_order_items.status` | `pending`, `accepted`, `rejected` |
| `withdrawals.status` | `pending`, `accepted`, `rejected` |
| `wallet_transactions.type` | `charge` (credit), `withdrawal` (debit) |
| `products.verification_status` | `pending`, `verified`, `rejected`. Provider query aliases: `accepted→verified`, `refused→rejected` |
| `coupons.discount_type` / `apply_coupon_on` / `addtion_options` | `value`, `percentage` / `all` (+ `special_*`, `except_*` in code) / `free_shipping` |
| `sliders.type` | `provider`, `category` |
| `reject_reasons.type` | `client`, `provider` |
| `devices.type` | `ios`, `android`, `huawei` (Huawei is never pushed) |
| `users.register_complete_step` | `1` (registering), `2` (complete) |
| Notification `notify_type` | `client`, `provider`, `order`, `management`, `product_verification`, `withdrawal` |
| Notification send `type` (admin) | `all`, `client`, `provider`, `user` |
| Approval pattern (no backend) | `pending`, `accepted`, `refused` (deals, stories, providers, users) |

### 5.3 Translation model (ar / en / urd)
- **Model data.** `astrotomic/laravel-translatable` with one `{entity}_translations` table per entity (`locale` ∈ **`ar`, `en`**), `use_fallback=false`. A missing translation becomes `null`, and in some resources that is a 500 (05§3, 06§2.3).
- **Input.** Bracket keys `ar[name]`, `en[name]`. The Vue SPAs also send `urd[...]`, which Laravel drops (C9).
- **Output.**
  - show/edit endpoints return per-locale objects `ar{}`, `en{}`;
  - lists return the flattened current-locale `name`/`title`;
  - per-locale images are keyed `{ar,en}` (10 rule 27, 05§6.2).
- **Request locale.** The raw `Accept-Language` value is used:
  - exactly `ar` or a missing header → Arabic;
  - anything else → English;
  - a multi-value header → 500 on some routes (06§2.3, 04 item 3).
- **Messages.**
  - `resources/lang/{ar,en}`. A key missing in `en` returns the key string; a key missing in `ar` falls back to `en`.
  - Exception-handler messages are **hard-coded Arabic** whatever the locale.
  - The validation `message` is the English literal "The given data was invalid." (06§3, §7).
- **Push language.** Taken from `users.locale`, default `en` (06§4.2).

---

## 6. Integrations and external services

| Service | Used by | How | Status / contract impact | Evidence |
|---|---|---|---|---|
| **Firebase Cloud Messaging** (HTTP v1, project `ewanapp-119ff`) | Laravel → devices | cURL from `helpers.php`. OAuth JWT signed per send from env `FIREBASE_CREDENTIALS`. One call per token. SSL verification off. | Live. Push carries title and body only. Android sound `res_audio.mp3`, channel `home_food`; iOS `notification_sound.mp3`. | 06§4.2, 10§6.2 |
| **OurSMS** (`api.oursms.com/api-a/msgs`) | Laravel | Guzzle form POST: `token`, `src=Ewan-Q`, `dests=966…` | Live only when `use_sms_service=enable`; otherwise OTP is 1111. hisms and gateway.sa in `SMSService` are unused. | 06§4.4 |
| **Tap Payments** (goSell SDK, merchant `52149141`, SAR) | Flutter | Card captured on device. `source_id` posted to `is_payment` / `charge`. | **No server-side verification and no webhook.** Secret keys are hard-coded in the app. | 09§4.3, 10§6.2 |
| **Firebase RTDB** `aywan-alqasim-default-rtdb …/base_url_client.json` | Flutter `main` builds | Base URL of the API at runtime | **Cut-over lever** for installed `main` builds (C2) | 10§0.3e |
| **Firebase RTDB** `ewanapp-119ff-default-rtdb …/payment_mode.json` | Flutter | `sandbox` / `none` / production Tap mode | Payment kill-switch; must stay reachable | 09§3.9 |
| **Google Maps** (JS SDK, Places, geocode REST; native SDK) | Vue Admin, Vue Provider, Flutter | Client-side only; keys hard-coded | No server role. Distance is computed server-side with haversine. | 10§6.2, 06§5 |
| **Wathq** (`api.wathq.sa`) | Vue Provider admin-copy `wholesalers/show` | **Relative URL bug**: the call lands on `{host}/api/provider/api.wathq.sa/…` with a foreign `apiKey` | .NET must answer **404, never 401** (a 401 logs the user out). CORS must allow the `apiKey` header. | 10 PN-2, 08§4 |
| **socket.io** (tickets) | Vue Admin and Vue Provider | `io(undefined)` connects to the SPA origin | **Dead.** No server, no ticket backend. | 10§0.3d |
| `/api/general/attachments`, `multi-attachments` | Vue (template upload step) | Same host + `/api/general` | **404 today; no service exists.** Working product forms upload inside the entity request instead. | 10§0.3a |
| Laravel broadcasting / Echo / Pusher | — | `ma7ta_*` channels | Dead | 06§5 |
| AWS S3 | Laravel (optional disk) | `FILESYSTEM_DRIVER=s3` if configured | Production value unknown (§9) | 06§6 |
| Image hosting | All clients | Uploads at `{APP_URL}/storage/images/{folder}/{hashName}`; placeholders at `{request host}/dashboardAssets/...` | .NET must serve `/storage/*` and `/dashboardAssets/*` on the same hosts | 06§6, 10 rule 31 |

**API hosts (10§6.1)**

| Frontend | Host |
|---|---|
| Flutter `release` (committed) | `https://ewan-stg-0fe5245bfb95.herokuapp.com/api` (hard-coded) |
| Flutter `main` | Firebase RTDB value |
| Flutter, alternative dead path | `https://ewan-backend-3zlrn.ondigitalocean.app/api` |
| Vue Admin / Vue Provider | Build-time `.env`: the same herokuapp host on `release`; historically `aywan.alqasim.phpv8.aait-d.com/public` |
| Vue dev servers | `:3032` (Admin), `:3030` (Provider) |

**Deployment hints.**
- Laravel: Heroku `Procfile` (`heroku-php-apache2`), a cPanel `.htaccess` (`ea-php82`) and an IIS `web.config` all exist. The real production host has not been confirmed (06§8).
- Vue: deployed on Vercel from `release`.

---

## 7. Live vs dead inventory

### 7.1 Backend routes (10§0.2, §1, §5)
| Bucket | Count | Action for .NET |
|---|---|---|
| Used by live frontend code | 257 | Byte- and shape-compatible port (10§7 rules 1–37) |
| Used only by older Flutter `main` builds (`GET client/products/{id}`) | 1 | Keep |
| Dead-code only (`permission_not_paginated`, `DELETE products/images/{image}`, `DELETE rates/{rate}`, `users`, `DELETE withdrawals/{id}`) | 5 | Port (cheap) |
| Unused (client 9, v2 client 2, dashboard 27, v2 dashboard 9, provider 39, v2 provider 1) | 87 | Port all. The provider set looks like a former provider mobile-app surface (§9 Q5). |
| Web / Blade (`/`, `activate`, `password/*`, `dashboard/login`, `setPassword`, `logout`, `broadcasting/auth`, `test`) | 12 | Not API. All broken or dead, except `GET /test` → `"true"`, which may be an uptime probe (11§2.1). |

### 7.2 Routes that 500 today (10§5.2, 03§4.19/4.22, 04 item 44, 02§5)
| Route | Cause |
|---|---|
| `POST dashboard/withdrawals` (live admin wallet form); `PUT`/`PATCH`/`DELETE dashboard/withdrawals/{id}` | Controller methods missing |
| `POST provider/change_status/{id}` with `provider_cancel` | `update()` called on an int |
| Provider `POST orders`, `PUT`/`PATCH orders/{id}`, `DELETE orders/{id}`, and two return-order routes (E38, E40, E41, E45, E46) | Missing methods |
| `GET client/carts` with no cart row (first guest view; after deleting the last item; after `DELETE carts`) | Code reads `$cart->id` before the null check (10 F-8) |
| `POST client/return_orders` without `items`; `POST client/orders` with a non-shipping city under `shipping_on=city`; `carts/reorder` without a token | Various code bugs |
| Provider `category/{id}/products` when the root has both colour and size; `own_products` sorted by `most_popular`/`least_popular`; `search` without `provider_categories` | Various code bugs |
| Dashboard: `category/{id}/get_root` with an unknown id; `get_categories_features` without ids; v2 slider `type=provider`; v1 product destroy (undefined class `\B`); and more | 04 item 44 |
| Any request with a complex `Accept-Language` header (provider routes, some dashboard routes) | 03§3.5 |
| Non-JSON unauthenticated request (redirects to the missing route `login`) | 06§1.5 |
| Exceptions inside `dd()` catch blocks: client `verify`, provider second step, provider own-product update | Return a 500 HTML dump |

### 7.3 Frontend calls with no backend (404 today)
- **Flutter.**
  - Live: `GET v2/client/products/{id}` (**product details broken on `release` builds**) and `POST contributor/fcm_update` (fails silently).
  - Dead: `social-login`, `flash_sale*`, `remind_me`, the Paymob and old cart paths.
  - 10§2.1, 11§5.2.
- **Vue Admin (≈60 templates; 10§2.2, 11§5.1)**

| Kind | Calls |
|---|---|
| Broken actions on working screens | `DELETE delete_return_order/{id}`, `GET all_transations`, `POST charge` (no id), `POST withdrawals` (500), `providers/{id}/toggle-active-user`, `DELETE providers/{id}`, **`change-provider-status/{id}`**, **`change-user-status/{id}`**, `admins/{id}/toggle-active-user` |
| Whole modules with no backend | Provider self-registration on the admin prefix; `/profile/provider`; website CMS (hero, about, governance, blogs, events, services, UN goals, members, structure); brands, facility types, banks, shipping companies, story themes, review questions, zones; deals; stories; contacts; tickets; ticket types; join requests; reports; `/api/general/*` uploads |

- **Vue Provider (≈75 templates; 10§2.3)**
  - Reachable but broken: Deals (opened from notification links); the Wathq relative URL; `G:facility-types`; `products/{id}/update-status`.
  - About 40 URL-only admin-copy screens (admins, roles, users, providers/wholesalers, sliders, banks, brands, cancel_reasons, features, sizes, zones, stories, contacts, tickets, join requests, reports, settings, pages, cities, districts, countries CRUD).

### 7.4 Dead frontend modules (07§1.5, 08§1, 09§3.10)
| Frontend | Dead modules |
|---|---|
| Vue Admin (205 dead files) | `menu-setup/**` (62 files, restaurant POS); `store-setup/**` (37); `store/pos.ts`; `categories1`; `products/show*`; `stories/show`; `coupons/steps`; `events/sections`; every `Trashes.vue`; broken Show stubs; orders/returned-orders/rates `ChangeStatus` + `Items`; `OrderTable`; locales `ar1`/`en1`/`urd`; `Inputs.vue` |
| Vue Provider (181 dead files) | The same POS and template families (byte-identical to Admin per 08§5): `menu-setup`, `store-setup`, `sub-categories`, `categories1`, POS store and utilities, reports and customers components |
| Flutter | Flavors; PayTabs; Paymob; social login; dynamic links; crashlytics; flash sale; installment payment (static form); `lib/testing/*`; the counter test |
| Laravel | `routes/api.php` (fully commented); `routes/dashboard/web.php`; Blade dashboard; `Api/User/*`; `Api/Help/*` (except `RejectReasonResource`); 41 FormRequests; 27 Resources; mail notifications; `SMSService`; `SendFCMNotification`; `ma7ta_*` channels; `AjaxController`; `LogAction*` (11§2, 06§10.23) |

---

## 8. Consolidated defect and risk register

Columns:
- **Sev**: C = Critical, H = High, M = Medium, L = Low.
- **Fix w/o FE change?**
  - **Y**: a backend-only fix that no frontend can observe, or one that only removes abuse paths.
  - **N**: needs a frontend or client change, or key rotation plus a new build.
  - **D**: needs a decision, because the fix changes behaviour the frontends can observe (10 rule 36 says reproduce by default).

### 8.1 Security
| ID | Sev | Area | Defect | Evidence | Fix w/o FE change? |
|---|---|---|---|---|---|
| R-01 | C | AuthZ | No server-side authorization on `/api/dashboard/*` and `/api/v2/dashboard/*`. Any valid JWT, including a client's, gets admin powers (probe: a client token got 200 on `statistics`). RBAC is client-side only and is itself disabled. | 06§1.4, 04§0/§3.3.2, 07§2.5, 10 rule 25 | Y (add a `user_type ∈ admin, superadmin` check; the SPA only uses admin tokens). Per-permission enforcement: D (needs production RBAC data). |
| R-02 | C | AuthZ | No provider type check on `/api/provider/*` (`ProviderMiddleware` is unregistered). Provider login accepts any `user_type`. | 03§1, 06§1.3–1.4 | Y |
| R-03 | H | AuthZ | `client_middleware` is never applied, so provider and admin tokens can call client routes. | 02§1, §5.29 | Y |
| R-04 | C | Payments | **Trusted payment.** `client/orders/{id}/is_payment` and `client/charge` accept the client-supplied Tap `source_id` without verifying it; `provider/charge` accepts a hand-typed `transaction_id`. Wallet credit from nothing, then `withdrawals`. | 02§4.5/4.7, 03 E49, 06§5, 09§4.3, 10 rule 37 | D (verify with Tap server-side using the same request shape; needs Tap credentials and agreement on how to handle failures) |
| R-05 | C | Orders / wallet IDOR | Provider `change_status`: `preparing`, `in_the_way`, `delivered` and `finished` do not check ownership or current state of the target order. Any provider can finish any order, **repeatedly**, getting a wallet credit each time. | 03§4.20, **[SRC]** `Provider/Order/OrderController.php:118-153` | Y |
| R-06 | C | Wallet | Client cancel of a `pending` **card** order refunds `total_price` to the wallet even when it was never paid. Free credit that can then be withdrawn. | 02§5.19, **[SRC]** `Client/Order/OrderController.php:248` | Y |
| R-07 | H | Auth | JWT `ttl=null`: tokens never expire, there is no refresh, and the blacklist lives in the file cache. `?token=` and body `token` are also accepted. | 06§1.2, 10 rule 23 | D (adding `exp` would force re-login; Flutter has no refresh flow) |
| R-08 | H | Auth | Fixed OTP `1111` when SMS is disabled. OTP and reset codes are leaked in `dev_message` and `data.code`. `add_phone`, provider `resend_code` and `forgot_password` always use 1111. | 06§1.3, 02§4.1, 03§1 | D (apps may rely on it in non-SMS mode; check the production `use_sms_service`) |
| R-09 | M | Auth | `check_code` returns 200 for a wrong code. `reset_password` with a wrong code returns success but changes nothing. | 02§5.4, 03 E07/E08 | D |
| R-10 | H | Auth | Login is not scoped by `phone_code` or `user_type`; the first user with that phone or email wins. Login sets `locale` to NULL when it isn't sent. | 02§5.21, 03 E05 | Y |
| R-11 | H | Catalogue IDOR | Provider endpoints without ownership checks: `products/{id}` GET, `products/images/{id}` DELETE, v1 `own_products` show/update/delete, v2 `own_products` GET/PUT/DELETE. Keyword ORs leak other providers' products. `provider_clients` leaks without a token. | 03§4.27 | Y |
| R-12 | H | Cart IDOR | `DELETE client/carts/{item_id}` is not scoped to the caller's cart, and it deletes the whole cart when the cart has one item. | 02§5.32 | Y |
| R-13 | M | Dashboard IDOR | `delete_provider_category` deletes the matching row of **any** provider. Notification show/read/destroy are not scoped to the caller. | 04 item 33 | Y |
| R-14 | M | Ratings | `POST client/rates` has no ownership, delivery or duplicate check, so ratings can be faked. | 02§4.4 | Y |
| R-85 | H | Secrets | Committed or hard-coded secrets: Flutter `android/key.properties` + `upload-keystore.jks` (release signing); Tap **live** secret keys in the Flutter app; Google Maps keys (Vue ×2, Flutter); Wathq `apiKey` (Vue Provider); Firebase API keys; the OurSMS token default hard-coded in `helpers.php`. | 11§3/§5.5, 09§8, 08§4, 06§4.4 | N (rotate the keys; client rebuilds needed for the client-held keys; the OurSMS default can be removed server-side) |
| R-86 | H | Transport | Flutter disables TLS certificate validation globally (`badCertificateCallback => true`). | 09§1.3, §8 | N |
| R-87 | M | Config | Firebase RTDB JSON files control the API base URL and the payment mode. Their write rules must be locked down. | 09§8, 10§6.1 | Y (ops) |
| R-88 | M | Errors | `APP_DEBUG=true` locally (stack traces in 500s), and `dd()` in catch blocks dumps HTML. | 06§3, 03§4.39, 02§4.1 | Y (production value: §9 Q3) |
| R-89 | M | AuthZ | Admin `managers` store and update mint and return a JWT for the created or updated admin. | 04§2.13 | D |
| R-90 | M | HTTP semantics | GETs that change state: `managers/{id}/active`, `clear_search_history` (without a token it wipes **all** NULL-token history), notifications marked read on GET (provider: all of them), search inserts history, `client/profile` mints a token. | 10 rule 33, 02§5.31, 03§4.37 | D (keep GET; the null-token wipe is Y) |
| R-91 | L | CORS | CORS allows `*` for every origin, method and header. | 06§2.4, 10 rule 4 | Y (restrict to the known SPA origins) |
| R-92 | M | Client storage | Vue tokens are in `localStorage`. `apiV1`/`apiV2` keep a stale token after re-login. Registration tokens are stored separately. | 07§2.1, 08§4.3, 10§0.4 | N |
| R-93 | L | Identity | Guest identity is a spoofable device id (`guest_token`). | 09§8 | D |
| R-94 | L | SMS | SMS always gets the `966` prefix, even for Egyptian numbers. | 06§4.4 | Y |

### 8.2 Business logic, money and orders
| ID | Sev | Area | Defect | Evidence | Fix w/o FE change? |
|---|---|---|---|---|---|
| R-15 | C | Checkout | Multi-provider checkout: only the **latest** order is wallet-debited, marked paid, notified and returned. Other stores' orders stay unpaid on wallet checkout. The `is_open` and arrears checks look only at `cart.provider`. | 02§4.7/§5.18, **[SRC]** `Client/Order/OrderController.php:119-147` | D (fixing changes ledger behaviour; the response shape stays the same) |
| R-16 | H | Coupons | The whole-cart coupon discount is applied to **each** split order, and `num_of_used` is incremented per order. | 02§5.18, **[SRC]** `OrderOperation.php:335-352` | D |
| R-17 | H | Commission | `order_prices.app_percentage` is stored as 0 when the setting is missing (`false ?? 15`), while `app_price` uses 1 %. Defaults differ between code paths (VAT 1 %). | C7, 02§5.18, 06§10.20 | D |
| R-18 | M | Shipping | City shipping is `× providers × 75 %`. The displayed cart shipping does not match the `total_price` used. A non-shipping city under `shipping_on=city` → 500 (undefined `$distance`). | 02§5.17–18, 06§5 | D |
| R-19 | M | Stock | Stock is decremented with no lock and no re-check at order time, and on the **first** `product_details` row of the product rather than the ordered SKU. Restock on cancel covers only provider SKUs. | 05§6.1-10, **[SRC]** `OrderOperation.php:305-315`, 02§5.19 | Y |
| R-20 | M | Wallet | The wallet-balance check at checkout ignores shipping. A missing wallet → 500. | 02§4.7 | Y |
| R-21 | M | Cart | `GET carts` with no cart row → 500, which hits every first-time guest. | 10 F-8, 02 gotcha 16 | D (strong SAFE-FIX candidate) |
| R-22 | M | Verification | v2 child creation and re-saving a rejected product duplicate the images, because the observer runs on every save. | 03§4.26 | Y |
| R-23 | H | Orders | `provider_cancel` always returns 500. Its reason rule also misses because of a trailing space in `'provider_cancel '`. | 03§4.19, 10 P-10, **[SRC]** `:309-311` | D (SAFE-FIX) |
| R-24 | M | Orders | `order_status_times` is never updated after `pending` (the `status_times` key is silently dropped), so the timeline is wrong. | 05§3.2, 03 E42 | D |
| R-25 | M | Orders | Provider transitions do not enforce state order. `delivered` can be skipped, and states can be repeated (see R-05). | **[SRC]** | Y (as part of fixing R-05) |
| R-26 | M | Returns | Return items are created in an observer with no quantity validation. A request without `items` → 500. | 05§3.6, 02§5.33 | Y |
| R-27 | M | Orders | `order_coupons.order_price_id` is always NULL: the code writes `order_price_detail_id`, which is silently dropped. | 02§2.10, **[SRC]** `OrderOperation.php:347` | Y |
| R-28 | H | Returns | **No live UI processes returns.** The provider `change_return_status` and `return_orders` have no consumer; admin is read-only; the admin delete returns 404. Return requests pile up. | 10§1 #264/#320–321, 10 AN-1 | D (product decision: which portal gets the return workflow) |
| R-29 | H | Returns | The refund on an order with a coupon is `returned_price × coupon_percentage / 100`, so the client is refunded only the coupon percentage. | **[SRC]** `Provider/Order/ReturnOrderController.php:73-75`, 03 E43 | D |
| R-30 | M | Returns | Return acceptance is not in a DB transaction. The reject reason is discarded. | 03 E43 | Y |
| R-31 | H | Withdrawals | A withdrawal request does not hold or deduct the balance; the admin re-checks only on accept. `currency` is hard-coded `'EGP'`. The user is not notified of the decision. | 02§4.5, 03 E50, 04§2.22 | D |
| R-32 | M | Wallet | Every wallet update is a non-atomic read-modify-write (`increment` mixed with computed `balance_after`, `update(balance - x)`), with no row locks, so concurrent requests can corrupt balances. | 04 item 47, **[SRC]** controllers | Y |
| R-33 | M | Wallet | A cash `finished` order can push the provider negative (arrears). `is_pay_his_arrears` is computed from the **viewer's** wallet, not the provider's. | 03 E42, 03§2.A, 10 F-4 | D |
| R-34 | M | Orders | The admin cannot change order status (no endpoint, and the UI is dead). Dead admin order/rate buttons would hit `change_status/{id}` and change a **withdrawal** with that id. | 07§3, 10 AN-13 | D |
| R-35 | M | Orders | Provider `GET orders` and client `GET orders` paginate (15) but emit no `links`/`meta`, so only the newest 15 are visible. Flutter reads the `linkss` typo. | 10 P-4, F-2 | D (BROKEN-KEEP) |
| R-36 | L | Auth | Register sends no SMS. `resend_code`/`edit_number` store a different code from the one sent. | 02§5.23 | D |
| R-37 | M | Pricing | `price_after` (detail) = `price − offer_price`, which differs from the provider-side `price_after` (the offer price). `percentage` divides by zero when the price is 0. | 05§3.3, 03§4.29 | D (the division-by-zero fix is Y) |
| R-38 | L | RBAC | Roles can never be deleted (always 422 with "success"). | 04 item 35, 10 A-5 | D |
| R-39 | M | Coupons | Coupon list compares `max_used_num > 'num_of_used'` against a string literal. A NULL max counts as exhausted. The admin forces `apply_coupon_on=all`. | 02§5.27, 04 item 28 | D |
| R-40 | M | Wallet | Duplicate `wallets` rows are created by provider step 2, login and charge; `user->wallet` picks the first. | 03§4.38 | Y (after dedupe) |
| R-41 | M | Catalogue | Unverified or inactive products leak through search (ungrouped OR), home and v1 product details. | 02§5.25 | D |
| R-42 | M | Catalogue | Filtered product lists lose their filters on page 2+ (the `links.next` URL carries only `?page`). The filter endpoint's `features` are always null. Price sorts use NULL `price_after`. | 10 F-17, 02§5.25–26 | D |
| R-43 | M | Notifications | The provider notifications list (polled on every route change) **marks all as read** and returns no `unread_count`, so the badge is always empty. | 10 P-5 | D |
| R-44 | M | Ratings | Review `images` is an object keyed `"1","2",…`, so the Flutter reviews screen fails whenever any review has images. | 10 F-3, 05§3.3 | D (SAFE-FIX: emit an array) |
| R-45 | L | Notifications | FCM sends only title and body (the `data` keys built by the code are dropped); Huawei devices are never pushed; FCM is synchronous with OAuth per send and SSL verification off. | 06§4.2 | D (payload); Y (performance, TLS) |
| R-46 | H | Catalogue | Flutter `release` builds call `GET v2/client/products/{id}`, which returns 404, so **product details never load** on those builds. | 10 FN-1, C3 | Y (add a purely additive route) |
| R-47 | M | Products | Provider image deletion silently does nothing: `deleted_image_ids` is ignored, and the frontend parses ids from file names. | 10 P-9 | D |
| R-48 | M | Catalogue | Provider `category/{id}/products` (colour + size root), the `most_popular`/`least_popular` sorts, and `search` without provider_categories all return 500. | 03§4.28 | Y |
| R-49 | M | Products | Admin v1 product create skips `provider_products` and leaves the product `pending`. `PATCH details` increments the quantity instead of setting it. v1 detail media without `option` is never shown. | 04 items 27/30 | D |
| R-50 | M | Locations | Country update rewrites `phone_code` for **all** users and providers that had the old code (a typo makes the guard always true). | 04 item 26 | Y |
| R-51 | M | Profile | Client and provider profile updates wipe `lat`/`lng`/`location_description`/`country_id` when they are not resent. | 04 item 23, 02§4.3 | D |
| R-52 | M | Statistics | "Daily" earnings are always null (`created_at = NOW()`); the tile `id` is `rand()`. | 04 item 18 | Y |
| R-53 | L | Settings | Settings store returns only the keys that existed before the call. `setting()` runs `Schema::hasTable` on every call. | 04 item 29, 06§8 | Y |
| R-54 | H | Providers | **No working provider approval.** `change-provider-status` and `change-user-status` return 404, and `is_admin_active_user=0` is never enforced, so self-registered stores go live without review. | 10 AN-7/8, C12 | D (product decision; implementing the missing endpoint is additive) |
| R-55 | M | Contacts | Contact-us messages are stored but no admin endpoint reads them (the admin screen returns 404). | 10§2.2 note | D (additive) |
| R-56 | M | Admin wallet | Admin `/wallet/transactions` (`all_transations`) and `charge` (no id) return 404; `POST withdrawals` returns 500. | 10 AN-2/3/4 | D |
| R-57 | H | Scope | About 168 of 309 admin and about 193 of 218 provider live method+path combinations have **no backend**. Whole template modules: website CMS, brands, deals, stories, tickets, zones, banks, and so on. | 11§5.1, 10§2.2–2.3 | D (new-build backlog vs out of scope) |
| R-58 | M | Uploads | `/api/general/attachments` and `multi-attachments` do not exist. They block any template form that uploads first. The live product forms are unaffected. | 10§0.3a, 11§5.1 | D |
| R-59 | M | Notifications | Flutter `contributor/fcm_update` returns 404, so refreshed FCM tokens are only stored on the next login/verify/logout and pushes are missed. | 10 FN-2, 11§5.2 | Y (additive) |
| R-60 | L | Auth | Admin login: the success toast is empty (the key is `messages`), and a wrong password returns 403, which routes to the "Access denied" page. Provider bad login returns 402, which routes to "Too many requests". | 10 A-1/A-2, P-1 | N (BROKEN-KEEP) |
| R-61 | L | Wallet | `GET dashboard/transactions/{user}` drops pagination metadata, so only the first page is shown. | 04 item 17, 10 A-7 | D |
| R-62 | M | Errors | Every non-404/403 `HttpException` (405, **429 throttle**, 413) becomes **403** "الصفحة غير موجودة". Vue routes 403 to "Access denied". | 06§3, 10 rule 3 | D (frontend navigation depends on it) |
| R-63 | L | i18n | Hard-coded Arabic error messages; missing keys returned as raw key strings; English validation messages with Arabic attribute names; a leading space in `ar/auth.php` can prefix response bodies. | 06§7, 04 items 11–12 | D (byte parity) / Y (the stray space) |
| R-64 | M | Errors | A complex `Accept-Language` header → 500 on provider and some dashboard routes. | 03§3.5, 04 item 3 | Y |
| R-65 | M | RBAC | `User::hasPermissions` checks the dropped `permissions.route_name`, so the server RBAC model is broken. Planned S-ACCT needs real enforcement. | 05§3.1, 06§9.3 | Y (design new enforcement) |
| R-66 | L | Web | All web/Blade routes are broken (missing views, unimported `User`, login redirects to an HTML 404). | 11§2.1, §5.3 | Y (drop; check `/test` monitors and email links first) |
| R-67 | L | Delete account | Client and provider delete-account is a hard delete with FK cascades, including the provider's products. Avatar files are not removed (`UserObserver::delete` should be `deleted`). | 05§6.1-9, 03§4.35, 04 item 40 | D |

### 8.3 Data and schema
| ID | Sev | Area | Defect | Evidence | Fix w/o FE change? |
|---|---|---|---|---|---|
| R-68 | H | Money types | Money is stored as `double`, `double(8,2)` or `float` everywhere. `double(8,2)` caps at 999,999.99. `withdrawals.amount` is a **varchar**. Stock is a double. | 05§6.1-2, 04§2.0 | Y (use `decimal`; JSON must still print whole numbers without `.0`, 10 rule 13) |
| R-69 | H | Charset | `utf8` (utf8mb3) + `strict=false`: emoji cannot be stored, strings are silently truncated, zero dates and `''` enum values are accepted, loose GROUP BY. Some queries depend on non-strict mode. | 05§6.1-1, 06§8, 02§5.26 | Y (utf8mb4 + ETL clean-up; queries must be rewritten for strict mode) |
| R-70 | H | Integrity | Unique constraints the code assumes are missing: users.email, users.phone, products.code, coupons.code, settings.key, wallets.user_id, profiles.user_id, providers.user_id, provider_products(provider, product), category_provider, category_sizes, permission_role, favourites, feature translations. | 05§6.1-3 | Y (after profiling duplicates in production) |
| R-71 | M | Integrity | Dangerous cascades: deleting a city or country deletes addresses; deleting an admin deletes ledger rows (`wallet_transactions.added_by`, `withdrawals.admin_id`); deleting a category cascades to sub-categories and links. | 05§6.1-9 | Y |
| R-72 | M | Integrity | About 27 tables have `deleted_at`, but only Product, ProductDetail, ProductMedia and Role really soft-delete. | 05§6.1-4 | Y |
| R-73 | M | Data | No seeders for countries, cities, roles, permissions, settings, rate titles or reject reasons. That reference data exists **only in production**. | 05§5, 04§3.3.2 | — (needs a production export, §9 Q1–Q2) |
| R-74 | M | Model | Provider identity split: `provider_categories.provider_id` references `providers.id`, while every other `provider_id` references `users.id`. `Provider::products()` is wrong. | 05§6.1-5 | Y |
| R-75 | M | Schema | `product_translations.desc` is `varchar(255)`, so long descriptions are silently truncated. | 05§6.1-15 | Y |
| R-76 | L | Schema | Indexes missing on `orders.match_order_code`, `status`, `(user_id, status)`, `provider_products.product_id`, `searches.user_id`; a redundant index on `products.parent_id`. | 05§6.1-14 | Y |
| R-77 | L | Model | Polymorphic FQCN strings (`app_media`, `notifications`) with no FKs; orphan rows are likely. | 05§6.1-8 | Y (keep the strings, clean orphans in ETL) |
| R-78 | L | Model | Broken relations and accessors: `CartProduct::total_price`, `Category::providers` keys, `Country::users`, `CategoryProduct::providerProduct`, `walletTransaction::order`, `Contact::replies`, `ProductObserver` size-guide path. | 05§6.1-13 | Y |

### 8.4 Client-side defects that constrain the backend
| ID | Sev | Area | Defect | Evidence | Fix w/o FE change? |
|---|---|---|---|---|---|
| R-79 | H | Vue Provider orders | Reject and cancel are **never sent** (`btnCancelLoading` is undeclared); pagination meta is never applied; cancel from `preparing` would send `status="undefined"`. Stores cannot reject from the UI. | 08§4.6 (OR-02/04) | N |
| R-80 | M | Flutter | `linkss` typo (orders and notifications paginate one page only); email login sends no `email`; home crashes with exactly 2 sliders; `providers/{id}` is called with either the provider id or the user id. | 09§7 | N (the backend must keep shapes the app tolerates) |
| R-81 | L | Flutter | The reorder button checks `provider_rejected`; the backend stores `provider_reject`. | C10 | N |
| R-82 | M | Vue (both) | The interceptor reads `error.response.status` without a null check, so a network or CORS error throws. The 402/403 pages are swapped. Many GETs have no `.catch`, leaving the skeleton spinning forever. | 07§4.17–18, 08§4.8–9, §4.24 | N |
| R-83 | L | Flutter build | Version numbers differ (Android 1.0.5 (8), iOS 1.0.4, pubspec 1.0.0+1). iOS deployment target 12.0 in the project vs 15.5 in the Podfile. `ios/build/**` is committed. | 11§3 | N |
| R-84 | M | Vue Admin | `toast`, `fetchData`, `failmodal` and `dataFilterd` are undefined in several screens; `splice(undefined,1)` removes the wrong row; success toasts are shown on verify/reject errors. | 07§4.8, §4.16 | N |


> **Numbering.** IDs are unique. R-85…R-94 are security items and are listed in §8.1, next to R-01…R-14.

### 8.5 Severity totals (94 items, counted mechanically from the tables above)
| Severity | Count | IDs |
|---|---|---|
| **Critical** | **6** | R-01, R-02, R-04, R-05, R-06, R-15 |
| **High** | **21** | R-03, R-07, R-08, R-10, R-11, R-12, R-16, R-17, R-23, R-28, R-29, R-31, R-46, R-54, R-57, R-68, R-69, R-70, R-79, R-85, R-86 |
| **Medium** | **50** | R-09, R-13, R-14, R-18–R-22, R-24–R-27, R-30, R-32–R-35, R-37, R-39–R-44, R-47–R-52, R-55, R-56, R-58, R-59, R-62, R-64, R-65, R-71–R-75, R-80, R-82, R-84, R-87–R-90, R-92 |
| **Low** | **17** | R-36, R-38, R-45, R-53, R-60, R-61, R-63, R-66, R-67, R-76, R-77, R-78, R-81, R-83, R-91, R-93, R-94 |

**Recommended triage**
- The 6 Critical items, together with R-03, R-10, R-11 and R-12 (authorization and IDOR), can all be fixed **in the backend without any frontend change**. That holds except R-04, which needs Tap server-side verification (a decision), and R-15, where fixing the checkout ledger changes behaviour (a decision). Close all of them **at cut-over**. Do not port them as they are.
- The default for everything marked **D** is to reproduce current behaviour (10 rule 36) until the product owner signs off on a change.

---

## 9. Open questions that need stakeholder or production input

| # | Question | Why it matters | Source |
|---|---|---|---|
| Q1 | A **production schema export** (`SHOW CREATE TABLE` for all 79 tables, the `migrations` table, `explicit_defaults_for_timestamp`, per-column charset), plus a duplicate and orphan profile. | Hotfixes may have been applied by hand. Planned unique keys need clean data. `orders.status_times` may exist in production. | 05§6.3, 03§5, 02§6 |
| Q2 | Export of **reference and RBAC data**: roles, permissions, labels and categories (`front_route_name`, `show_in_side_bar`), countries, cities, districts, reject reasons, rate titles. | There are no seeders, and the admin sidebar and lookups depend on this data. | 05§5, 04§3.3.2 |
| Q3 | Production **`.env` / settings**: `APP_URL`, `FILESYSTEM_DRIVER` (public vs s3), `APP_DEBUG`, `CACHE_DRIVER` (JWT blacklist), `FIREBASE_CREDENTIALS`, `SMS_*`; and DB settings `use_sms_service`, `shipping_on`, `app_percentage`, `vat_percentage`, `min_provider_wallet`, `max_charge`, `allowed_days_for_return`, `verification_type`. | These decide image URLs, the shape of 500 responses, OTP behaviour, and every pricing default (R-17). | 04§6, 06§8, 03§5 |
| Q4 | **Storage**: where uploaded files live (`storage/app/public` or S3), and whether `/storage` and `/dashboardAssets` are served from the API host. | 10 rule 31 requires the same absolute URLs and file names. | 06§6 |
| Q5 | Does a **provider mobile app** (or any other client) exist? 39 provider routes (`count_of_values`, `my_rates`, `search`, `is_allow_notification`, `delete_my_account`, return handling) have no consumer in scope. | Decides whether to port them as-is and whether returns get a UI. | 10§5.1, C11 |
| Q6 | Which **Flutter builds are installed** in the stores (`main` with the RTDB base URL vs `release` with herokuapp hard-coded and the v2 product-details 404), and who controls the RTDB and DNS for cut-over. | Cut-over strategy and the R-46 fix. | 10§0.3e, §6.1 |
| Q7 | **Production API host(s)** and hosting (Heroku, cPanel or DigitalOcean); uptime monitors on `GET /test`; e-mail templates linking to `activate/{code}` or `password/*`. | DNS and reverse-proxy cut-over; deciding which web routes can be dropped. | 06§8, 10§5.3, 11§5.3 |
| Q8 | **Scope of the ≈168 admin and ≈193 provider calls with no backend** (website CMS, brands, deals, stories, tickets, zones, banks, provider approval, contacts inbox, `/api/general` uploads). Build, defer or drop? | This is the largest scope driver of the rewrite. | 11§5.1, 10§2 |
| Q9 | **Fix or reproduce** decisions for every **D** item, above all: server-side authorization (R-01/02/03), Tap verification (R-04), JWT expiry (R-07), the OTP mode (R-08), the checkout ledger and coupon split (R-15/16), the commission default (R-17), withdrawal hold (R-31), return workflow ownership and the refund formula (R-28/29), and the known 500s (§7.2). | Behaviour the frontends can observe. | 10 rules 25/36/37 |
| Q10 | Does the **Vue `.env` change on `release`** count as a "frontend change" under the zero-change rule, or must the cut-over be done by DNS? | Deployment approach. | 10§6.1 |
| Q11 | Is the **pending 2026 roadmap** (S-CPN targeted coupons, S-COUR couriers, S-ACCT accountant/invoicing) built natively in .NET, or landed in Laravel first? None of it is implemented. | Schema and authorization design. | 06§9 |
| Q12 | Production values of the FLOAT `lat`/`lng` formatting, older notification `data` shapes, and Carbon `diffForHumans` Arabic forms. | Byte-level response parity. | 03§5, 02§6 |
| Q13 | Rotation of the leaked keys (Tap live secret, keystore, Maps, Wathq, OurSMS default token) and lockdown of the Firebase RTDB rules. | Security (R-85, R-87). | 09§8, 11§5.5 |

---

## 10. Glossary and document map

### 10.1 Glossary (Arabic and domain terms)
| Term | Meaning |
|---|---|
| إيوان / Ewan, "Ewan-Q", "ايوان القصيم" | Product name (Ewan, Al-Qassim region). SMS sender is `Ewan-Q`. The OTP SMS body is "كود التحقق لمشروع ايوان القصيم هو …" ("Verification code for the Ewan Al-Qassim project is …"). |
| مقدم الخدمة / Provider / Store / متجر | Seller account (`user_type=provider`). The Vue UI also calls it a wholesaler. |
| تاجر جملة / Wholesaler | Vue label for providers. "Retailer" = client in template vocabulary. |
| عميل / Client | Shopper (`user_type=client`) |
| المدير / Admin, Manager (`managers` endpoint) | Dashboard staff (`user_type=admin`) |
| محاسب / Accountant | Planned role (S-ACCT) |
| مندوب / Driver, Courier | Planned role (S-COUR); `user_type=driver` |
| `pending` — قيد الانتظار | Order placed, awaiting the store |
| `preparing` — جاري التجهيز | Store accepted (Vue label "accepted") |
| `exit_from_the_store` — خرج من المتجر | Left the store |
| `in_the_way` — في الطريق | Out for delivery |
| `delivered` — تم التوصيل | Delivered (sets `is_payment=paid`) |
| `finished` — مكتمل | Completed; settlement to the store wallet |
| `client_cancel` / `provider_reject` / `provider_cancel` | Cancelled by the client (from pending) / rejected by the store (from pending) / cancelled by the store (later; broken) |
| `not_paid` / `paid` | Payment state |
| `cash` / `card` / `wallet` | Payment method: cash on delivery / Tap card / in-app wallet |
| `charge` / `withdrawal` | Wallet credit / debit (ledger `type`) |
| مستحقات / Arrears (`is_pay_his_arrears`) | The provider's wallet is at or below `min_provider_wallet`; the store is blocked from receiving orders |
| `match_order_code` | 6-digit code that groups the per-store orders of one checkout |
| `app_percentage` / `app_price` | Platform commission rate / amount |
| `verified` / `pending` / `rejected` (product) | Product moderation state; a pending **child** = an edit awaiting approval |
| عرض وطلب / "Supply and demand" | Vue label for `order_type=order` (template) |
| `guest_token` | Device id that identifies a guest cart, favourites and search history |
| "الصفحة غير موجودة" | "Page not found": the 404 message, also used for 405/429 (returned as 403) |
| "لم يتم العثور علي بيانات" | "No data found": ModelNotFound 404 |
| "قم بتسجيل الدخول أولا" | "Log in first": 401 |
| "ليس لديك صلاحيات الدخول" | "You have no access rights": 403 |
| "تأكد من بياناتك" | "Check your details": admin bad-login 403 (`messages` key) |
| `ر.س` / SAR (key `api.messages.EGP`) | Currency label. The key name is a leftover from an Egyptian template. |
| `ma7ta` | Legacy ride-hailing template ("محطة", station); all dead |
| `linkss`, `all_transations`, `wallet_transations`, `is_shapping`, `create_at`, `applly_coupon_on`, `addtion_options`, `is_readed` | Typos that are **contract**; keep them byte-for-byte (10 rule 29) |

### 10.2 Document map
| Report | Content | Read it for |
|---|---|---|
| [01-senux-methodology.md](analysis/01-senux-methodology.md) | Analysis methodology | Background only |
| [02-api-client.md](analysis/02-api-client.md) | Client API, 80 routes: wire contract, flows, gotchas | Flutter-facing endpoints, checkout and pricing, auth/OTP |
| [03-api-provider.md](analysis/03-api-provider.md) | Provider API, 78 routes | Order transitions, returns, own products and v2 verification |
| [04-api-dashboard.md](analysis/04-api-dashboard.md) | Dashboard API, 192 routes | Admin CRUD, verification, wallet admin, statistics |
| [05-data-model.md](analysis/05-data-model.md) | 79-table schema, ER, enums, migration approach | EF Core model, ETL, constraints |
| [06-crosscutting-and-roadmap.md](analysis/06-crosscutting-and-roadmap.md) | Auth/JWT, middleware, exceptions, FCM, SMS, storage, translations, 2026 roadmap | Platform behaviour and pending features |
| [07-fe-vue-admin.md](analysis/07-fe-vue-admin.md) | Vue Admin consumer contract | What the admin SPA sends and reads |
| [08-fe-vue-provider.md](analysis/08-fe-vue-provider.md) | Vue Provider consumer contract | What the provider SPA sends and reads |
| [09-fe-flutter.md](analysis/09-fe-flutter.md) | Flutter consumer contract and tolerance matrix | Type and shape rules for the mobile app |
| [10-contract-reconciliation.md](analysis/10-contract-reconciliation.md) | **Authoritative** route matrix, FE-vs-BE mismatches, the 37 .NET contract rules | The build and test checklist; corrections in §0.4 |
| [11-coverage-audit.md](analysis/11-coverage-audit.md) | Coverage audit; the 168/193 missing-route finding; web routes; Flutter signing material | Scope of the missing backend; completeness |

**Suggested reading order.** Architects: this document → 10 → 06 → 05 → 02/03/04. Business analysts: this document → 09 → 07/08 → 10§2.

---

## Findings added during implementation

### S-002 (2026-12-04) — measured on a reconstructed schema with Laravel's own PDO settings
- **Emoji are truncated in production.** Laravel connects with charset `utf8` (3-byte) and every table is `utf8mb3`; with strict mode off, a 4-byte character ends the stored value (`ab😀cd` → `ab`). Any name, address, note or review containing an emoji is silently cut today. The .NET port reproduces this (parity); fixing it requires a charset migration (schema change, out of scope during the port — D3) → post-port decision.
- **No FLOAT columns.** Coordinates and money are `double` / `double(p,s)`; the earlier hedge about "FLOAT lat/lng printing" does not apply.
- **One keyless table**: `password_resets` (no primary key) — only the Laravel web password routes use it.
