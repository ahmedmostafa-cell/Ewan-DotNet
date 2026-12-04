# 05 — Data Model (Laravel → .NET / EF Core)

Scope: every file in `database/migrations/**` (84, applied in timestamp order), `database/factories/**`, `database/seeders/**`, `db-scripts/**`, `app/Models/**` (73), `app/Observers/**` (13) and `app/Providers/**`. Supporting facts were taken from `config/translatable.php`, `config/database.php`, `app/Http/helpers.php`, `app/Traits/OrderOperation.php`, `app/Services/ProductVerificationService.php` and the controllers/requests that write enum values. Those files are cited where used.

Conventions used below:

- `PK` = `bigint unsigned AUTO_INCREMENT` primary key (`$table->id()`).
- `ts` = Laravel `timestamps()` → `created_at`, `updated_at` both `timestamp NULL`.
- `sd` = `softDeletes()` → `deleted_at timestamp NULL`.
- `varchar` = `varchar(255)` unless a length is given. `bool` = `tinyint(1)`.
- FK `→ t (DEL x / UPD y)`: the default on update is RESTRICT/NO ACTION unless a migration says otherwise. MySQL/InnoDB creates an index named `{table}_{col}_foreign` for every FK.
- **Δ** = the column's final state differs from the creation migration: it was added, dropped, recreated, or its data was rewritten later.
- Connection settings (`config/database.php`): `charset = utf8` (utf8mb3), `collation = utf8_unicode_ci`, `strict = false`, `engine = innodb`, no table prefix. **utf8mb3 cannot store emoji or other 4-byte characters, and non-strict mode allows silent truncation, `0000-00-00` dates and `''` for invalid enums.** See §6.

---

## 1. Final effective schema (79 tables)

### 1.1 Identity, access and users

#### `users`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| full_name | varchar | NO | | |
| email | varchar | YES | | **no unique index** (uniqueness is enforced only by validation: `unique:users,email,NULL,id,deleted_at,NULL`) |
| email_verified_at | timestamp | YES | | |
| phone_verified_at | timestamp | YES | | |
| password | varchar | YES | | bcrypt (model mutator) |
| phone_code | varchar | YES | | |
| phone | varchar | YES | | **no unique index** |
| whatsapp | varchar | YES | | |
| image | varchar | YES | | file name under `images/user/` |
| cover | varchar | YES | | file name under `images/user/` |
| is_active | bool | NO | 0 | |
| is_admin_active_user | bool | NO | 1 | |
| is_ban | bool | YES | 0 | |
| ban_reason | text | YES | | |
| reset_code | varchar | YES | | OTP stored in plaintext |
| verified_code | varchar | YES | | OTP stored in plaintext |
| user_type | varchar | YES | | see §4 |
| gender | enum('male','female') | YES | | |
| rate_avg | float(5,2) | NO | 0 | |
| referral_code | varchar | YES | | |
| register_complete_step | int | NO | 1 | |
| remember_token | varchar(100) | YES | | |
| deleted_at | timestamp | YES | | **never set**: the model has no `SoftDeletes` trait |
| created_at / updated_at | timestamp | YES | | |
| role_id **Δ** | bigint unsigned | YES | | added 2021_03_30_173134; FK → roles (DEL SET NULL) |
| locale **Δ** | varchar | YES | 'en' | added 2022_06_12 |

Indexes: PK, `users_role_id_foreign`.

#### `password_resets` (no PK)
`email varchar NOT NULL INDEX`, `token varchar NOT NULL`, `created_at timestamp NULL`.

#### `roles`
`id PK`, `sd`, `ts`. The model uses `SoftDeletes`.

#### `role_translations`
`id PK`, `role_id bigint unsigned NOT NULL FK→roles (DEL CASCADE)`, `name varchar NOT NULL`, `slug varchar NULL`, `desc text NULL`, `locale varchar NOT NULL INDEX`, `UNIQUE(role_id, locale)`. No timestamps.

#### `permissions` **Δ** (heavily altered)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| ~~route_name~~ | ~~varchar NOT NULL~~ | | | **dropped** 2023_04_26_105952 |
| created_at/updated_at | timestamp | YES | | |
| front_route_name **Δ** | varchar | YES | | added 2023_04_26_105839 |
| back_route_name **Δ** | varchar | YES | | |
| icon **Δ** | varchar | YES | | |
| show_in_side_bar **Δ** | bool | YES | 0 | |
| is_control_permission **Δ** | bool | YES | 0 | |
| permission_category_id **Δ** | bigint unsigned | **NO** | | FK → permission_categories (DEL CASCADE); added 2023_04_26_111219 |

#### `permission_translations`
`id PK`, `title varchar NOT NULL`, `locale varchar INDEX`, `permission_id bigint unsigned NOT NULL FK→permissions (DEL CASCADE)`, `UNIQUE(permission_id, locale)` **named `permission_id`**. The second argument to `foreignId()` is ignored by Laravel 8, so the FK keeps its default name.

#### `permission_labels`
`id PK`, `key varchar NULL` (search key), `icon varchar NULL`, `ts`.

#### `permission_label_translations`
`id PK`, `name varchar`, `locale INDEX`, `permission_label_id FK→permission_labels (DEL CASCADE)`, `UNIQUE(permission_label_id, locale)` named `permission_l_id`.

#### `permission_categories`
`id PK`, `permission_label_id bigint unsigned NOT NULL FK→permission_labels (DEL CASCADE)`, `icon varchar NULL`, `key varchar NULL`, `ts`.

#### `permission_category_translations`
`id PK`, `name varchar`, `locale INDEX`, `permission_category_id FK→permission_categories (DEL CASCADE)`, `UNIQUE(permission_category_id, locale)` named `permission_c_id`.

#### `permission_role` (pivot with surrogate key)
`id PK`, `role_id NOT NULL FK→roles (DEL CASCADE)`, `permission_id NOT NULL FK→permissions (DEL CASCADE)`, `ts`. **No unique(role_id, permission_id).**

#### `profiles`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| city_id | bigint unsigned | YES | | FK → cities (DEL SET NULL) |
| country_id | bigint unsigned | YES | | FK → countries (DEL SET NULL) |
| user_id | bigint unsigned | YES | | FK → users (DEL CASCADE); **no unique** (the code treats it as 1:1) |
| added_by_id | bigint unsigned | YES | | FK → users (DEL SET NULL) |
| lat / lng | float(8,4) | YES | | about 11 m precision |
| location_description | text | YES | | |
| last_login_at | timestamp | YES | | |
| created_at/updated_at | timestamp | YES | | |
| is_allow_notification **Δ** | bool | NO | **1** | Created with default 0. Dropped (2023_05_02_080400) and re-added with default **1** (2023_05_02_080459), so every existing value was reset to 1 and the column moved to the end of the table. |

#### `devices`
`id PK`, `device_token text NOT NULL`, `type enum('ios','android','huawei') NOT NULL`, `user_id NULL FK→users (DEL CASCADE)`, `ts`.

#### `social_logins`
`id PK`, `user_id NOT NULL FK→users (DEL CASCADE)`, `provider_type enum('facebook','twitter','google','apple') NOT NULL DEFAULT 'facebook'`, `provider_id longtext NULL` (the social account id), `ts`.

#### `update_phones`
`id PK`, `phone varchar NULL`, `phone_code varchar NULL`, `code varchar NULL` (OTP), `verified_at datetime NULL`, `added_by_id NULL FK→users (DEL CASCADE)`, `sd`, `ts`.

#### `notifications` (Laravel database notifications)
`id char(36) PK` (uuid), `type varchar NOT NULL` (notification FQCN), `notifiable_type varchar NOT NULL`, `notifiable_id bigint unsigned NOT NULL`, `INDEX(notifiable_type, notifiable_id)`, `data text NOT NULL` (JSON), `read_at timestamp NULL`, `ts`.

#### `loging_actions` / `loging_action_translations` (audit log)
- `loging_actions`: `id PK`, `user_id NULL FK→users (DEL SET NULL)`, `link longtext NULL`, `ts`.
- `loging_action_translations`: `id PK`, `loging_action_id FK (DEL CASCADE)`, `title longtext NOT NULL`, `locale INDEX`, `UNIQUE(loging_action_id, locale)`.

### 1.2 Geography

#### `countries`
`id PK`, `phone_code varchar(5) NULL`, `short_name varchar NULL`, `show_phonecode varchar NULL`, `flag varchar NULL`, `area polygon NULL`, `phone_number_limit varchar NULL` (numeric value stored as string), `continent enum('africa','europe','asia','south_america','north_america','australia') NOT NULL DEFAULT 'asia'`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.

#### `country_translations`
`id PK`, `country_id NOT NULL FK (DEL CASCADE)`, `name varchar NOT NULL`, `slug NULL`, `currency NULL`, `nationality NULL`, `locale INDEX`, `UNIQUE(country_id, locale)`.

#### `cities`
`id PK`, `country_id NULL FK→countries (DEL CASCADE)`, `postal_code varchar(30) NULL`, `area polygon NULL`, `short_name NULL`, `is_shipping bool NOT NULL DEFAULT 1`, `shipping_price double NOT NULL DEFAULT 0`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.

#### `city_translations`
`id`, `city_id FK (DEL CASCADE)`, `name NOT NULL`, `slug NULL`, `locale INDEX`, `UNIQUE(city_id, locale)`.

#### `districts`
`id PK`, `city_id NULL FK→cities (DEL CASCADE)`, `area polygon NULL`, `lat double NULL`, `lng double NULL`, `location varchar NULL`, `postal_code varchar(30) NULL`, `short_name NULL`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.

#### `district_translations`
`id`, `district_id FK (DEL CASCADE)`, `name NOT NULL`, `slug NULL`, `locale INDEX`, `UNIQUE(district_id, locale)`.

#### `addresses` (customer delivery addresses)
`id PK`, `user_id NULL FK→users (DEL CASCADE)`, `full_name NULL`, `name NULL` (address label), `phone_code NULL`, `phone NULL`, `lat float(8,4) NULL`, `lng float(8,4) NULL`, `location_description varchar NULL`, `note varchar NULL`, `city_id NULL FK→cities (DEL **CASCADE**)`, `country_id NULL FK→countries (DEL **CASCADE**)`, `postal_code varchar(30) NULL`, `is_default bool NOT NULL DEFAULT 0`, `sd`, `ts`.

### 1.3 CMS and reference content

#### `terms`, `abouts`, `privacies` (same shape)
`id PK`, `uuid char(36) NOT NULL` (no unique index, no default), `ordering int NOT NULL`, `sd`, `ts`.

#### `term_translations`, `about_translations`, `privacy_translations`
`id PK`, `{parent}_id NOT NULL FK (DEL CASCADE)`, `title text NOT NULL`, `desc text NOT NULL`, `slug text NULL`, `locale INDEX`, `UNIQUE({parent}_id, locale)`.

#### `settings` (key/value store)
`id PK`, `key varchar NULL` (**no unique index**), `value longtext NULL`, `ts`.

#### `app_media` (polymorphic attachments)
`id PK`, `app_mediaable_type varchar NOT NULL`, `app_mediaable_id bigint unsigned NOT NULL`, `INDEX(app_mediaable_type, app_mediaable_id)`, `media text NULL` (file name), `media_type varchar NULL`, `short_link varchar NULL`, `option varchar NULL`, `ts`. No soft delete.

#### `contacts` (contact-us messages)
`id PK`, `user_id NULL FK→users (DEL SET NULL)`, `full_name NULL`, `type NULL`, `email NULL`, `phone_code NULL`, `phone NULL`, `title NULL`, `content longtext NULL`, `read_at timestamp NULL`, `sd`, `ts`.

#### `reject_reasons` / `reject_reason_translations`
- `reject_reasons`: `id PK`, `type varchar NULL` (client/provider), `category_id **Δ** bigint unsigned NULL FK→categories (DEL SET NULL)`, added 2023_01_04 *after* `type`, `sd`, `ts`.
- translations: `id`, `reject_reason_id FK (DEL CASCADE)`, `name varchar NOT NULL`, `desc text NULL`, `locale INDEX`, `UNIQUE(reject_reason_id, locale)`.

#### `rate_titles` / `rate_title_translations`
- `rate_titles`: `id`, `ts`.
- translations: `id`, `rate_title_id FK (DEL CASCADE)`, `title varchar NOT NULL`, `locale INDEX`, `UNIQUE(rate_title_id, locale)`.

#### `sliders` **Δ**
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| is_active | bool | NO | 1 | |
| ordering | int | YES | | |
| link | varchar | YES | | |
| category_id | bigint unsigned | YES | | FK → categories (DEL SET NULL) |
| product_ids | json | YES | | array of product ids (cast `json`) |
| deleted_at, created_at, updated_at | timestamp | YES | | |
| provider_id **Δ** | bigint unsigned | YES | | FK → **users** (DEL CASCADE); added 2023_05_31_085400 |
| type **Δ** | enum('provider','category') | **NO** | *(none)* | added 2023_05_31_104315. Rows that already existed got the implicit first enum value `'provider'`. |

#### `slider_translations`
`id`, `slider_id FK (DEL CASCADE)`, `name NULL`, `desc varchar NULL`, `slug NULL`, `link_name NULL`, `locale INDEX`, `UNIQUE(slider_id, locale)`.

#### `searches` (search history)
`id PK`, `guest_token varchar NULL`, `name varchar NOT NULL`, `ts`, `user_id **Δ** NULL FK→users (DEL CASCADE)` (added 2023_05_07).

### 1.4 Catalogue

#### `categories` **Δ**
`id PK`, `is_active bool NOT NULL DEFAULT 1`, `parent_id NULL FK→categories (DEL **CASCADE**)` (self-reference), `ordering int NULL`, `added_by_id NULL FK→users (DEL SET NULL)`, `provider_add_product bool NOT NULL DEFAULT 0`, `have_color **Δ** bool NULL`, `have_size **Δ** bool NULL` (both added 2023_01_17 after `provider_add_product`), `sd`, `ts`.

#### `category_translations`
`id`, `category_id FK (DEL CASCADE)`, `name varchar NOT NULL`, `tag varchar NULL`, `slug NULL`, `desc text NULL`, `locale INDEX`, `UNIQUE(category_id, locale)`. `tag` exists in the table but is **not** listed in `$translatedAttributes`.

#### `colors` / `color_translations`
- `colors`: `id`, `hex varchar NULL`, `ordering int NULL`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.
- translations: `id`, `color_id FK (DEL CASCADE)`, `name NOT NULL`, `locale INDEX`, `UNIQUE(color_id, locale)`.

#### `sizes` / `size_translations`
- `sizes`: `id`, `ordering NULL`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.
- translations: `id`, `size_id FK (DEL CASCADE)`, `name NOT NULL`, `tag NULL`, `desc varchar NULL`, `locale INDEX`, `UNIQUE(size_id, locale)`.

#### `category_sizes` (pivot)
`id`, `category_id FK (DEL CASCADE)`, `size_id FK (DEL CASCADE)`, `ts`. **No unique.**

#### `features` / `feature_translations`
- `features`: `id`, `is_active bool DEFAULT 1`, `ordering NULL`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.
- translations: `id`, `feature_id FK (DEL CASCADE)`, `name NOT NULL`, `locale INDEX`. **No unique(feature_id, locale).**

#### `feature_values` / `feature_value_translations`
- `feature_values`: `id`, `feature_id FK→features (DEL CASCADE)`, `sd`, `ts`.
- translations: `id`, `feature_value_id FK (DEL CASCADE)`, `value varchar NOT NULL`, `locale INDEX`. **No unique(feature_value_id, locale).**

#### `category_features` (pivot)
`id`, `category_id FK (DEL CASCADE)`, `feature_id FK (DEL CASCADE)`, `UNIQUE(category_id, feature_id)`, `ts`.

#### `products` **Δ**
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| provider_id **Δ** | bigint unsigned | YES | | Placed after `id`. FK → **users** (DEL CASCADE, **UPD CASCADE**); added 2024_01_16. This is the owning provider of a "V2 own product". |
| is_active | bool | YES | 1 | cast `boolean` |
| ordering | int | YES | | |
| number_of_request_for_provider | int | NO | 0 | |
| number_of_request_for_client | int | NO | 0 | |
| added_by_id | bigint unsigned | YES | | FK → users (DEL SET NULL) |
| rate_avg_for_provider | double | NO | 0 | |
| rate_avg_for_client | double | NO | 0 | |
| code | varchar | YES | | Validation requires it to be unique; **the DB has no unique index** |
| deleted_at, created_at, updated_at | timestamp | YES | | Model **uses SoftDeletes** |
| parent_id **Δ** | bigint unsigned | YES | | FK → products (DEL SET NULL) plus a redundant `products_parent_id_index`; added 2025_06_29_031900 |
| verification_status **Δ** | enum('pending','verified','rejected') | NO | 'pending' | INDEX. Data migration 2025_06_29_032100 set **all** existing rows to `verified`. |
| verification_date **Δ** | timestamp | YES | | INDEX; cast `datetime` |
| verification_comment **Δ** | text | YES | | |
| verified_by **Δ** | bigint unsigned | YES | | FK → users (DEL SET NULL) |

**db-script `phase2-sprint1-feature/remove_children_and_verify_all.sql`** (run once by hand, in a transaction): it hard-deleted every child product (`parent_id IS NOT NULL`) together with that child's translations, product_details, provider_product_details, provider_products, category_products and product_media. It then set `verification_status='verified', verification_date=NOW()` on every parent that was not verified. After this script, production should hold **no child rows** and **no pending/rejected parents** as of the moment it ran.

#### `product_translations`
`id`, `product_id FK (DEL CASCADE)`, `name varchar NOT NULL`, `desc **varchar(255)** NOT NULL`, `locale INDEX`, `UNIQUE(product_id, locale)`. A 255-character product description is a real limitation, and with `strict=false` longer text is **silently truncated**.

#### `product_details` (SKU / variant) **Δ**
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| product_id | bigint unsigned | NO | | FK → products (DEL CASCADE) |
| color_id | bigint unsigned | YES | | FK → colors (DEL SET NULL) |
| color_data | json | YES | | Snapshot of the Color as `toJson()` (includes `translations`) |
| size_id | bigint unsigned | YES | | FK → sizes (DEL SET NULL) |
| size_data | json | YES | | Snapshot of the Size |
| features | json | YES | | cast `json`; array of feature / feature-value ids from the request |
| quantity | double unsigned | NO | 0 | stock |
| limit_num **Δ** | int | YES | | Placed after `quantity`; max quantity per order. Added 2025_07_01. |
| price | double | YES | | |
| offer_price **Δ** | double | YES | | Placed after `price`; added 2024_01_23 |
| rate_avg_for_provider / rate_avg_for_client | double | NO | 0 | |
| code | varchar | YES | | |
| deleted_at, created_at, updated_at | timestamp | YES | | Model **uses SoftDeletes** |

#### `category_products` (pivot)
`id`, `category_id FK (DEL CASCADE)`, `product_id FK (DEL CASCADE)`, `UNIQUE(category_id, product_id)`, `ts`.

#### `product_media`
`id`, `product_id NOT NULL FK (DEL CASCADE)`, `product_details_id NULL FK→product_details (DEL SET NULL)` (**note the plural `details`**), `color_id NULL FK→colors (DEL SET NULL)`, `media text NULL`, `media_type varchar NULL`, `short_link NULL`, `option varchar NULL`, `sd` (model uses SoftDeletes), `ts`.

#### `provider_products` (provider's listing of a product)
`id`, `provider_id NOT NULL FK→**users** (DEL CASCADE)`, `product_id NULL FK→products (DEL SET NULL)`, `is_active bool DEFAULT 1`, `ordering NULL`, `number_of_request int DEFAULT 0`, `rate_avg double DEFAULT 0`, `code NULL`, `ts`. **No unique(provider_id, product_id)** and no soft delete.

#### `provider_product_details` (provider's price/stock per SKU) **Δ**
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| product_id | bigint unsigned | YES | | FK → products (DEL SET NULL) (denormalised) |
| product_detail_id | bigint unsigned | YES | | FK → product_details (DEL SET NULL) |
| provider_id | bigint unsigned | NO | | FK → users (DEL CASCADE) (denormalised) |
| provider_product_id | bigint unsigned | NO | | FK → provider_products (DEL CASCADE) |
| number_of_request | int | NO | 0 | |
| rate_avg | double | NO | 0 | |
| quantity | double unsigned | NO | 0 | |
| price | double | YES | | |
| is_offer | bool | NO | 0 | |
| price_after | double | YES | | price when on offer |
| percentage **Δ** | double | YES | | Placed after `price_after`; added 2023_01_27 |
| code | varchar | YES | | |
| created_at/updated_at | timestamp | YES | | |
| limit_num **Δ** | int | YES | | Added by the migration misnamed `2025_02_19_130033_add_limit_num_to_products_table` |

#### `provider_categories` (legacy provider↔category link)
`id`, `user_id NOT NULL FK→users (DEL CASCADE)`, `category_id NULL FK→categories (DEL SET NULL)`, `provider_id NULL FK→providers (DEL CASCADE)`, `added_by_id NULL FK→users (DEL SET NULL)`, `sd`, `ts`.

#### `category_provider` (V2 provider↔category pivot)
`id`, `category_id NOT NULL FK→categories (DEL CASCADE, UPD CASCADE)`, `provider_id NOT NULL FK→**users** (DEL CASCADE, UPD CASCADE)`. **No timestamps and no unique.**

#### `favourite_products`
`id`, `user_id NULL FK→users (DEL CASCADE)`, `guest_token NULL`, `provider_product_id NULL FK→provider_products (DEL CASCADE)`, `provider_product_detail_id NOT NULL FK→provider_product_details (DEL CASCADE)`, `sd`, `ts`. No unique.

### 1.5 Providers (stores)

#### `providers`
`id`, `user_id NOT NULL FK→users (DEL CASCADE)` (**no unique**; the code treats it as 1:1), `store_name NULL`, `email NULL`, `email_verified_at NULL`, `phone_verified_at NULL`, `phone_code NULL`, `phone NULL`, `country_id NULL FK (DEL SET NULL)`, `city_id NULL FK (DEL SET NULL)`, `district_id NULL FK (DEL SET NULL)`, `location_instruction text NULL`, `lat float(8,4) NULL`, `lng float(8,4) NULL`, `location_description text NULL`, `added_by_id NULL FK→users (DEL SET NULL)`, `is_open bool DEFAULT 1`, `sd`, `ts`.

### 1.6 Cart, coupon and orders

#### `carts`
`id`, `user_id NULL FK→users (DEL CASCADE)`, `provider_id NULL FK→users (DEL SET NULL)`, `guest_token NULL`, `sd`, `ts`.

#### `cart_products` **Δ**
`id`, `provider_id **Δ** NULL FK→users (DEL CASCADE, UPD CASCADE)` (placed after `id`, added 2025_03_16, which enables multi-provider carts), `cart_id NOT NULL FK→carts (DEL CASCADE)`, `quantity double DEFAULT 0`, `provider_product_id NULL FK (DEL CASCADE)`, `provider_product_detail_id NOT NULL FK (DEL CASCADE)`, `sd`, `ts`.

#### `coupons`
`id`, `code varchar NOT NULL` (**no unique**), `discount_type varchar NOT NULL`, `discount_amount double NOT NULL`, `max_discount double NULL`, `max_used_num int NULL`, `num_of_used int DEFAULT 0`, `max_used_for_user int NULL`, `start_at timestamp NOT NULL`, `end_at timestamp NOT NULL`, `is_active bool DEFAULT 1`, `apply_coupon_on varchar NOT NULL`, `apply_ids json NULL`, `addtion_options varchar NULL` (sic), `added_by NULL FK→users (DEL SET NULL)`, `sd`, `ts`.
> Check `SHOW CREATE TABLE coupons` on production. With MySQL `explicit_defaults_for_timestamp=OFF`, `start_at` may have been given an implicit `DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP`.

#### `orders` **Δ**
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | PK | | | |
| user_id | bigint unsigned | YES | | FK → users (DEL SET NULL) (customer) |
| user_data | text | YES | | snapshot slot; **not written by the current code** |
| provider_id | bigint unsigned | YES | | FK → users (DEL SET NULL) |
| provider_data | text | YES | | snapshot slot; not written |
| is_payment | varchar | NO | 'not_paid' | §4 |
| transactionId | varchar | YES | | **camelCase column name** |
| pay_type | varchar | YES | | wallet/card/cash |
| status | varchar | NO | 'pending' | §4 |
| address_id | bigint unsigned | YES | | FK → addresses (DEL SET NULL) |
| address_data | text | YES | | free JSON accepted from the request (`OrderRequest`) |
| address_note | text | YES | | |
| order_status_times | text | YES | | JSON (see Order model) |
| provider_reject_reason | text | YES | | also reused for client and provider cancel text |
| user_cancel_reason | text | YES | | |
| note, comment | text | YES | | |
| distance | double(8,2) | YES | | |
| item_returned **Δ** | bool | NO | 0 | placed after `distance` (2023_03_07) |
| deleted_at, created_at, updated_at | timestamp | YES | | |
| reject_reason_id **Δ** | bigint unsigned | YES | | FK → reject_reasons (DEL SET NULL) (2023_03_15) |
| match_order_code **Δ** | varchar | YES | | Groups the per-provider orders created by one checkout (2025_03_17). **No index.** |

#### `order_items` **Δ**
`id`, `order_id NULL FK (DEL CASCADE)`, `provider_product_id NULL FK (DEL SET NULL)`, `provider_product_data text NULL`, `provider_product_detail_id NULL FK (DEL SET NULL)`, `provider_product_detail_data text NULL`, `main_price double NULL` (list price even when on offer), `quantity double DEFAULT 0`, `note text NULL`, `have_offer bool DEFAULT 0`, `price double NULL` (final unit price), `total_price double NULL` (price × qty), `item_returned **Δ** bool DEFAULT 0`, `returned_quantity **Δ** int unsigned NULL`, `returned_price **Δ** double(8,2) unsigned NULL`, `total_price_after_returned **Δ** double(8,2) unsigned NULL`, `sd`, `ts`.

#### `order_prices` (1:1 order totals) **Δ**
`id`, `order_id NULL FK (DEL CASCADE)`, `discount_value double(8,2) DEFAULT 0`, `vat_percentage double(6,2) NULL`, `vat_price double(8,2) NULL`, `total_item_price_before_discount double(8,2)`, `total_item_price_after_discount double(8,2)`, `app_percentage double(6,2)`, `app_price double(8,2)`, `shipping_price double(8,2)`, `total_price double(8,2)`, `returned_price **Δ** double(8,2) unsigned NULL`, `total_price_after_returned **Δ** double(8,2) unsigned NULL`, `sd`, `ts`. All values are nullable except `discount_value`. `double(8,2)` caps every amount at 999,999.99.

#### `order_coupons`
`id`, `user_id NULL FK (DEL SET NULL)`, `order_id NULL FK (DEL CASCADE)`, `coupon_id NULL FK (DEL SET NULL)`, `order_price_id NULL FK→order_prices (DEL CASCADE)`, `coupon_data text NULL`, `coupon_percentage double(6,2)`, `coupon_price double(8,2)`, `sd`, `ts`.

#### `provider_product_rates` (reviews)
`id`, `provider_product_detail_id NULL FK (DEL CASCADE)`, `order_id NULL FK (DEL CASCADE)`, `user_id NULL FK (DEL SET NULL)`, `provider_id NULL FK→users (DEL CASCADE)`, `rate_title_id NULL FK (DEL SET NULL)`, `rate double NOT NULL` (1–5), `review varchar NULL`, `emoji varchar NULL` (1–5 in validation), `ts`.

#### `return_orders`
`id`, `order_id NULL FK (DEL CASCADE)`, `emoji varchar NULL`, `text varchar NULL`, `total_returned_price double(8,2) unsigned NULL`, `ts`.

#### `return_order_items`
`id`, `return_order_id NULL FK (DEL CASCADE)`, `item_id NULL FK→order_items (DEL CASCADE)`, `returned_quantity int unsigned NULL`, `returned_price double(8,2) unsigned NULL`, `status enum('pending','accepted','rejected') DEFAULT 'pending'`, `reject_reason varchar NULL`, `ts`.

### 1.7 Wallet

#### `wallets`
`id`, `user_id NOT NULL FK→users (DEL CASCADE)` (**no unique**; treated as 1:1), `balance double DEFAULT 0`, `ts`.

#### `wallet_transactions`
`id`, `user_id NOT NULL FK (DEL CASCADE)`, `wallet_id NOT NULL FK (DEL CASCADE)`, `balance_before double NULL`, `balance_after double NULL`, `amount double NULL`, `type varchar NOT NULL`, `transaction_id varchar NULL`, `bank_data json NULL`, `added_by NULL FK→users (DEL **CASCADE**)`, `ts`. There is no `order_id`: it is commented out in the migration, yet `walletTransaction::order()` still references it.

#### `withdrawals`
`id`, `user_id NOT NULL FK (DEL CASCADE)`, `bank_name varchar NOT NULL`, `branch NULL`, `city NULL`, `account_number varchar NOT NULL`, `iban NULL`, `amount **varchar** NOT NULL`, `status varchar DEFAULT 'pending'`, `rejected_reason text NULL` (the 255 length argument is ignored), `currency NULL`, `admin_id NULL FK→users (DEL **CASCADE**)`, `ts`.

### 1.8 Framework tables
- `failed_jobs`: `id`, `uuid varchar UNIQUE`, `connection text`, `queue text`, `payload longtext`, `exception longtext`, `failed_at timestamp DEFAULT CURRENT_TIMESTAMP`.
- `jobs`: `id bigint unsigned AI`, `queue varchar INDEX`, `payload longtext`, `attempts tinyint unsigned`, `reserved_at int unsigned NULL`, `available_at int unsigned`, `created_at int unsigned`.

### 1.9 Δ summary (columns whose final state differs from creation)
| Table | Change | Migration |
|---|---|---|
| users | +role_id (FK SET NULL), +locale default 'en' | 2021_03_30_173134, 2022_06_12 |
| permissions | −route_name; +front_route_name, back_route_name, icon, show_in_side_bar, is_control_permission, permission_category_id (NOT NULL, CASCADE) | 2023_04_26_* |
| profiles | is_allow_notification dropped and re-added, default 0→1, **values reset** | 2023_05_02_* |
| reject_reasons | +category_id | 2023_01_04 |
| categories | +have_color, +have_size | 2023_01_17 |
| provider_product_details | +percentage, +limit_num | 2023_01_27, 2025_02_19 (misnamed) |
| orders | +item_returned, +reject_reason_id, +match_order_code | 2023_03_07, 2023_03_15, 2025_03_17 |
| order_items | +item_returned, returned_quantity, returned_price, total_price_after_returned | 2023_03_07 |
| order_prices | +returned_price, total_price_after_returned | 2023_03_07 |
| searches | +user_id | 2023_05_07 |
| sliders | +provider_id, +type (NOT NULL enum, no default) | 2023_05_31 |
| products | +provider_id, +parent_id, +verification_status/date/comment, +verified_by; **data: all rows set verified** | 2024_01_16, 2025_06_29_* |
| product_details | +offer_price, +limit_num | 2024_01_23, 2025_07_01 |
| cart_products | +provider_id | 2025_03_16 |
| products & dependants | **db-script deleted all child products, then verified all parents** | db-scripts/phase2-sprint1-feature |

Broken `down()` methods, relevant only for rollback: sliders/rate_titles do not drop their translation tables; `add_provider_id_to_sliders` drops FK `provider_id` (wrong name); several `down()` bodies are empty (`drop_route_name`, `drop_is_allow_notification`, `add_limit_num_*` (2025_02), `add_provider_id_to_cart_products`, `add_match_order_code`).

---

## 2. ER overview

```mermaid
erDiagram
  USERS ||--o| PROFILES : has
  USERS ||--o| PROVIDERS : "store profile (provider users)"
  USERS }o--|| ROLES : role_id
  ROLES ||--o{ PERMISSION_ROLE : ""
  PERMISSIONS ||--o{ PERMISSION_ROLE : ""
  PERMISSION_CATEGORIES ||--o{ PERMISSIONS : groups
  PERMISSION_LABELS ||--o{ PERMISSION_CATEGORIES : groups
  USERS ||--o{ DEVICES : "push tokens"
  USERS ||--o| SOCIAL_LOGINS : ""
  USERS ||--o| WALLETS : ""
  WALLETS ||--o{ WALLET_TRANSACTIONS : ""
  USERS ||--o{ WITHDRAWALS : requests
  USERS ||--o{ ADDRESSES : ""
  COUNTRIES ||--o{ CITIES : ""
  CITIES ||--o{ DISTRICTS : ""
  PROFILES }o--o| CITIES : ""
  PROVIDERS }o--o| DISTRICTS : ""
  ADDRESSES }o--o| CITIES : ""
  CATEGORIES ||--o{ CATEGORIES : parent_id
  CATEGORIES }o--o{ PRODUCTS : category_products
  CATEGORIES }o--o{ FEATURES : category_features
  CATEGORIES }o--o{ SIZES : category_sizes
  CATEGORIES }o--o{ USERS : "category_provider (provider)"
  FEATURES ||--o{ FEATURE_VALUES : ""
  USERS ||--o{ PRODUCTS : "provider_id (own products)"
  PRODUCTS ||--o{ PRODUCTS : "parent_id (pending edit child)"
  PRODUCTS ||--o{ PRODUCT_DETAILS : "SKUs"
  PRODUCT_DETAILS }o--o| COLORS : ""
  PRODUCT_DETAILS }o--o| SIZES : ""
  PRODUCTS ||--o{ PRODUCT_MEDIA : ""
  USERS ||--o{ PROVIDER_PRODUCTS : "provider_id"
  PRODUCTS ||--o{ PROVIDER_PRODUCTS : ""
  PROVIDER_PRODUCTS ||--o{ PROVIDER_PRODUCT_DETAILS : ""
  PRODUCT_DETAILS ||--o{ PROVIDER_PRODUCT_DETAILS : ""
  USERS ||--o| CARTS : ""
  CARTS ||--o{ CART_PRODUCTS : ""
  CART_PRODUCTS }o--|| PROVIDER_PRODUCT_DETAILS : ""
  USERS ||--o{ FAVOURITE_PRODUCTS : ""
  FAVOURITE_PRODUCTS }o--|| PROVIDER_PRODUCT_DETAILS : ""
  USERS ||--o{ ORDERS : "user_id (customer)"
  USERS ||--o{ ORDERS : "provider_id"
  ORDERS }o--o| ADDRESSES : ""
  ORDERS }o--o| REJECT_REASONS : ""
  ORDERS ||--o{ ORDER_ITEMS : ""
  ORDER_ITEMS }o--o| PROVIDER_PRODUCT_DETAILS : ""
  ORDERS ||--o| ORDER_PRICES : ""
  ORDERS ||--o| ORDER_COUPONS : ""
  ORDER_COUPONS }o--o| COUPONS : ""
  ORDERS ||--o| RETURN_ORDERS : ""
  RETURN_ORDERS ||--o{ RETURN_ORDER_ITEMS : ""
  RETURN_ORDER_ITEMS }o--|| ORDER_ITEMS : item_id
  ORDERS ||--o{ PROVIDER_PRODUCT_RATES : ""
  PROVIDER_PRODUCT_RATES }o--o| RATE_TITLES : ""
  SLIDERS }o--o| CATEGORIES : ""
  SLIDERS }o--o| USERS : provider_id
  APP_MEDIA }o--|| ANY_MODEL : "morph app_mediaable"
  NOTIFICATIONS }o--|| USERS : "morph notifiable"
```

Every translatable entity `X` also has `X_translations (x_id, locale ∈ {ar,en}, …)`. These are omitted from the diagram.

### Aggregate narrative

- **User / Identity.** A single `users` table holds every actor, distinguished by `user_type`: `superadmin`, `admin` (dashboard staff with a `role`), `client` (shopper), `provider` (seller/store). JWT auth (`tymon/jwt-auth`). A user has a `profile` (city/country/geo, notification opt-in, last login), `devices` (FCM tokens), an optional `social_login`, a `wallet`, `addresses` and `searches`. Provider users additionally have a `providers` row (store name, location, `is_open`) and category links (`category_provider` V2, `provider_categories` legacy).
- **RBAC.** `roles` ↔ `permissions` (`permission_role`), with permissions grouped as `permission_labels → permission_categories → permissions`, all translatable. `superadmin` bypasses all checks. **`User::hasPermissions()` still checks `route_name`, which was dropped**; see §6.
- **Geography.** `countries → cities → districts`, each translatable, each with an optional polygon `area` (delivery zone). Cities carry `is_shipping` and `shipping_price`.
- **Catalogue (two generations).**
  - *V1 (admin catalogue):* the admin creates `products` with SKUs in `product_details` (color/size/features, price, offer_price, stock). Providers "carry" a product through `provider_products` and set their own price/stock per SKU in `provider_product_details`. Customers buy **provider_product_details**, not product_details.
  - *V2 (own products, 2024+):* `products.provider_id` marks a product owned by a provider. Creating it still writes one `provider_products` row and one `provider_product_details` row so the V1 cart/order pipeline keeps working. Since 2025-06, edits that touch tracked fields create a **child product** (`parent_id` = original, `verification_status='pending'`). An admin approves it (`ProductVerificationService::applyChildChangesToParent` copies the fields and media to the parent, then deletes the child) or rejects it. Customers only see `verification_status='verified' AND parent_id IS NULL AND is_active=1` (`scopeVisibleToCustomers`).
  - `categories` form a tree (self-FK, delete cascade). They link to products (`category_products`), filterable features (`category_features`), sizes (`category_sizes`), and flags (`provider_add_product`, `have_color`, `have_size`).
- **Cart.** One `carts` row per user or guest (`guest_token`). `cart_products` reference a provider SKU and, since 2025-03, carry `provider_id`, which allows multiple providers per cart.
- **Order.** Checkout (`OrderOperation::addProduct`) splits the cart **by provider**. It creates one `orders` row per provider, all sharing the same `match_order_code`. For each order it writes `order_items` (price snapshot: main_price/price/have_offer/total_price), decrements stock on both `provider_product_details.quantity` and the first `product_details.quantity` of the product, and writes `order_prices` (totals, app commission `app_percentage` setting default 15, VAT, shipping), plus `order_coupons` when a coupon was used. The provider then moves the order through the status lifecycle (§4). `is_payment` becomes `paid` on `delivered`. Wallet `charge`/`withdrawal` transactions are written for wallet payments, refunds and provider commissions.
- **Returns.** The customer opens a `return_orders` row. `ReturnOrderObserver::created` builds `return_order_items` from `request()->items`, with `returned_price = order_item.price × qty`. The provider accepts or rejects each item, and on accept the wallet is credited or debited.
- **Ratings.** `provider_product_rates` rates a provider SKU within an order (1–5, optional `rate_title`, review text, emoji, images via `app_media`).
- **Wallet.** `wallets.balance` is updated in place. `wallet_transactions` is the ledger (before/after balance). `withdrawals` are provider/client payout requests that an admin accepts or rejects.
- **CMS.** `abouts`, `terms` and `privacies` are ordered translatable blocks with a per-locale image. `sliders` are home banners targeting either a category (`product_ids` list) or a provider. `settings` is a key/value configuration store. `contacts` holds contact-us messages. `reject_reasons` holds canned reasons for cancel/reject. `rate_titles` holds rating labels. `loging_actions` is an audit trail with a translatable title.

---

## 3. Per-model details

General rules:

- **No model defines `$fillable`.** All use `$guarded`, which means mass-assignable except the guarded columns.
- In Laravel 8, when `$guarded` is used, keys that are **not real table columns are silently dropped** (`isGuardableColumn`). This matters for `status_times`; see Order.
- **No model defines `$appends` except User.** No model defines `$hidden` except User.
- Translatable models use `astrotomic/laravel-translatable`. Locales are `['ar','en']`, `use_fallback=false`, `fallback_locale='en'`, `translation_suffix='Translation'`. On serialisation (`toArray`) translatable models add the **current-locale** translated attributes at the top level and include a `translations` array when that relation is loaded. Image accessors (`getImageAttribute` and similar) are **not** auto-appended. They are only used explicitly in API Resources.
- **Polymorphic type strings are FQCNs** (no morph map): `App\Models\User`, `App\Models\Category`, and so on, in `app_media.app_mediaable_type` and `notifications.notifiable_type`.
- File URLs are built by `public_storage_url(path)`. On the `local` disk that is `asset('storage/'.path)`, otherwise `Storage::disk(default)->url(path)`. The DB stores **only the file name**. The folder is implied by the model; see the per-model `path` column below.

| Model (table) | Guarded | Casts / dates | Translatable attrs | SoftDeletes | Boot / observer |
|---|---|---|---|---|---|
| About (abouts) | id, ts, deleted_at | – | title, desc, slug | no | AboutObserver |
| AboutTranslation | id, ts | – | – | – (`$timestamps=false`) | – |
| Address | id, ts, deleted_at | – | – | no | – |
| AppMedia (app_media) | id, ts | – | – | no | – |
| Cart | id, ts, deleted_at | – | – | no | – |
| CartProduct | id, ts, deleted_at | – | – | no | – |
| Category | id, ts, deleted_at | – | name, slug, desc | no | CategoryObserver |
| CategoryFeature | id, ts | – | – | – | – |
| CategoryProduct | id, ts, deleted_at | – | – | – | – |
| CategorySize | id, ts | – | – | – | – |
| City | id, ts, deleted_at | spatial `location, area` | name | no (trait imported, unused) | – |
| Color | id, ts, deleted_at | – | name | no | ColorObserver |
| Contact | created_at, updated_at (**id not guarded**) | dates: read_at | – | no (imported, unused) | – |
| Country | id, ts, deleted_at | spatial `location, area` | name, nationality, slug, currency | no | CountryObserver |
| Coupon | id, ts, deleted_at | dates: start_at, end_at; `apply_ids => json` | – | no | CouponObserver |
| Device | id, ts | – | – | – | – |
| District | id, ts, deleted_at | spatial `location, area` | name | no | – |
| FavouriteProduct | id, ts, deleted_at | – | – | no | – |
| Feature | id, ts, deleted_at | – | name | no | – |
| FeatureValue | id, ts, deleted_at | – | value | no | – |
| LogingAction | id, ts | – | title | – | – |
| Order | id, ts, deleted_at | – | – | no | – |
| OrderCoupon / OrderItem / OrderPrice | id, ts, deleted_at | – | – | no | – |
| Permission | id, ts | – | title | – | – |
| PermissionCategory | id, ts | – | name | – | – |
| PermissionLabel | id, ts | – | name | – | – |
| Privacy | id, ts, deleted_at | – | title, desc, slug | no | PrivacyObserver |
| Product | id, ts, deleted_at | `verification_date => datetime`, `is_active => boolean` | name, desc | **yes** | ProductObserver |
| ProductDetail | id, ts, deleted_at | `features => json` | – | **yes** | – |
| ProductMedia | id, ts | – | – | **yes** | – |
| Profile | id, ts | dates: last_login_at | – | – | – |
| Provider | id, ts, deleted_at | – | – | no | ProviderObserver |
| ProviderCategory | id, ts, deleted_at | – | – | no | – |
| ProviderProduct (extends **Pivot**, `$table='provider_products'`, incrementing, timestamps) | id, ts | – | – | – | – |
| ProviderProductDetail | id, ts | – | – | – | – |
| ProviderProductRate | id, ts | – | – | – | ProviderProductRateObserver |
| RateTitle | id, ts | – | title (does **not** implement TranslatableContract, but uses the trait) | – | – |
| RejectReason | id, ts, deleted_at | – | name, desc | no | – |
| ReturnOrder | id, ts | – | – | – | ReturnOrderObserver |
| ReturnOrderItem | id, ts | – | – | – | – |
| Role | id, ts, deleted_at | – | name, desc | **yes** | – |
| Search, Setting, SocialLogin | id, ts | – | – | – | – |
| Size | id, ts, deleted_at | – | name, tag, desc | no | – |
| Slider | id, ts, deleted_at | `product_ids => json` | name, desc, slug, link_name | no | SliderObserver |
| Term | id, ts, deleted_at | – | title, desc, slug | no | TermObserver |
| UpdatePhone | id, ts, deleted_at | – | – | no | – |
| User | id, ts, deleted_at | see below | – | **no** (imported, unused) | UserObserver |
| wallet (wallets) | id, ts, deleted_at | – | – | – | – |
| walletTransaction (wallet_transactions) | id, ts, deleted_at | – | – | – | – |
| withdrawal (withdrawals) | id, ts, deleted_at | – | – | – | – |
| *Translation models (23) | id, ts (+deleted_at for Slider; PermissionTranslation and PermissionCategoryTranslation guard only `id`) | – | – | `$timestamps=false` | – |

Observers are registered **inside each model's `boot()`** (`X::observe(...)`), not in `app/Providers`. `EventServiceProvider` only maps `Registered → SendEmailVerificationNotification` and `LogActionEvent → LogActionListener`. `AppServiceProvider` and `AuthServiceProvider` contain no data-layer hooks.

### 3.1 User (most serialisation-sensitive)
- `$appends = ['avatar','image','name']`. **These appear in every `toArray()`/`toJson()` of a User**, for example any controller returning a raw model or a notification payload that embeds a user.
  - `avatar`: the `app_media` row with `option='avatar'` → `images/user/{media}`, else `asset('dashboardAssets/images/backgrounds/avatar.jpg')`. Runs 2 queries per call, so N+1.
  - `image`: the `users.image` column → `images/user/{image}`, else the same default avatar. The appended value **overrides the raw column**, so JSON `image` is always a URL.
  - `name`: alias of `full_name`.
- `$hidden = [password, remember_token, facebook_token, facebook_refresh_token, google_token, google_refresh_token]`. The token columns do not exist.
- `$casts`: email_verified_at and phone_verified_at are `datetime`; `facebook_token`, `facebook_refresh_token`, `google_token` and `google_refresh_token` are `encrypted`, but those columns are absent. `$dates = ['date_of_birth','date_of_birth_hijri']`, also absent. These are leftovers from a template.
- Mutators:
  - `password` → `bcrypt($value)`, only when truthy. Empty values do not overwrite.
  - `image` / `cover` accept an `UploadedFile`. They delete the old file and store a new one via `uploadImg($v,'user')`.
- Other accessors (not appended): `cover_image`, `is_user_deactive` (`!is_active || is_ban`), `country_name`, `city_name` (through profile).
- Scope `active()`: `is_active=1 AND is_ban=0 AND is_admin_active_user=1`.
- Relations:
  - `media` morphOne AppMedia; `devices` hasMany; `walletTransactions` hasMany(walletTransaction).
  - `country` hasOneThrough(Country via Profile: profiles.user_id → profiles.country_id); `profile` hasOne; `provider` hasOne(Provider,user_id); `providerCategory` hasOne(ProviderCategory,user_id).
  - `role` belongsTo; `wallet` hasOne; `searches` hasMany; `cart` hasOne.
  - `userOrders` hasMany(Order,user_id); `providerOrders` hasMany(Order,provider_id).
  - `providerProducts` belongsToMany(Product,'provider_products','provider_id', product_id) using ProviderProduct pivot.
  - `categories` belongsToMany(Category,'category_provider','provider_id', category_id); `ownProducts` hasMany(Product,provider_id); `social` hasOne(SocialLogin).
- `hasPermissions($route,$method)`: superadmin → true. Otherwise it checks `role->permissions` for `route_name` in `{route}.index|store|update|destroy|show|wallet`. **The `route_name` column no longer exists**, so this always returns false for non-superadmins. Authorization actually happens elsewhere (front/back route names); verify in the API analysis.
- `receivesBroadcastNotificationsOn()` → `'base8-notification.{id}'`. JWT: subject = id, no custom claims.
- `updateRequests()` is called in `Api/User/UserController` but **not defined** on User, so that is a dead or broken path.

### 3.2 Order
- `setOrderStatusTimesAttribute($value)` **appends** `$value` to the existing JSON array. On create, `['pending' => 'Y-m-d H:i']` is stored as `[{"pending":"2024-05-01 10:00"}]`.
- Every later status change calls `update([... 'status_times' => [...]])`, but **`status_times` is not a column**. Laravel 8 silently discards it, so in production `order_status_times` normally holds only the `pending` entry. A .NET port should decide whether to fix this. Frontends read this field (verify in the API analysis), so keep the JSON array-of-single-key-objects shape.
- Relations: `user`, `provider` (both User); `address`; `orderItems`; `orderCoupon` hasOne; `orderPrice` hasOne; `returnOrder` hasOne.

### 3.3 Product / ProductDetail / ProductMedia
- Product relations:
  - `media` hasMany ProductMedia; `productDetails`; `categories` (category_products); `provider` (User).
  - `categoryProducts`, `providerProducts`, `providerProductDetails`; `parent` / `children` (self); `verifiedBy`.
- Product scopes: `verified`, `pending`, `rejected`, `parentsOnly`, `childrenOnly`, `visibleToCustomers`. Helper methods: `isParent`, `isChild`, `isVerified`, `hasPendingVerification`, `getPendingChildId`, `hasChildren`.
- Product accessors (not appended):
  - `size_guide` → `images/products/{id}/{media}` where option is `size_guide`.
  - `image` → first media with option `product`, else `asset('dashboardAssets/images/elements/apple-watch.png')`.
- ProductDetail accessors:
  - `image` and `images` / `two_rand_images` → `images/products/{product_id}/{product_details_id}/{media}`. The list shape is `{1:{id,image,url},2:…}`, 1-based keys, which serialise as a JSON **object**.
  - `percentage = offer_price / price × 100`. **Division by zero when price is 0 or null.** Semantically this is the offer share, not a discount.
  - `price_after = price − price×percentage/100`, which reduces to `price − offer_price`. Inconsistent with the provider-side `price_after` = offer price. Treat it as a bug to preserve or decide on.
- ProductDetail relations: `product`, `color`, `size`, `media` hasMany(ProductMedia,'product_details_id').
- Soft deletes on Product, ProductDetail and ProductMedia mean every read must filter `deleted_at IS NULL`. In EF, use a global query filter.

### 3.4 ProviderProduct / ProviderProductDetail / ProviderProductRate
- ProviderProduct (Pivot) relations: `providerProductDetails`, `product`, `provider` (User), `orderItems`.
- ProviderProductDetail relations: `productDetail`, `product`, `providerProduct`, `rates`, `OrderItems`, `favouriteProducts`. Accessor `price_after_data` = `price_after` or null. This is what checkout uses as the offer price.
- ProviderProductRate relations: `rateTitle`, `user`, `provider`, `order`, `providerProductDetail`, `media` morphMany AppMedia. Accessors: `image` and `images` (`images/provider_product_rates/`).

### 3.5 Other models: relations and accessors
- **Cart:**
  - `cartProducts`, `provider`, `user`.
  - accessor `total_price` = sum of `cartProducts.total_price`.
  - `CartProduct::getTotalPriceAttribute` uses `$this->productDetail->price`, but **the `productDetail` relation does not exist on CartProduct**, so any use throws.
  - CartProduct relations: `cart`, `providerProductDetail`, `providerProduct`.
- **Category:**
  - Relations: `media` morphOne; `children` / `parent`; `product` belongsToMany via category_products; `products` hasMany CategoryProduct; `features`; `sizes`.
  - `providers` = `belongsToMany(User,'category_provider','provider_id')`. **The key order is wrong**: the related key defaults to `user_id`, which does not exist. The correct form is `('category_id','provider_id')`.
  - Accessor `image` → `images/categories/` or `dashboardAssets/images/banner/banner-2.jpg`.
- **CategoryProduct:** `category`, `product`, and `providerProduct` = belongsTo(ProviderProduct,'product_id'). **That last one is semantically wrong**: it joins on product id, not provider_product id.
- **City / Country / District (spatial):**
  - Setter `area` takes `[{lat,lng},…]` and builds a closed `Polygon(LineString(points + first))`, using grimzy `Point(lat,lng)` (stored as WKT `lng lat`).
  - Getter `area` returns `[{lat,lng},…]` including the closing point.
  - `$spatialFields` lists `location`, which is not spatial (districts.location is varchar; there is no location column on countries or cities).
  - City relations: `country`, `users` / `clients` (hasManyThrough Profile; clients filters `user_type='client'`), `districts`.
  - Country relations: `cities`. `users` = hasManyThrough(User,Profile) with **default keys**, which are wrong (`users.profile_id` does not exist). Accessor `image` → `images/country/` or a default cover.
  - District relation: `city`.
- **Color:** accessor `image` → `images/colors/` (null if none); `media` morphOne.
- **Contact:**
  - Mutators override user-supplied values with the authenticated API user's data. `user_id` is set only when logged in, otherwise ignored. `full_name`, `email`, `phone` and `content` are force-filled from `auth('api')`.
  - Scopes: `published`, `readMessages`, `unReadMessages`.
  - Accessor `image` → user avatar or a default.
  - Relation `replies` → `ContactReply` **class does not exist**.
- **Coupon:** accessor `image` → `images/coupons/`; `media` morphOne.
- **Device:** `user`.
- **FavouriteProduct:** `providerProductDetail`.
- **Feature / FeatureValue:** `values`, `categories` / `feature`.
- **LogingAction:** `user`.
- **OrderCoupon:** `user`, `order`, `coupon`, `orderPrice`. **OrderItem:** `order`, `providerProductDetail`. **OrderPrice:** `order`.
- **Permission:** `roles` (withTimestamps), `permissionCategory`. **PermissionCategory:** `permissionLabel`, `permissions`. **Role:** `users`, `permissions` (withTimestamps).
- **About / Term / Privacy / Slider:**
  - `media` morphOne.
  - Accessor `images` → `{locale: url}` map over media `option`.
  - Accessor `image` → media where `option = app()->getLocale()`, so the **image is chosen per request locale**. Folders: `images/abouts|terms|privacies|sliders/`. The slider default is `dashboardAssets/global/images/cover/consult-cover2.jpg`; the others default to null.
  - Slider relations: `category`, `provider` (User).
- **Profile:** `user`, `creator` (added_by_id), `city`, `country`.
- **Provider:** accessor `image` → `images/providers/` or the default avatar. Relations: `media`, `user`, `providerCategory` hasMany, `country`, `city`, `district`, `products` hasMany(Product) with the **default FK `provider_id` that points to users.id, not providers.id**, which is a mismatch.
- **ProviderCategory:** `catgeory` (typo), `provider`.
- **RejectReason:** `category`.
- **ReturnOrder:** `order`, `returnItems`, `media` morphMany; accessors `image` and `images` (`images/return_orders/`). **ReturnOrderItem:** `returnOrder`, `item` (OrderItem).
- **Search:** `user`.
- **Size:** `categories`, `categorySizes`.
- **walletTransaction:**
  - accessor `model_data` → `{key:'user', key_data: SimpleUserResource(auth user)}`. It depends on the auth context and is not appended.
  - `order()` refers to a non-existent `order_id`.
- **withdrawal:** `user`.

### 3.6 Observer side effects (all read `request()` directly, so they are coupled to HTTP input)
| Observer | Event | Effect |
|---|---|---|
| AboutObserver, TermObserver, PrivacyObserver, SliderObserver | saved | For each locale (`ar`,`en`), if the request has `{locale}.image`: delete the existing app_media row with `option=locale` and its file, upload to `images/{abouts\|terms\|privacies\|sliders}/`, then create app_media `{media_type:'image', option:locale}`. |
| same | deleted | Delete all media files and rows for the entity. |
| CategoryObserver, ColorObserver, CountryObserver, CouponObserver, ProviderObserver | saved | If `request()->hasFile('image')`: delete the old image row/file (calls `$image->delete()` twice), upload to `images/{categories\|colors\|country\|coupons\|providers}/`, then create app_media `{media_type:'image'}`. |
| same | deleted | Delete the image file and row. Because these models are not SoftDeletes, deletion is a **hard** delete of the media. |
| ProductObserver | saved | `size_guide` file → replace the `option='size_guide'` ProductMedia. `request()->images[]` → **append** new ProductMedia `option='product'` (old images are never removed). Path: `images/products/{product_id}/`. |
| ProductObserver | deleted (fires on **soft** delete) | Removes size_guide and product media. It deletes the size_guide file at the **wrong path** (`images/products/{media}`, missing the id), and the ProductMedia rows are only soft-deleted. |
| ProviderProductRateObserver | saved | `request()->images[]` → app_media rows on the rate (`images/provider_product_rates/`). |
| ReturnOrderObserver | created | Uploads `images[]` to `images/return_orders/`. **Creates `return_order_items`** from `request()->items[{id,quantity}]` with `returned_price = order_items.price × quantity` and **no quantity validation** (the check is commented out). This is business logic hidden in an observer. |
| UserObserver | saved | `avatar` file → replace the app_media `option='avatar'` row (`images/user/`). `health_certificate` (pdf → `files/user/`, `media_type='file'`; image → `images/user/`). Replacement deletes the user's *first* media row regardless of its option, which is a bug. |
| UserObserver | `delete()` | **Never fires**: the method name should be `deleted`. |

---

## 4. Enumerations / status values

| Column | Values and meaning | Source |
|---|---|---|
| users.user_type | `superadmin` (bypasses RBAC), `admin` (dashboard staff, uses role), `client` (customer app), `provider` (seller, provider dashboard). Template leftovers referenced in code: `driver`, `consultant`. Can be NULL. S-ACCT plans to add `accountant`. | migration comment, controllers, seeder |
| users.gender | male, female | enum |
| users.locale | ar, en (default en) | validation |
| users.register_complete_step | 1 = initial (driver flow uses 1) | AuthController |
| orders.status | `pending` (placed) → `preparing` (provider accepted) → `exit_from_the_store` → `in_the_way` → `delivered` (also sets is_payment=paid) → `finished`. Terminal states: `client_cancel` (only from pending), `provider_reject` (from pending), `provider_cancel` (from preparing). Customer-app list filters also use the virtual keys `canceled` and `returned`, which are not stored values. | Provider/Client OrderController |
| orders.is_payment | `not_paid` (default), `paid` | |
| orders.pay_type | `wallet`, `card`, `cash` | OrderRequest |
| orders.order_status_times | JSON array of `{status: "Y-m-d H:i"}` | Order mutator |
| return_order_items.status | pending, accepted, rejected | enum |
| withdrawals.status | pending (default), accepted, rejected | comment + WithdrawalController |
| wallet_transactions.type | `charge` (credit), `withdrawal` (debit); the comment also mentions `buying` | controllers, WalletChargeRequest |
| products.verification_status | pending, verified, rejected | enum |
| coupons.discount_type | value, percentage | CouponRequest |
| coupons.apply_coupon_on | all, special_products, special_categories (the request code also mentions except_products / except_categories) | CouponRequest |
| coupons.addtion_options | free_shipping | CouponRequest |
| sliders.type | provider, category | enum |
| reject_reasons.type | client, provider | comment |
| devices.type | ios, android, huawei | enum |
| social_logins.provider_type | facebook, twitter, google, apple | enum |
| countries.continent | africa, europe, asia (default), south_america, north_america, australia | enum |
| app_media.media_type | image, file (comment also lists video, audio, location) | observers |
| app_media.option | `avatar`, `health_certificate` (User); `ar` / `en` (About/Term/Privacy/Slider per-locale image); NULL (single image) | observers |
| product_media.option | product, product_detail, size_guide | controllers/observer |
| product_media.media_type | image (video per comment) | |
| provider_product_rates.rate / emoji | 1–5 | validation |
| *_translations.locale | ar, en | config/translatable |
| notifications.type | Notification class FQCN | Laravel |

**Settings keys** read via `setting()`: use_sms_service, sms_provider, verification_type, max_charge, min_provider_wallet, shipping_on, shipping_price, total_product_for_discount_shipping, app_percentage (fallback 15), vat_percentage, tax, allowed_days_for_return, amount_of_on_account_for_user, register_in_elm, logo (file name, resolved as `images/setting/{value}`), project_name (fallback 'Alamyia'), phones (JSON array; `setting('phone')` returns the first element), email, whatsapp, twitter, instagram, facebook, youtube, tik_tok, snapchat, pinterest, ios_link, android_link, lat, lng, description_location, url_echo, echo_app_id, echo_auth_key. `setting()` returns `false` when a key is missing.

---

## 5. Seed / reference data
- `DatabaseSeeder` creates one user: `full_name='admin'`, `phone='123456781'`, `email='admin@info.com'`, `is_active=1`, `is_ban=0`, `user_type='superadmin'`, `gender='male'`, `password=<seeder default, redacted>` (hashed by the mutator), and a random `email_verified_at` 1–6 days in the future.
- `UserFactory` is **stale**. It writes `name`, which is not a column (the real column is `full_name`), plus `email`, `email_verified_at`, a bcrypt hash of "password", and `remember_token`. `unverified()` state is also defined. It is unusable as-is.
- There are **no seeders** for countries, cities, roles, permissions, permission labels/categories, settings, rate titles or reject reasons. This reference data exists **only in the production DB** and must be exported from there. The permission tree in particular drives the admin sidebar (`show_in_side_bar`, `front_route_name`, `icon`).
- Data migrations: `2025_06_29_032100` marks all products verified, and the db-script described in §1.4 deletes all children and verifies the rest.

---

## 6. Data-quality and schema-design issues, compatibility constraints, migration approach

### 6.1 Issues to fix in the .NET schema
1. **Charset / strictness:** utf8mb3 plus `strict=false`. The target should use utf8mb4 (or SQL Server nvarchar). Expect silently truncated strings, `0000-00-00 00:00:00` timestamps and empty-string enum values in legacy data. Sanitise them during ETL.
2. **Money stored as floating point** (`double`, `double(8,2)`, `float`) everywhere: prices, wallet balance, order totals. Use `decimal(18,2)` (and `decimal(5,2)` for percentages). `double(8,2)` on order_prices/returns caps at 999,999.99. `withdrawals.amount` is a **varchar**. `quantity` is a double although it is semantically an integer.
3. **Missing unique constraints** that the code assumes: users.email and users.phone (validated, soft-delete aware), products.code, coupons.code, settings.key, wallets.user_id, profiles.user_id, providers.user_id, provider_products(provider_id, product_id), category_provider(category_id, provider_id), category_sizes, permission_role, favourite_products(user/guest, detail), feature_translations(feature_id, locale), feature_value_translations(…, locale). **Check for duplicates in production before adding them.**
4. **Soft-delete columns are not honoured**: about 27 tables have `deleted_at` but their models lack `SoftDeletes`, so rows are hard-deleted and `deleted_at` is always NULL. Only Product, ProductDetail, ProductMedia and Role are really soft-deleted. Validation rules nevertheless filter `deleted_at IS NULL`, so behaviour is consistent either way. In EF, use global query filters only on the four real soft-delete entities. Keep the column elsewhere, or drop it after verifying it is all NULL.
5. **Provider identity split:** `orders.provider_id`, `carts.provider_id`, `cart_products.provider_id`, `products.provider_id`, `provider_products.provider_id`, `provider_product_details.provider_id`, `sliders.provider_id`, `category_provider.provider_id` and `provider_product_rates.provider_id` all reference **users.id**. Only `provider_categories.provider_id` references **providers.id**. `Provider::products()` incorrectly assumes `products.provider_id = providers.id`. Standardise on `users.id` (as the data already is) and model `Provider` as a 1:1 extension of User.
6. **Denormalised / redundant keys:** `provider_product_details.product_id` and `provider_id` duplicate `provider_products`; `cart_products.provider_product_id` duplicates the detail's parent; `order_items.provider_product_id` duplicates the same. Two provider↔category link tables (`provider_categories` legacy, `category_provider` V2). Keep them for compatibility but treat them as derived.
7. **Snapshot columns unused or inconsistent:** `orders.user_data`, `provider_data`, `order_items.*_data` and `order_coupons.coupon_data` are text columns that are mostly NULL. `address_data` holds free client JSON. `product_details.color_data`/`size_data` hold JSON snapshots from `toJson()` (they include `translations` and the image accessor is not included). Migrate as-is (JSON / text).
8. **Polymorphic tables:** `app_media` (12 owner types) and `notifications` use FQCN type strings with no FK. In .NET either keep a discriminator column with the **same string values** or split into per-owner media tables and map during ETL. Orphans are likely, because observers delete inconsistently and user hard-deletes do not clean media. Clean them during ETL.
9. **Dangerous cascades:** deleting a city or country **cascades to addresses**. `wallet_transactions.added_by` and `withdrawals.admin_id` **CASCADE**, so deleting an admin deletes ledger rows and payout records. `sliders.provider_id` and `products.provider_id` cascade from users. Deleting a category cascades to its sub-categories and to category_products. `AuthController` hard-deletes users (`forceDelete`), which cascades devices, addresses, wallets and wallet_transactions, while orders are set NULL. Use RESTRICT or soft delete for financial and audit data in .NET.
10. **Stock is a double unsigned** and is decremented without locking or row versioning. Add concurrency tokens in EF.
11. **Lat/lng stored as `float(8,4)`** in profiles, addresses and providers (about 11 m precision); districts use `double`. Polygons (`countries/cities/districts.area`) need NetTopologySuite (MySQL `polygon`, SRID 0, axis order lng/lat in WKT).
12. **Odd naming kept for compatibility:** `orders.transactionId` (camelCase), `coupons.addtion_options`, `loging_actions`, `product_media.product_details_id`, model classes `wallet`, `walletTransaction` and `withdrawal` (lowercase). The table names themselves are standard.
13. **Broken or dead code paths in the model layer:** `User::hasPermissions` (dropped `route_name`), `User::updateRequests`, `Contact::replies` (no class), `CartProduct::total_price`, `Category::providers` keys, `Country::users` keys, `CategoryProduct::providerProduct`, `walletTransaction::order`, `UserObserver::delete`, `ProductObserver` size-guide path, the `status_times` silent drop, `ProductDetail::percentage` division by zero, and fake casts on User for columns that do not exist. Each needs a decision: reproduce the observable behaviour or fix it, and record the choice.
14. `products.parent_id` carries a redundant secondary index. `orders.match_order_code`, `orders.status`, `orders.user_id+status`, `provider_products.product_id` and `searches.user_id` should be indexed for the queries in use.
15. `sliders.type` NOT NULL without a default. `permissions.permission_category_id` NOT NULL (added to a populated table). `product_translations.desc varchar(255)` truncates long descriptions. Use `text` / `nvarchar(max)` in .NET.

### 6.2 What must stay identical (frontends cannot change)
- **IDs**: keep all primary-key values, because frontends and deep links hold them. Use identity insert during ETL, then reseed.
- **Enum string values** in §4, exactly as stored (`exit_from_the_store`, `not_paid`, `client_cancel`, and so on). Map them in EF as string conversions, not ints, unless the API layer converts.
- **JSON shapes** emitted from the data layer: User's appended `avatar`/`image`/`name`; `area` as `[{lat,lng}]` including the closing point; `images` maps keyed by locale (`{"ar":url,"en":url}`); ProductDetail `images` as a 1-based **object**; `order_status_times` as an array of single-key objects; `apply_ids`/`product_ids`/`features` as JSON arrays; `bank_data` (stored either as a JSON-encoded string inside a JSON column (WithdrawalController double-encodes) or as raw JSON); the translatable flattening (current-locale `name`/`desc` at the top level plus an optional `translations[]`).
- **Locale-driven behaviour**: translated attributes and per-locale images resolve from the request locale (`Accept-Language` / app locale), with **no fallback** (`use_fallback=false`), so a missing translation yields `null`.
- **File URL scheme**: `{disk base}/images/{folder}/{file}` with the same folder names (`user`, `categories`, `country`, `colors`, `coupons`, `providers`, `abouts`, `terms`, `privacies`, `sliders`, `setting`, `products/{productId}[/{detailId}]`, `provider_product_rates`, `return_orders`, `files/user`) and the same default placeholder asset paths (`dashboardAssets/images/backgrounds/avatar.jpg`, and the others listed above). The physical files must be migrated to the same relative paths.
- **Monetary rounding / semantics** of `price_after`, `percentage`, `app_percentage` (default 15) and shipping: reproduce the current arithmetic first, then fix behind tests.
- **Default values** that clients rely on: `is_allow_notification=1`, `users.locale='en'`, `is_active` defaults, `verification_status='pending'` for new provider products.
- **Polymorphic type strings** if the `app_media` / `notifications` tables are kept, because notifications `data` is read by the apps.

### 6.3 Recommended data-migration approach
1. **Freeze the reference schema:** take `SHOW CREATE TABLE` for all 79 tables from **production**, not from the migrations, and diff it against §1. Hotfixes may have been applied manually, as the db-scripts folder shows. Also check `migrations` table rows, `explicit_defaults_for_timestamp`, and the actual charset per column.
2. **Profile the data** before designing constraints: duplicates for every planned unique key (§6.1-3), orphan FKs (app_media, notifications, provider_categories), zero dates, empty-string enums, negative stock, NULL `price`, and child products left over after the 2025-06 script.
3. **Design the EF Core model** as a *compatible superset*: same table and column names, mapped via `ToTable`/`HasColumnName` with snake_case naming. Use `decimal` money, plus new unique indexes and RESTRICT FKs where safe. Keep the Laravel `id` values. Implement translations as owned `*_translations` tables (keep the schema) instead of JSON columns, so the ETL is 1:1.
4. **ETL** (idempotent scripts or a .NET console job): lookup / reference tables → users/profiles/providers → geography → catalogue → provider listings → carts/favourites → orders and children → wallet ledger → media/notifications. Transform as you go: double→decimal (round to 2 dp), utf8mb3→utf8mb4, zero-date→NULL, `withdrawals.amount` varchar→decimal (log values that fail to parse), JSON text columns validated. Reseed identity columns after the load.
5. **Reconcile**: row counts per table, sums of `wallets.balance` versus the last `balance_after` per wallet, sums of order totals, and FK integrity. Then **shadow-read** by running the .NET API against the migrated DB and diffing JSON responses with Laravel for the same requests. This catches lost appends, locale and image URL differences.
6. **Cutover**: a short write freeze, a final delta load (keyed on `updated_at`, plus hard-delete detection by id diff, because most tables hard-delete), and a DNS/API switch. Keep the Laravel DB read-only for rollback. Move the storage files (`images/**`, `files/**`) without renaming.
7. Do **not** depend on the Laravel `jobs` / `failed_jobs` / `password_resets` tables in .NET. Drain the queue before cutover. Laravel bcrypt `$2y$` hashes must be verifiable by the .NET hasher (for example BCrypt.Net, which accepts `$2y$`).

---

## 7. Files read (line counts from `wc -l`)

### database/migrations (84 files, 3,329 lines)
| File | Lines |
|---|---|
| 2014_10_12_000000_create_users_table.php | 59 |
| 2014_10_12_100000_create_password_resets_table.php | 32 |
| 2019_08_19_000000_create_failed_jobs_table.php | 36 |
| 2020_02_05_171011_create_app_media_table.php | 36 |
| 2020_02_05_171023_create_settings_table.php | 33 |
| 2020_02_05_171147_create_countries_table.php | 53 |
| 2020_02_05_171153_create_cities_table.php | 51 |
| 2020_02_05_171157_create_profiles_table.php | 49 |
| 2020_05_12_142606_create_notifications_table.php | 35 |
| 2020_05_13_014309_create_devices_table.php | 35 |
| 2021_03_30_101816_create_roles_table.php | 45 |
| 2021_03_30_173134_add_role_id_to_users_table.php | 34 |
| 2021_03_30_173135_create_permissions_table.php | 44 |
| 2021_10_20_115430_create_contacts_table.php | 43 |
| 2022_03_01_121050_create_loging_actions_table.php | 43 |
| 2022_03_02_093142_create_jobs_table.php | 36 |
| 2022_06_12_074053_add_locale_to_users.php | 32 |
| 2022_12_08_094253_create_addresses_table.php | 48 |
| 2022_12_11_142807_create_terms_table.php | 46 |
| 2022_12_11_145225_create_abouts_table.php | 46 |
| 2022_12_12_102132_create_privacies_table.php | 46 |
| 2022_12_12_131705_create_reject_reasons_table.php | 44 |
| 2022_12_12_133811_create_districts_table.php | 53 |
| 2022_12_25_102110_create_categories_table.php | 52 |
| 2022_12_27_090238_create_providers_table.php | 53 |
| 2022_12_27_103331_create_provider_categories_table.php | 42 |
| 2022_12_27_114004_create_update_phones_table.php | 37 |
| 2023_01_04_103833_add_category_id_to_reject_reasons.php | 33 |
| 2023_01_05_131110_create_colors_table.php | 44 |
| 2023_01_05_140508_create_sizes_table.php | 45 |
| 2023_01_05_141109_create_category_sizes_table.php | 34 |
| 2023_01_09_102006_create_features_table.php | 43 |
| 2023_01_09_102029_create_feature_values_table.php | 41 |
| 2023_01_09_102049_create_category_features_table.php | 34 |
| 2023_01_10_085138_create_products_table.php | 50 |
| 2023_01_10_085229_create_product_details_table.php | 43 |
| 2023_01_10_090559_create_category_products_table.php | 34 |
| 2023_01_12_093025_create_product_media_table.php | 39 |
| 2023_01_12_105835_create_provider_products_table.php | 38 |
| 2023_01_12_105857_create_provider_product_details_table.php | 42 |
| 2023_01_16_131156_create_wallets_table.php | 33 |
| 2023_01_16_131222_create_wallet_transactions_table.php | 41 |
| 2023_01_16_131306_create_withdrawals_table.php | 42 |
| 2023_01_17_094945_add_columns_to_categories.php | 34 |
| 2023_01_19_090420_create_sliders_table.php | 49 |
| 2023_01_22_090923_create_favourite_products_table.php | 39 |
| 2023_01_23_101202_create_coupons_table.php | 46 |
| 2023_01_23_111736_create_carts_table.php | 37 |
| 2023_01_23_111749_create_cart_products_table.php | 39 |
| 2023_01_27_100717_add_percentage_to_provider_product_details.php | 34 |
| 2023_02_19_132702_create_orders_table.php | 54 |
| 2023_02_19_132724_create_order_items_table.php | 46 |
| 2023_02_19_132750_create_order_prices_table.php | 43 |
| 2023_02_19_132829_create_order_coupons_table.php | 43 |
| 2023_03_06_075251_create_rate_titles_table.php | 40 |
| 2023_03_06_075900_create_provider_product_rates_table.php | 44 |
| 2023_03_07_135815_add_item_returned_to_orders_table.php | 32 |
| 2023_03_07_140314_add_item_returned_to_order_items_table.php | 38 |
| 2023_03_07_141718_add_returned_price_to_order_prices_table.php | 34 |
| 2023_03_07_150022_create_return_orders_table.php | 36 |
| 2023_03_07_150440_create_return_order_items_table.php | 39 |
| 2023_03_15_135437_add_reject_reason_id_to_orders_table.php | 33 |
| 2023_04_26_105839_add_translation_to_permissions_table.php | 50 |
| 2023_04_26_105952_drop_route_name_from_permissions_table.php | 32 |
| 2023_04_26_110814_create_permission_labels_table.php | 42 |
| 2023_04_26_110939_create_permission_categories_table.php | 44 |
| 2023_04_26_111219_add_permission_category_id_to_permissions_table.php | 32 |
| 2023_04_27_141942_create_social_logins_table.php | 34 |
| 2023_05_02_080400_drop_is_allow_notification_from_profiles_table.php | 32 |
| 2023_05_02_080459_add_is_allow_notification_to_profiles_table.php | 32 |
| 2023_05_03_124600_create_searches_table.php | 33 |
| 2023_05_07_115744_add_user_id_to_searches_table.php | 33 |
| 2023_05_31_085400_add_provider_id_to_sliders_table.php | 33 |
| 2023_05_31_104315_add_type_to_sliders_table.php | 32 |
| 2024_01_16_090538_add_provider_id_to_products.php | 33 |
| 2024_01_21_131243_create_category_provider_table.php | 32 |
| 2024_01_23_111342_add_offer_price_to_product_details_table.php | 32 |
| 2025_02_19_130033_add_limit_num_to_products_table.php | 32 |
| 2025_03_16_144904_add_provider_id_to_cart_products_table.php | 32 |
| 2025_03_17_111204_add_match_order_code_to_orders_table.php | 32 |
| 2025_06_29_031900_add_parent_id_to_products_table.php | 35 |
| 2025_06_29_032041_add_verification_fields_to_products_table.php | 47 |
| 2025_06_29_032100_update_existing_products_to_verified.php | 34 |
| 2025_07_01_172826_add_limit_num_to_product_details_table.php | 32 |

### database/factories, database/seeders, db-scripts
| File | Lines |
|---|---|
| database/factories/UserFactory.php | 47 |
| database/seeders/DatabaseSeeder.php | 33 |
| db-scripts/phase2-sprint1-feature/remove_children_and_verify_all.sql | 47 |

### app/Models (73 files, 2,444 lines)
About 45 · AboutTranslation 12 · Address 26 · AppMedia 15 · Cart 30 · CartProduct 31 · Category 74 · CategoryFeature 11 · CategoryProduct 27 · CategorySize 11 · CategoryTranslation 12 · City 71 · CityTranslation 11 · Color 35 · ColorTranslation 12 · Contact 112 · Country 81 · CountryTranslation 11 · Coupon 36 · Device 15 · District 56 · DistrictTranslation 12 · FavouriteProduct 16 · Feature 26 · FeatureTranslation 13 · FeatureValue 21 · FeatureValueTranslation 13 · LogingAction 20 · LogingActionTranslation 10 · Order 45 · OrderCoupon 27 · OrderItem 19 · OrderPrice 15 · Permission 25 · PermissionCategory 25 · PermissionCategoryTranslation 14 · PermissionLabel 16 · PermissionLabelTranslation 13 · PermissionTranslation 13 · Privacy 45 · PrivacyTranslation 12 · Product 181 · ProductDetail 92 · ProductMedia 17 · ProductTranslation 12 · Profile 33 · Provider 64 · ProviderCategory 21 · ProviderProduct 41 · ProviderProductDetail 49 · ProviderProductRate 71 · RateTitle 17 · RateTitleTranslation 14 · RejectReason 20 · RejectReasonTranslation 12 · ReturnOrder 57 · ReturnOrderItem 26 · Role 25 · RoleTranslation 11 · Search 15 · Setting 10 · Size 25 · SizeTranslation 12 · Slider 59 · SliderTranslation 12 · SocialLogin 12 · Term 46 · TermTranslation 12 · UpdatePhone 11 · User 269 · wallet 11 · walletTransaction 37 · withdrawal 16

### app/Observers (13 files, 648 lines)
AboutObserver 48 · CategoryObserver 43 · ColorObserver 42 · CountryObserver 59 · CouponObserver 43 · PrivacyObserver 48 · ProductObserver 76 · ProviderObserver 43 · ProviderProductRateObserver 26 · ReturnOrderObserver 36 · SliderObserver 48 · TermObserver 48 · UserObserver 88

### app/Providers (233 lines)
AppServiceProvider 41 · AuthServiceProvider 30 · BroadcastServiceProvider 29 (not data-related; listed by `wc` only) · EventServiceProvider 36 · RouteServiceProvider 97 (not data-related; listed by `wc` only)

### Supporting files consulted (excerpts, for enums and behaviour)
`config/translatable.php`, `config/database.php`, `app/Http/helpers.php` (setting(), uploadImg(), public_storage_url()), `app/Traits/OrderOperation.php` (checkout), `app/Services/ProductVerificationService.php` (outline), Client/Provider `OrderController`, `ReturnOrderController`, Wallet/Withdrawal controllers, `CouponRequest`, `OwnProductsController` (V2), and form-request `in:` rules.

> Reading note: migrations, models, observers, the factory and the seeder were read in full, with blank lines, `<?php`, `use Illuminate…` imports and the standard Laravel docblock boilerplate lines filtered from the terminal output. The SQL script was read verbatim.
