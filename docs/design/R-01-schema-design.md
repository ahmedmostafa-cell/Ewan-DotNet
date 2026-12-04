# R-01 — New Database Design (for owner review)

**Status:** DRAFT for review · **Date:** 2026-12-04 · **Plan:** revision 4 (approved).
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

## 6. Questions for the owner
1. **Accountant scope:** should the accountant only *see* statements, or also *record* payouts to providers? (Proposed: both.)
2. **Delivery fee:** is the delivery man paid per order (a fee to record), or is delivery cost only the shipping charged to the client? (Proposed: only shipping for now; a fee column can be added.)
3. **Cash on delivery:** does the delivery man collect cash from the client? (Proposed: yes — the sheet shows the amount to collect, and the accountant records the collected cash.)
