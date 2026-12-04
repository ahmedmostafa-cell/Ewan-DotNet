# R-01 — New Database Design (for owner review)

**Status:** APPROVED by the owner 2026-12-04 (questions answered with the proposals) · **Date:** 2026-12-04 · **Plan:** revision 4 (approved).
**Source analysis:** `docs/dotnet-migration/analysis/05-data-model.md` (every table, its problems, and what the apps read).

## 1. The one rule: the apps do not notice

The two dashboards and the mobile app talk only to the **API**. They never see table names. So the database can be
redesigned freely as long as every API keeps its URL, its request fields and its response shape. The response builders
read the new tables and produce exactly the JSON the apps expect today (checked by the recorded Laravel responses).
The only intended API changes are permission checks (R-03) and the new features (Phase F), each with a frontend handoff.

## 2. Design principles

| Problem today (analysis §6.1) | New design |
|---|---|
| Money stored as floating point; one amount as text | `decimal(18,2)` for money, `decimal(5,2)` for percentages, `int` for quantities |
| utf8mb3, non-strict MySQL (silent truncation, zero dates) | MySQL 8, `utf8mb4`, strict mode |
| No unique constraints where the code assumes uniqueness | Unique indexes (emails, phones, codes, one wallet per user, one translation per locale, …) |
| Dangerous cascades (deleting an admin deletes ledger rows; deleting a city deletes addresses) | Financial and history rows are never cascade-deleted (`RESTRICT`); soft delete only where the business needs it |
| `deleted_at` on 27 tables but only 4 really soft-delete | Soft delete only on users, products, variants, categories |
| Duplicate tables and keys (two provider↔category tables; provider ids repeated on several tables) | One table per fact; derived values computed, not stored |
| "Polymorphic" media table for 12 owners with class-name strings | A file column on the owner for single images; dedicated tables for galleries |
| Pending product edits stored as hidden child products | A `product_change_requests` table holding the proposed changes |
| Order totals, coupon and status history spread over 1:1 side tables and JSON text | Totals and coupon on the order row; status history as its own table |
| Roles/permissions modelled but never enforced; permission check reads a dropped column | Clean role → permission model enforced by the API (R-03) |
| Everything keyed by Laravel model class names | Short, stable codes |

## 3. Tables (new)

Bilingual content keeps a `<table>_translations` table (`<parent>_id`, `locale` ∈ ar/en, unique per parent+locale).
Every table has `id` (bigint), `created_at`, `updated_at`.

### 3.1 People and access
| Table | Purpose |
|---|---|
| `users` | Every account that logs in: `account_type` (client, provider, staff), name, email, phone + phone_code, password hash, locale, is_active, is_banned (+reason), verification codes, avatar file, notification opt-in, last_login_at, soft delete |
| `providers` | 1:1 extension of a provider user: store name, contact, country/city/district, location (lat/lng decimal), is_open, register step, health-certificate file |
| `roles`, `role_translations` | Roles (superadmin, admin, accountant, plus custom ones) |
| `permissions`, `permission_translations` | Permission codes (`countries.view`, `orders.assign_delivery`, …) |
| `permission_groups`, `permission_group_translations` | Sidebar grouping used by the admin dashboard (replaces labels + categories, two levels → one tree with `parent_id`) |
| `role_permissions` | Role ↔ permission |
| `user_roles` | Staff user ↔ role |
| `devices` | Push tokens (token, type ios/android/huawei), unique per token |
| `addresses` | Client addresses (decimal lat/lng) |
| `phone_change_requests` | Pending phone changes with OTP (was `update_phones`) |
| `searches` | Search history (user or guest) |

### 3.2 Geography
| `countries`, `cities`, `districts` (+ translations) | Same hierarchy; delivery-zone polygon `area`; cities keep `is_shipping` + `shipping_price` (decimal); image file column on countries |

### 3.3 Catalogue
| Table | Purpose |
|---|---|
| `categories` (+ translations) | Tree (`parent_id`), flags (provider can add, has color, has size), image file |
| `category_features`, `category_sizes` | Filters per category |
| `provider_categories` | Provider ↔ category (one table instead of two) |
| `colors`, `sizes`, `features`, `feature_values` (+ translations) | Variant options |
| `products` (+ translations) | A product: optional `owner_provider_id` (provider's own product) or admin catalogue product; verification status; active flag; soft delete |
| `product_variants` | A sellable combination (color, size, feature values): code, base price/offer price, admin stock (was `product_details`) |
| `product_images` | Product and variant images (+ size guide), ordered |
| `product_category` | Product ↔ category |
| `product_change_requests` | A provider's proposed edit, waiting for admin approval (replaces hidden child products) |
| `provider_listings` | A provider sells a product (was `provider_products`) |
| `provider_listing_variants` | The provider's price, offer, stock and limits for one variant — **this is what clients buy** (was `provider_product_details`; its id stays the id the apps send as `provider_product_detail_id`) |
| `ratings`, `rating_images` | A client's rating of a bought variant in an order (1–5, title, review, emoji) |
| `rate_titles` (+ translations) | Rating labels |

### 3.4 Cart, coupons, orders
| Table | Purpose |
|---|---|
| `carts` | One per user or per guest token (unique) |
| `cart_items` | Listing variant + quantity (unique per cart + variant) |
| `favourites` | User or guest ↔ listing variant (unique) |
| `coupons` | Code (unique), discount type/amount, max discount, usage limits, dates, active, free shipping |
| `coupon_targets` | What a coupon applies to: products, categories, **or specific users** (targeted coupons, F-08) |
| `coupon_redemptions` | Who used which coupon on which order (replaces `order_coupons` + the usage counter) |
| `checkouts` | One client checkout; groups the per-provider orders (replaces `match_order_code`) |
| `orders` | Per provider: client, provider, address snapshot, status, payment method/status, **all totals** (items, discount, shipping, VAT, app commission %, total), reject reason, delivery fields (below) |
| `order_items` | Listing variant, product snapshot (name, color, size), unit price, offer flag, quantity, line total |
| `order_status_history` | Each status change with time (the apps still get the same `order_status_times` JSON) |
| `reject_reasons` (+ translations) | Canned cancel/reject reasons |
| `returns`, `return_items` | Return requests and per-item decisions |

### 3.5 Delivery (F-01…F-03)
| Table / columns | Purpose |
|---|---|
| `delivery_agents` | Delivery men: name, phone, active (no login, no app) |
| `orders.delivery_agent_id`, `assigned_at` | Assignment |
| `orders.receipt_code` (unique), `receipt_confirmed_at`, `delivered_at` | Code printed on the sheet and in the QR; the client confirms; confirmation time = delivery time |

### 3.6 Money and accounting (F-04…F-07)
| Table | Purpose |
|---|---|
| `wallets`, `wallet_transactions` | Balance + ledger (type: charge, purchase, refund, payout, adjustment; balance before/after; never cascade-deleted) |
| `payments` | Every payment attempt for a checkout/order: method (wallet, cash, card, tabby, tamara), amount, status, gateway reference, raw gateway response |
| `vendor_ledger_entries` | Per provider: sale, commission, delivery fee, cash collected, refund, payout — the accountant's statement is a sum over these |
| `vendor_payouts` | Money paid to a provider (amount, method, reference, accountant who recorded it) |
| `withdrawals` | Client/provider withdrawal requests (decimal amount, bank data JSON, status, reviewing admin) |

### 3.7 Content, settings, system
| Table | Purpose |
|---|---|
| `content_blocks` (+ translations) | About / terms / privacy blocks (`type` column), ordered, per-language image (replaces three identical table pairs) |
| `sliders` (+ translations) | Home banners targeting a category or a provider |
| `settings` | Key (unique) → value, with type |
| `contacts` | Contact-us messages |
| `notifications` | User notifications: type code, data JSON (same shape the apps read), read_at |
| `audit_logs` | Who did what in the dashboard (replaces `loging_actions`) |

## 4. Old → new map (all 80 tables)

| Old | New |
|---|---|
| users, profiles | users (profile fields merged into the user row) |
| providers | providers |
| roles, role_translations | roles, role_translations |
| permissions, permission_translations | permissions, permission_translations |
| permission_labels, permission_label_translations, permission_categories, permission_category_translations | permission_groups, permission_group_translations |
| permission_role | role_permissions |
| (users.role_id) | user_roles |
| devices | devices |
| social_logins | **dropped** (social login is not live) |
| addresses | addresses |
| update_phones | phone_change_requests |
| searches | searches |
| countries, cities, districts (+ translations) | same |
| categories, category_translations | same |
| category_features, category_sizes | same |
| category_provider, provider_categories | provider_categories (one table) |
| colors, sizes, features, feature_values (+ translations) | same |
| products, product_translations | products, product_translations (child-product rows → product_change_requests) |
| product_details | product_variants |
| product_media | product_images |
| category_products | product_category |
| provider_products | provider_listings |
| provider_product_details | provider_listing_variants |
| provider_product_rates | ratings (+ rating_images) |
| rate_titles (+ translations) | same |
| carts, cart_products | carts, cart_items |
| favourite_products | favourites |
| coupons | coupons (+ coupon_targets) |
| order_coupons | coupon_redemptions |
| orders | orders (+ checkouts, delivery fields) |
| order_prices | **merged** into orders |
| order_items | order_items |
| (orders.order_status_times JSON) | order_status_history |
| reject_reasons (+ translations) | same |
| return_orders, return_order_items | returns, return_items |
| wallets, wallet_transactions | same (decimal, no cascades) |
| withdrawals | withdrawals |
| abouts, terms, privacies (+ translations) | content_blocks (+ translations) |
| sliders (+ translations) | same |
| settings | settings |
| contacts | contacts |
| notifications | notifications |
| loging_actions (+ translations) | audit_logs |
| app_media | **dropped**: single images become file columns on their owner; galleries go to product_images / rating_images |
| password_resets, jobs, failed_jobs, migrations | **dropped** (OTP flows; no Laravel queue; EF keeps its own migration history) |
| — | **new:** delivery_agents, checkouts, payments, vendor_ledger_entries, vendor_payouts, coupon_targets, coupon_redemptions, order_status_history, product_change_requests, user_roles |

## 5. What the apps keep seeing
- Same field names in every response, including the odd ones (`addtion_options`, `is_shapping`, `transactionId`, …): the response builders translate.
- Same status words (`pending`, `exit_from_the_store`, `not_paid`, …) and the same `order_status_times` JSON.
- Same image URLs (`…/storage/images/{folder}/{file}`) and placeholder images.
- Same ids the apps send back (category, product, listing variant, address, order, …) — they are the new tables' own ids.
- Translated fields resolve from the request language with no fallback, as today.

## 6. Owner decisions (2026-12-04)
1. **Accountant** sees vendor statements **and** records payouts to providers.
2. **Delivery cost** is only the shipping charged to the client; no per-order courier fee for now (can be added later).
3. **Cash on delivery** is collected by the delivery man; the print sheet shows the amount to collect and the accountant records the collected cash.

## 7. Revision after Codex review round 1 (2026-12-04)

Codex (read-only, gpt-6-astra high) returned CHANGES REQUIRED with 13 findings, all checked against the frontend code
and **all accepted**. These rules override §3–§4 where they differ.

### 7.1 Product identity and pending edits (finding 1, BLOCKER)
- Pending edits stay **rows of `products`** (`revision_of_product_id` → the original, `verification_status` pending /
  rejected), so the dashboards keep using one product id space for list, show, edit, delete, verify and reject.
  A revision row carries its own translations, variants and images (copied on edit, edited in place); approval copies
  them onto the original and deletes the revision (as today); rejection keeps it with `rejected_reason`,
  `reviewed_by`, `reviewed_at`. Customer queries exclude revision rows. `product_change_requests` is dropped.

### 7.2 Multi-provider checkout payment (finding 2, BLOCKER)
- Checkout still creates one order per provider under one `checkouts` row and the create-order response still returns
  one order (the app's unchanged contract). For **card / Tabby / Tamara** the response's top-level `total_price` is the
  **checkout total payable** (Laravel's bug charged only one provider's order); `price_details` stay that order's own.
- `client/orders/{id}/is_payment` resolves the order's checkout; the gateway's **captured amount** is verified and
  allocated (`payment_allocations`) to the checkout's unpaid orders oldest-first; an order becomes `paid` only when fully
  allocated. A later retry for one order pays only that order's outstanding amount. Visible effect: the confirmation
  screen shows the checkout total — recorded as a reviewed bug-fix delta.

### 7.3 Media (finding 3)
- New `return_images` (return id, file, sort). Sliders and content blocks keep per-language images on their
  translation rows (`<table>_translations.image`), projected as `images.ar/en`. Complete owner map from `app_media`:
  user avatar + health certificate → `users`/`providers` file columns; country/category/color/coupon/provider image →
  owner file column; about/term/privacy/slider ar+en → translation `image`; product images → `product_images`; rating
  images → `rating_images`; return images → `return_images`.

### 7.4 Permissions (findings 4, 5)
- Keep the existing three levels as tables: `permission_labels` → `permission_categories` → `permissions` (+ translations),
  with every attribute the admin editor sends: `back_route_name`, `front_route_name`, `icon`, `show_in_side_bar`,
  `is_control_permission`, category membership. `permission_groups` is dropped. Enforcement maps each API route to its
  `back_route_name`; superadmin bypasses.
- **One role per staff user** (`users.role_id`), as the admin screen expects; `user_roles` is dropped. The accountant is a
  role whose permissions cover accounting routes.

### 7.5 Uniqueness (finding 6)
- Phone: unique per (`account_type`, `phone_code`, normalized `phone`) among non-deleted users. Email: unique among
  non-deleted users, case-insensitive, NULL allowed. MySQL has no partial indexes, so uniqueness uses a generated
  `active_key` column (0 when active, the row id when soft-deleted) in each unique index. Normalization = Laravel's
  (strip leading 0, Arabic-Indic digits to ASCII).

### 7.6 Payments, refunds, idempotency (findings 7, 8)
- `payments`: purpose (`checkout`, `order`, `wallet_topup`), owner (checkout/order/wallet), method, currency (SAR),
  amount, status (`initiated → authorized → captured → failed / cancelled`), provider-scoped gateway id (unique per
  provider), `idempotency_key` (unique).
- `payment_allocations` (payment, order, amount; sum ≤ captured; unique payment+order).
- Wallet top-up = a `wallet_topup` payment linked to the credited `wallet_transactions` row (type `charge`, as the app
  shows).
- `payment_events` (provider, event id unique, payload, processed_at) — each webhook/callback applied once.
- `refunds` (payment, allocation/order, return id nullable, amount, reason, status, gateway refund id); cumulative refunds
  ≤ captured; every financial effect is posted in the same transaction as the status change that causes it.

### 7.7 Vendor balance (finding 9)
- **The vendor ledger is the single authority for what Ewan owes a provider.** Posting rules (signed, unique per
  source): order delivered → `+sale` (items total); `−commission` (app %); refund/return → `−refund`; payout →
  `−payout`. Shipping stays Ewan's (no vendor posting). Cash collection affects Ewan's cash position
  (`cash_collections`), not the vendor's entitlement.
- The provider "wallet" endpoints project the vendor ledger balance; an accepted provider withdrawal **is** a payout
  (same row, same balance). Client wallets keep `wallets` / `wallet_transactions` with the legacy types the app shows.

### 7.8 Cash on delivery (finding 10)
- `cash_collections` (order, expected amount, collected amount, currency, delivery agent at collection time, collected
  at, recorded by accountant, note) + correction rows. Expected cash = outstanding unpaid amount of the order; separate
  from delivery confirmation and from payouts.

### 7.9 Delivery state (finding 11)
- Orders **with a delivery agent**: `in_the_way` → `delivered` only by client confirmation (code or QR, authenticated
  ordering client, current code; repeated confirmation returns success without changes) or by an admin override; status,
  history and `delivered_at` change in one transaction. The provider's existing "delivered" action is refused for these
  orders (handoff FE for the provider dashboard); orders **without** an agent keep today's provider flow.

### 7.10 Coupons (finding 12)
- Audience and merchandise are separate: `coupons.audience` = everyone / specific users (`coupon_users`) / segments
  (`coupon_segments`: new customers, clients, providers — the earlier S-CPN spec), exactly one mode per coupon.
  Merchandise scope stays `apply_coupon_on` (all / special products / special categories) with `coupon_targets`
  (product or category ids). Redemptions are counted per checkout and per user; the usage limit is enforced with a
  conditional update so concurrent checkouts cannot exceed it; the discount is allocated to orders in proportion to their
  eligible items. Existing untargeted coupon requests stay valid.

### 7.11 Handoffs (finding 13)
- A frontend handoff does **not** authorize breaking an unrelated URL, request or response. Allowed visible changes:
  permission refusals, the new features, and reviewed bug-fix deltas listed in the delta registry.

## 8. Revision after Codex review round 2 (2026-12-04)

Round 2: findings 1, 3, 4, 5, 7, 10, 11, 12, 13 resolved; 2, 6, 8, 9 partial; new N1–N6 — **all accepted**. These rules
override §7 where they differ.

### 8.1 Payment scope on `client/orders/{id}/is_payment` (finding 2, N1)
- The request carries only the order id and the gateway transaction id. The backend fetches the gateway's **captured
  amount** and resolves an **immutable scope** for that payment:
  1. amount = the outstanding total of the order's checkout **and** the order is the checkout's representative order
     (the one returned at creation) → **checkout scope**: allocated to each unpaid order of the checkout for exactly its
     outstanding amount;
  2. otherwise amount = this order's outstanding amount → **order scope**: allocated to this order only;
  3. otherwise → payment stored `captured` with no allocation and flagged for the accountant; no order changes state.
- The same gateway transaction id is unique: a repeated call returns the same result and posts nothing again.

### 8.2 Create-order response for a multi-provider checkout (N2)
- The create response is a **checkout projection** in the unchanged order shape: `id` = representative order,
  `items` = all checkout items, `price_details` = checkout sums, top-level `total_price` = checkout total. The app's
  charge and its confirmation screen therefore show the same total. Order list/detail endpoints stay order-local.
  Single-provider checkouts are unchanged.

### 8.3 Uniqueness without partial indexes (N3)
- Generated column `is_live` = `CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END`; unique indexes
  (`account_type`, `phone_code`, `phone`, `is_live`) and (`email`, `is_live`). Deleted rows hold NULL and never collide.
  No dependency on the AUTO_INCREMENT id.

### 8.4 Refunds (finding 8)
- `refunds.operation_key` unique (idempotent requests). Limits enforced atomically: per allocation, refunds ≤ allocated
  amount; per payment, refunds ≤ captured amount.

### 8.5 Payment states (N6)
- `initiated → authorized → captured`; `initiated|authorized → failed|cancelled`. Captured is final; later money
  movement is a refund; stale events that would move a captured payment backwards are recorded and ignored.

### 8.6 Vendor earnings and provider wallet (finding 9, N4, N5)
- **Provider wallet stays as today**: deposits (provider top-up endpoint), its history, its withdrawals, and the
  `min_provider_wallet` availability rule all keep working on `wallets` / `wallet_transactions` — the provider
  dashboard's wallet screens are unchanged.
- **Vendor earnings are a separate ledger** shown in the accountant's statement: on delivery `+sale` (items total after
  provider-level offer prices; coupons are Ewan-funded so they do not reduce the vendor's sale) and `−commission`
  (app % of that sale). Shipping and VAT belong to Ewan, not the vendor.
- A customer refund and a vendor reversal are separate: a refund before delivery touches only the customer side; after
  delivery a return reverses the **recognized** sale proportionally (linked to the original entry) together with the
  matching share of commission. Payouts debit vendor earnings only; withdrawals debit the deposit wallet only — no
  balance can be paid twice.

## 9. Revision after Codex review round 3 (2026-12-04)

Round 3: all items resolved except one edge case (R3-N1, accepted). §8.1 is tightened:

- An already-recorded gateway transaction id **replays its stored scope** and posts nothing.
- For a new transaction, the referenced order must still be **payable** (not cancelled, positive outstanding) before any
  scope is inferred; the eligibility check and the allocation happen in one transaction with the order rows locked, so
  concurrent payments or cancellations cannot interleave.
- A new capture against an already-paid or cancelled order is stored `captured`, **unallocated**, and flagged for the
  accountant (reconciliation/refund) — it is never redirected to sibling orders. (Laravel's existing already-paid guard
  is preserved.)

## 10. Review log
| Round | Reviewer | Verdict | Outcome |
|---|---|---|---|
| 1 | Codex (gpt-6-astra, high, read-only) | CHANGES REQUIRED (2 blockers, 10 major, 1 minor) | 13/13 accepted → §7 |
| 2 | Codex, same session | CHANGES REQUIRED (4 partial, N1 blocker, N2–N5 major, N6 minor) | all accepted → §8 |
| 3 | Codex, same session | CHANGES REQUIRED (R3-N1 major) | accepted → §9 |
| 4 | Codex, same session | **SIGN-OFF** (2026-12-04) | — |
