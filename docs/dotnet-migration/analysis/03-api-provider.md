# 03 — Provider-facing API: exact wire contract (Laravel → .NET)

Scope: every route registered from `routes/api/provider.php` (prefix `api/provider`) and `routes/api/v2/provider.php` (prefix `api/v2/provider`). These are consumed by the Vue Provider portal (and possibly the Flutter app). HARD RULE for the port: no client change, so every quirk below is part of the contract unless explicitly marked "bug — safe to fix" (and even then, fix only if no client can observe it).

Evidence basis:
- Every listed controller, FormRequest, Resource, model, observer, trait, service, helper and route file was read in full (see Appendix A).
- `php artisan route:list --json` was run to confirm the final route table (78 provider routes: 73 v1 + 5 v2).
- Read-only probes were run through the real HTTP kernel (tinker, local DB, `APP_DEBUG=true`) for `GET profile|home|orders|wallet_transations|notifications|countries|contact|reject_reasons`, unauthenticated/invalid-token calls, 404 path, and validation failures. Mass-assignment behaviour was checked with in-memory `fill()`; one `User::create` was run inside a transaction that was rolled back. No project file was modified.
- Local DB has 1 provider (user id 2), no orders, no settings rows. Production data/schema may differ; see §6 Unresolved.

Framework facts that drive the wire format: Laravel `v8.83.29`, PHP 8.2, `tymon/jwt-auth dev-develop`, `astrotomic/laravel-translatable v11.12.1`, Carbon `2.73.0`, MySQL with `'strict' => false` (sql_mode = `NO_ENGINE_SUBSTITUTION`, so no `ONLY_FULL_GROUP_BY`, and NOT NULL columns silently get `''`/0 on insert).

---

## 1. Endpoint summary table

Global middleware (every request): `TrustProxies`, `HandleCors` (paths `api/*`, all origins/methods/headers, no credentials), `PreventRequestsDuringMaintenance`, `ValidatePostSize`, `TrimStrings` (except `password`, `password_confirmation`, `current_password`), `ConvertEmptyStringsToNull`.
Group `api`: `throttle:api` (60 req/min keyed by user id or IP) + `SubstituteBindings`. Every provider route also has `setLocale`.
"auth" column: `auth:api` = JWT guard required (route-level). "opt" = no middleware, but the controller reads `auth('api')->user()` if a Bearer token is sent (it crashes or behaves differently without one).
No route uses `ProviderMiddleware` — **any authenticated user type (client, admin, provider) can call every provider endpoint**.

| # | Method | Full URL | Route name | Auth | Controller@method | Ver |
|---|---|---|---|---|---|---|
| E01 | POST | /api/provider/first_step_for_register | – | none | Api\Provider\Auth\AuthController@firstStepForRegister | v1 |
| E02 | POST | /api/provider/edit_number | – | none | AuthController@editNumber | v1 |
| E03 | POST | /api/provider/verify | – | none | AuthController@verify | v1 |
| E04 | POST | /api/provider/resend_code | – | none | AuthController@resendCode | v1 |
| E05 | POST | /api/provider/login | – | none | AuthController@login | v1 |
| E06 | POST | /api/provider/forgot_password | – | none | AuthController@forgotPassword | v1 |
| E07 | POST | /api/provider/check_code | – | none | AuthController@checkCode | v1 |
| E08 | POST | /api/provider/reset_password | – | none | AuthController@resetPassword | v1 |
| E09 | POST | /api/provider/second_step_for_register | – | auth:api (+ctor) | AuthController@secondStepForRegister | v1 |
| E10 | POST | /api/provider/logout | – | auth:api (+ctor) | AuthController@logout | v1 |
| E11 | POST | /api/provider/update_lang | – | auth:api | Api\Provider\User\UserController@updateLang | v1 |
| E12 | POST | /api/provider/is_allow_notification | – | auth:api | UserController@isNotification | v1 |
| E13 | DELETE | /api/provider/delete_my_account | – | auth:api | UserController@deleteMyAccount | v1 |
| E14 | GET | /api/provider/count_of_values | – | auth:api | UserController@countValues | v1 |
| E15 | GET | /api/provider/profile | – | auth:api | UserController@profile | v1 |
| E16 | POST | /api/provider/profile | – | auth:api | UserController@updateProfile | v1 |
| E17 | POST | /api/provider/edit_password | – | auth:api | UserController@editPassword (registered twice, same handler) | v1 |
| E18 | POST | /api/provider/add_phone | – | auth:api | UserController@addPhone | v1 |
| E19 | POST | /api/provider/verify_phone | – | auth:api | UserController@verifyPhone | v1 |
| E20 | GET | /api/provider/provider_data | – | auth:api | UserController@provider | v1 |
| E21 | POST | /api/provider/provider_data | – | auth:api | UserController@updateProviderData | v1 |
| E22 | GET | /api/provider/home | – | auth:api | Api\Provider\Home\HomeController@index | v1 |
| E23 | GET | /api/provider/product_categories | – | auth:api | Api\Provider\Category\CategoryController@index | v1 |
| E24 | GET | /api/provider/category_tree | – | auth:api | Category\CategoryController@categoryTree | v1 |
| E25 | DELETE | /api/provider/product_detail/{id} | – | auth:api | Api\Provider\Product\ProductController@deleteProductDetail | v1 |
| E26 | DELETE | /api/provider/products/images/{image} | – | auth:api | ProductController@deleteProductDetailsImage | v1 |
| E27 | GET | /api/provider/products | products.index | auth:api | ProductController@index | v1 |
| E28 | POST | /api/provider/products | products.store | auth:api | ProductController@store | v1 |
| E29 | GET | /api/provider/products/{product} | products.show | auth:api | ProductController@show | v1 |
| E30 | PUT/PATCH | /api/provider/products/{product} | products.update | auth:api | ProductController@update | v1 |
| E31 | DELETE | /api/provider/products/{product} | products.destroy | auth:api | ProductController@destroy | v1 |
| E32 | GET | /api/provider/own_products | own_products.index | auth:api | Product\OwnProductsController@index | v1 |
| E33 | POST | /api/provider/own_products | own_products.store | auth:api | OwnProductsController@store | v1 |
| E34 | GET | /api/provider/own_products/{own_product} | own_products.show | auth:api | OwnProductsController@show | v1 |
| E35 | PUT/PATCH | /api/provider/own_products/{own_product} | own_products.update | auth:api | OwnProductsController@update | v1 |
| E36 | DELETE | /api/provider/own_products/{own_product} | own_products.destroy | auth:api | OwnProductsController@destroy | v1 |
| E37 | GET | /api/provider/orders | orders.index | auth:api | Api\Provider\Order\OrderController@index | v1 |
| E38 | POST | /api/provider/orders | orders.store | auth:api | OrderController@store — **method does not exist → 500** | v1 |
| E39 | GET | /api/provider/orders/{order} | orders.show | auth:api | OrderController@show | v1 |
| E40 | PUT/PATCH | /api/provider/orders/{order} | orders.update | auth:api | OrderController@update — **does not exist → 500** | v1 |
| E41 | DELETE | /api/provider/orders/{order} | orders.destroy | auth:api | OrderController@destroy — **does not exist → 500** | v1 |
| E42 | POST | /api/provider/change_status/{order_id} | – | auth:api | OrderController@changeStatus | v1 |
| E43 | POST | /api/provider/change_return_status/{item_id} | – | auth:api | Order\ReturnOrderController@changeStatus | v1 |
| E44 | GET | /api/provider/return_orders | – | auth:api | ReturnOrderController@index | v1 |
| E45 | GET | /api/provider/return_orders/{id} | – | auth:api | ReturnOrderController@show — **does not exist → 500** | v1 |
| E46 | POST | /api/provider/delete_return_order/{id} | – | auth:api | ReturnOrderController@delete — **does not exist → 500** | v1 |
| E47 | GET | /api/provider/wallet_transations | – | auth:api | Api\Provider\Wallet\WalletController@index | v1 |
| E48 | GET | /api/provider/all_transations | – | auth:api | WalletController@transactions | v1 |
| E49 | POST | /api/provider/charge | – | auth:api | WalletController@charge | v1 |
| E50 | POST | /api/provider/withdrawals | – | auth:api | WalletController@cacheOutRequest | v1 |
| E51 | GET | /api/provider/my_rates | – | auth:api | Api\Provider\Rate\RateController@index | v1 |
| E52 | DELETE | /api/provider/delete_all_notifications | – | auth:api | Api\Provider\Notification\NotificationController@delete_all_notifications | v1 |
| E53 | GET | /api/provider/notifications | notifications.index | auth:api | NotificationController@index | v1 |
| E54 | GET | /api/provider/notifications/{notification} | notifications.show | auth:api | NotificationController@show | v1 |
| E55 | DELETE | /api/provider/notifications/{notification} | notifications.destroy | auth:api | NotificationController@destroy | v1 |
| E56 | GET | /api/provider/search | – | auth:api | Api\Provider\Help\ProductController@search | v1 |
| E57 | GET | /api/provider/get_search_history | – | auth:api | Help\ProductController@getSearchHistory | v1 |
| E58 | GET | /api/provider/clear_search_history | – | auth:api | Help\ProductController@deleteSearchHistory | v1 |
| E59 | GET | /api/provider/about | – | none | Help\SettingController@getAbout | v1 |
| E60 | GET | /api/provider/terms | – | none | SettingController@getTerms | v1 |
| E61 | GET | /api/provider/policy | – | none | SettingController@getPrivacy | v1 |
| E62 | GET | /api/provider/contact | – | none | SettingController@getContact | v1 |
| E63 | POST | /api/provider/contact | – | none (opt) | SettingController@contact | v1 |
| E64 | GET | /api/provider/countries | – | none | Help\CountryController@index | v1 |
| E65 | GET | /api/provider/country/{country_id}/cities | – | none | Help\CityController@index | v1 |
| E66 | GET | /api/provider/city/{city_id}/districts | – | none | Help\DistrictController@index | v1 |
| E67 | GET | /api/provider/categories/{category_id?} | – | none (opt) | Help\CategoryController@index | v1 |
| E68 | GET | /api/provider/category/{category_id}/products | – | none | Help\ProductController@index | v1 |
| E69 | GET | /api/provider/provider/categories | – | none (opt, **500 without token**) | Help\CategoryController@providerAvailableCategories | v1 |
| E70 | GET | /api/provider/provider/categories/{category_id} | – | none (opt, **500 without token**) | Help\CategoryController@subcategory | v1 |
| E71 | GET | /api/provider/provider_clients | – | none (opt) | Help\CategoryController@provider_clients | v1 |
| E72 | GET | /api/provider/reject_reasons | – | none | Home\HomeController@getRejectReason | v1 |
| E73 | GET | /api/provider/category/{category_id}/filter | – | none | Api\Provider\Filter\FilterController@getCategoryFeatures | v1 |
| E74 | GET | /api/v2/provider/own_products | own_products.index (dup name) | auth:api | Api\V2\Provider\Product\OwnProductsController@index | v2 |
| E75 | POST | /api/v2/provider/own_products | own_products.store | auth:api | V2 OwnProductsController@store | v2 |
| E76 | GET | /api/v2/provider/own_products/{own_product} | own_products.show | auth:api | V2 OwnProductsController@show | v2 |
| E77 | PUT/PATCH | /api/v2/provider/own_products/{own_product} | own_products.update | auth:api | V2 OwnProductsController@update | v2 |
| E78 | DELETE | /api/v2/provider/own_products/{own_product} | own_products.destroy | auth:api | V2 OwnProductsController@destroy | v2 |

Notes:
- `GET` routes also answer `HEAD`. `apiResource` routes accept both `PUT` and `PATCH`.
- `AuthController::__construct` additionally applies `auth:api` to every method except the 8 public ones (redundant with the route group for E09/E10).
- `routes/api.php` is 100 % commented out (no routes). `Api\Provider\Auth\SocialController` exists but is not routed (dead code).
- No shared `Api\Help\*` or `Api\User\*` controllers are used by provider routes; only `Api\Help\RejectReasonResource` is reused.
- Method spoofing works: `Request::capture()` enables `_method` override, so `POST` + `_method=PUT|PATCH|DELETE` (form field) or `X-HTTP-Method-Override` header hit the update/destroy routes. Because PHP does not parse `multipart/form-data` bodies on real `PUT`, the portal almost certainly sends `POST` + `_method=PUT` for E30/E35/E77 with files. **The .NET port must support `_method` form-field override** (and the header).

---

## 2. Per-endpoint specification

### 2.0 Conventions used in this section

- "Validation 422" = Laravel default validation failure (shape in §3.3). Unless noted, FormRequests extend `ApiMasterRequest` whose custom `failedValidation` is commented out, so the default Laravel format applies.
- "404-MNF" = `ModelNotFoundException` → HTTP 404 `{"status":"fail","message":"لم يتم العثور علي بيانات","data":null}` (Arabic regardless of locale; returned even without `Accept: application/json`).
- "401-AUTH" = missing/invalid/blacklisted JWT → HTTP 401 `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` **only when the request "wants JSON"** (`Accept` first entry contains `/json` or `+json`); otherwise Laravel tries `redirect()->route('login')`, which does not exist → HTTP 500 HTML (probe-verified).
- "500" = uncaught error. With `APP_DEBUG=true` (local .env) the body is Laravel's debug JSON `{message, exception, file, line, trace}`; in production (debug false) `{"message":"Server Error"}`.
- Resource shapes `R-…` are defined in §2.A and referenced by name.
- Translation references are given as `key` → AR / EN. Missing keys render the key string itself (see §3.5).
- Phone normalisation helpers (used by many requests):
  - `filter_mobile_number(p)`: convert Arabic-Indic / Persian digits to ASCII, then strip ONE leading `0`.
  - `validateIfPhoneStartWithZero(p)`: strip ONE leading `0` only (no digit conversion).
  - "phone_code derived": `phone_code` input is OVERWRITTEN with `countries.phone_code` of `country_id` (or `null` when `country_id` missing/unknown) before validation — the client value is ignored.
- Mass-assignment rule (verified): models use `$guarded`, and Laravel 8 silently DROPS any attribute that is not an existing DB column. Several controllers pass extra keys (`status_times`, `profile_date`, `avatar`, `category_id`, `'user_id '`, `token`, `offer_price` on PPD, …); they are silently ignored — the .NET port must do the same (no error).

### 2.A Shared resource shapes (exact key order)

Type legend: `int`, `float` (JSON number; PHP `json_encode` writes whole floats WITHOUT `.0`, e.g. `0`, `10`, `12.5` — probe-verified `"balance":0`), `string`, `bool`, `url` (absolute string), `?` = nullable.

**R-Country** (`Provider\Help\CountryResource` = `Client\Help\CountryResource`): `{"id":int,"name":string,"nationality":string,"phone_code":string,"flag":url}` — `(string)` casts: missing translation → `""`; flag = country image or default `…/dashboardAssets/images/cover/cover_sm.png`.

**R-City / R-District**: `{"id":int,"name":string}`.

**R-ProviderCategory** (`Client\Help\ProviderCategoryResource`):
```json
{"id":5,"name":"Fashion","image":"http://host/storage/images/categories/x.jpg",
 "sub_categories":[R-ProviderSubCategory...],"name_ar":"…","name_en":"…"}
```
`name` = `(string)` or null; `image` = category image or default `…/dashboardAssets/images/banner/banner-2.jpg`. `sub_categories` = children of this category whose id is in `category_provider` for provider P, where P = `User::find(request.provider_id)` if a `provider_id` input exists, else the auth user. If no translation row exists for `ar` or `en` → 500 (`translate()` returns null; `use_fallback=false`). `name_<locale>` keys are appended AFTER the other keys (PHP `+`).

**R-ProviderSubCategory**: `{"id","name","image","sub_categories":[R-ClientCategory...],"name_ar","name_en"}`.
**R-ClientCategory** (`Client\Help\CategoryResource`, recursive over ALL children): `{"id","name","image","sub_categories":[R-ClientCategory...],"name_ar","name_en"}`.

**R-HelpCategory** (`Provider\Help\CategoryResource`, recursive): `{"id":int,"name":string,"image":string,"count_of_children":int,"sub_categories":[R-HelpCategory...]}` (`$this->provider` is always null on a Category, so it always recurses into `children`).

**R-ProductCategory** (`Provider\Product\CategoryResource`, describes the PARENT of the given category): `{"id":int?,"name":string?,"image":string?,"count_of_children":int?,"sub_categories":[R-HelpCategory of the category itself]}` — all four first keys null when the category has no parent.

**R-SimpleCategory** (`Dashboard\Category\SimpleCategoryResource`): `{"id":int,"is_active":bool,"provider_add_product":bool,"have_size":bool,"have_color":bool,"parent":R-SimpleCategory|null (recursive up the chain),"ordering":int?,"label":string?,"slug":string?,"desc":string?,"tag":string?,"image":string,"count_of_children":int,"count_of_products":int}`.

**R-CategoryTree** (`Dashboard\Category\CategoryWithAllChildrenResource`): `{"id":int,"have_size":bool,"have_color":bool,"label":string?,"slug":string?,"children":[R-CategoryTree...]}` — `children` key is **omitted entirely** when the category has no children.

**R-User** (`Provider\User\UserResource`):
```json
{"id":2,"full_name":"Test Provider","email":"provider@info.com","phone_code":"966","phone":"500000001",
 "avatar":"http://localhost/dashboardAssets/images/backgrounds/avatar.jpg",
 "country":R-Country|null,
 "token":"eyJ…",                      // key present only when a token was attached (truthy)
 "is_pay_his_arrears":false,
 "is_allow_notification":true,
 "categories":[R-ProviderCategory...],
 "provider_data":R-Provider|null}
```
(probe-verified for E15). `country` = `profile.country` (null if no profile; nested null if profile has no country). `is_allow_notification` reads `profile->is_allow_notification` → **500 if the user has no profile row**. `categories` = categories whose id is in `provider_categories.category_id` where `user_id = auth id` (the AUTH user, not `$this`). `is_pay_his_arrears` — see formula below.

**R-SimpleUser** (`Provider\User\SimpleUserResource`): `{"id","full_name","email","phone_code","phone","avatar","country","is_pay_his_arrears","token"(conditional)}`.

**R-Provider** (`Provider\User\ProviderResource`):
```json
{"id":1,"user_id":2,"store_name":"Test Store","image":"http://localhost/dashboardAssets/images/backgrounds/avatar.jpg",
 "email":"provider@info.com","phone_code":"966","phone":"500000001",
 "country":R-Country|null,"city":R-City|null,"district":R-District|null,
 "location_instruction":null,"lat":null,"lng":null,"location_description":null,
 "categories":[R-ProviderCategory...],"is_open":true,"is_pay_his_arrears":false}
```
`lat`/`lng` are raw MySQL `FLOAT(8,4)` values (JSON number or null). `user_id` = `(int) @$this->user->id` (0 if user missing). `image` = provider AppMedia → `storage/images/providers/{file}` else default avatar.

**R-SimpleProvider**: `{"id","store_name","image","location_instruction","lat","lng","location_description","is_open","is_pay_his_arrears"}`.

`is_pay_his_arrears` (all user/provider resources): `!( authUser.wallet.balance <= setting('min_provider_wallet') )` with **PHP 8 loose comparison**, where `authUser` is `auth('api')->user()` (NOT the resource's user):
- setting row missing → `setting()` returns `false` → result = `balance` is truthy (non-zero) ; wallet missing → `false`.
- setting numeric string → result = `balance > min`; wallet missing (null) → `false`.
- unauthenticated request (E03) → `false`.

**R-Notification** (`Provider\Notification\NotificationResource`): base keys then the stored `data` JSON merged with `+` (base keys win on collision):
```json
{"id":"9b1c…-uuid","created_time":"منذ ساعتين","created_at":"04/12/2026","read_at":null,"is_readed":false,
 "sender_data":{"id":2,"full_name":"…","avatar":"…"},
 "title":"…","body":"…","notify_type":"provider","notify_status":"preparing","notify_id":15,"order_id":15}
```
- If `data.title` AND `data.body` are both arrays (`{ar,en}`), they are replaced by `title[locale]`/`body[locale]` and `order_id` = `notify_id` or null is ADDED (appended after the other data keys). If locale is neither `ar` nor `en` → PHP warning → **500**.
- `created_time` = Carbon `diffForHumans()` in the current locale (Carbon locale is synced by Carbon's Laravel provider on `setLocale`), e.g. "2 hours ago" / "منذ ساعتين".
- `created_at` = `d/m/Y`. `read_at` = Carbon → ISO-8601 `"2026-12-04T10:15:30.000000Z"` or null.
- Other notification types stored for the same user (dashboard General/Management, ProductVerification*) are passed through with their own keys.

**R-WalletTransaction**:
```json
{"id":1,"balance_before":100,"balance_after":150,"amount":50,"type":"charge",
 "object":{"key":"user","key_data":{"id":2,"full_name":"…","phone_code":"966","phone":"5…","avatar":"…"}},
 "currency":"SAR","create_at":"2026-12-04","create_time":"14:05 pm"}
```
`balance_*` = `round(x,2)` floats; `amount` float; `object` always describes the **authenticated** user (accessor ignores the transaction), via `Api\General\SimpleUserResource {id,full_name,phone_code,phone,avatar}`; `currency` = `api.messages.EGP` (AR `ر.س`, EN `SAR`); `create_time` = PHP `H:i a` (24-hour hour + am/pm, e.g. `"14:05 pm"`). Key is `create_at` (not `created_at`).

**R-Order** (`Provider\Order\OrderResource`):
```json
{"id":10,"is_payment":"not_paid","is_payment_trans":"لم يتم الدفع","pay_type":"cash","pay_type_trans":"نقدي",
 "status":"pending","status_trans":"طلب جديد","desc_status_trans":"لقد تلقينا طلبك",
 "icon":"http://host/dashboardAssets/order_icons/pending.png",
 "item_returned":false,"note":null,
 "address":R-Address|null,"client":R-SimpleClient|null,"distance":0,
 "price_details":R-OrderPrice|null,"items":[R-OrderItem...],
 "user_cancel_reason":null,"provider_reject_reason":null,
 "return_order_items":[R-ReturnOrderItem...],
 "order_status":[
   {"key":"pending","value":"طلب جديد","desc":"لقد تلقينا طلبك","status":"done|in_progress|waiting","icon":".../order_icons/pending.png"},
   {"key":"preparing",...,"icon":".../vuesax-linear-refresh-circle.png"},
   {"key":"exit_from_the_store",...,"icon":".../vuesax-linear-refresh-circle.png"},
   {"key":"in_the_way",...,"icon":".../shipping.png"},
   {"key":"delivered",...,"icon":".../vuesax-linear-bag-2.png"},
   {"key":"finished",...,"icon":".../completed.png"},
   {"key":"client_cancel",...,"icon":".../cancel.png"},
   {"key":"provider_cancel",...,"icon":".../cancel.png"},
   {"key":"provider_reject",...,"icon":".../cancel.png"}]}
```
- `is_payment_trans` = `api.orders.{is_payment}`; `pay_type_trans` = `api.orders.pay_type.{pay_type}` — **EN file has no `pay_type` block**, so EN returns the literal key `"api.orders.pay_type.cash"`; null pay_type → `"api.orders.pay_type."`.
- `status_trans`/`desc_status_trans` = `api.orders.status.{status}` / `.desc.{status}`.
- `icon` = `OrderStatusIcon(status)`: pending/preparing/in_the_way/delivered/finished/client_cancel/provider_cancel/provider_reject map to the PNGs above; **`exit_from_the_store` → `null`**.
- `order_status[].status` = `orderStatus(key, currentStatus, order_status_times)`: `in_progress` if key == current status, else `done` if `strpos(raw order_status_times text, key)` is truthy, else `waiting`. Note provider status changes never write `order_status_times` (see E42), so typically only `pending` is "done".
- `distance` `(float)`; `return_order_items` = items of `order.returnOrder` or `[]`.

**R-OrderPrice**: `{"id":int,"coupon_price":float(discount_value|0),"vat_percentage":float,"vat_price":float,"total_item_price_before_discount":float,"total_item_price_after_discount":float (only if before > after, else 0),"app_percentage":float,"app_price":float(round 2),"shipping_price":float(round 2),"total_price":float(round 2),"total_price_after_returned":raw number or int 0,"currency":"SAR|ر.س"}`.

**R-OrderItem**: `{"id":int,"product_detail":R-ClientSimpleProductDetail|null,"main_price":float,"quantity":float,"note":string?,"have_offer":bool,"price":float,"total_price":float,"currency":string}`.

**R-ClientSimpleProductDetail** (`Client\Product\SimpleProductDetailResource` on a ProviderProductDetail): `{"id":int,"quantity":float,"name":string?,"price":float,"is_offer":bool,"percentage":float,"price_after":float (price_after or 0),"currency":string,"color":R-Color|null,"size":R-Size|null,"media":[R-Media...],"is_fav":bool,"rate":float}` — media = first media of the linked product_detail, else all product media; `is_fav` checks `favourite_products` for the auth user.

**R-Address**: `{"id","name","full_name","phone_code","phone","country":R-Country|null,"city":R-City|null,"lat":float?,"lng":float?,"location_description","desc","postal_code","is_default":bool}`.

**R-SimpleClient** (`Dashboard\Client\SimpleClientResource`): `{"id":int,"full_name":string,"email":string?,"phone_code":string?,"phone":string?,"avatar":url,"number_of_orders":int,"user_type":string,"is_active":bool,"country":R-SimpleCountry|null}` — `number_of_orders` = count of `userOrders` for clients, else `providerOrders`.
**R-SimpleCountry**: `{"id","name","nationality","currency","slug","continent","phone_code","phone_number_limit":int?,"short_name","image":string,"created_at":"Y-m-d"}`.

**R-ReturnOrderItem**: `{"id":int,"item":R-OrderItem|null,"returned_quantity":int,"returned_price":float,"status":"pending|accepted|rejected","status_trans":api.orders.status.{status},"reject_reason":string ("" when null)}`. Note `status_trans` for `pending` = "طلب جديد"/"new order".

**R-ReturnOrder**: `{"id":int,"order":R-Order|null,"user":R-ClientSimpleUser|null,"emoji":string,"text":string,"total_returned_price":float,"return_order_items":[...],"images":{…}|[],"created_at":"Y-m-d"}` — `images` is the model accessor: a PHP array keyed from **1** → JSON **object** `{"1":{"id":7,"image":"file.jpg","url":"http://…/storage/images/return_orders/file.jpg"},"2":{…}}`, or `[]` when empty.
**R-ClientSimpleUser** (`Client\User\SimpleUserResource`): `{"id","full_name","email","phone_code","phone","avatar","country","token"(cond),"is_allow_notification":bool}` (500 if the client has no profile).

**R-Media** (Help/Home/Product/Client ProductMediaResource — identical): `{"id":int,"image":url|null}`; option `product` → `storage/images/products/{product_id}/{media}`, any other option → `storage/images/products/{product_id}/{product_details_id}/{media}` (null id renders `…/{product_id}//{media}`).
**R-DetailMedia**: `{"id":int,"image":url}` (always the 3-segment path).
**R-Color**: `{"id":int,"name":string,"hex":string?,"image":string}` (image `""` when none). **R-Size**: `{"id":int,"name":string?,"tag":string?}`.
**R-Feature**: `{"id":int,"name":string?,"values":[{"id":int,"value":string?}]}`.

**R-HelpProduct** (`Provider\Help\ProductResource`, used by E34/E35/E56/E68/E75/E76/E77):
```json
{"id":12,"name_ar":"…","name_en":"…","desc_ar":"…","desc_en":"…","code":"",
 "media":[R-Media...],"categories":[R-SimpleCategory...],
 "product_details":[R-HelpProductDetail...],
 "has_pending_update":false,"pending_child_id":null,"is_parent":true}
```
`code` → `""` when null. Missing `ar`/`en` translation row → 500.
**R-HelpProductDetail**: `{"id":int,"price":raw double|null,"offer_price":int (TRUNCATED),"currency":string,"quantity":raw double,"color":R-Color|null,"size":R-Size|null,"limit_num":int|null,"media":[R-DetailMedia (option product_detail)]}`.

**R-PPD** (`Provider\Product\ProviderProductDetailResource`) — polymorphic, used on `Product` models (E27) and on `ProviderProductDetail` models (inside R-ProviderProduct / R-SimpleProductV1 branch 1). Key order:
`id, product_detail_id, limit_num, quantity, price, offer_price, currency, is_offer, percentage, price_after, media, ar:{name,desc}, en:{name,desc}, categories`.
- On a `Product`: `$product_details` = first `product_details` row (or null); `product_detail_id` null; `limit_num` (int) detail.limit_num; `quantity`/`price`/`offer_price` floats from the detail; `percentage` = (int) of the ProductDetail accessor `(max(offer_price,0) / price) * 100` (**not** a discount %, and **DivisionByZeroError → 500 when price is 0/null**); `is_offer` = `(bool) product.providerProductDetails.first().is_offer` (**500 if the product has no PPD**); `price_after` = `(float) product.offer_price` → always `0`; `media` = all product media; `ar`/`en` from product translations (null if missing); `categories` = R-ProductCategory list.
- On a `ProviderProductDetail`: values from the PPD itself; `offer_price` 0; `is_offer` false; `price_after` 0; `media` = all media of the linked product; locales from `ppd.product`; `categories` null.

**R-ProviderProduct**: `{"id":int,"product_id":int,"name":string?,"media":[R-Media, max 1, option product],"product_details":[R-PPD...]}`.

**R-SimpleProductV1** (`Provider\Product\SimpleProductResource`): branch 1 (resource has `product`, i.e. a ProviderProduct): `{"id","name","media","product_details":[R-PPD]}`; branch 2 (a Product): `{"id":int,"name":string?,"code":string?,"media":[R-Media],"product_details":[R-HelpProductDetail]}`.

**R-SimpleProductV2** (`V2\Provider\Product\SimpleProductResource`, branch 2 is the one used): `{"id","name","code","media","product_details":[R-HelpProductDetail],"is_verified":bool,"verification_status":"pending|verified|rejected","verification_date":"Y-m-d"|null,"verification_comment":string?,"has_pending_update":bool,"pending_child_id":int?,"is_parent":bool,"is_child":bool,"parent":{"id","name","code","verification_status"}}` — `parent` key present only when the product is a child and its parent exists.

**R-MyRate** (`Client\Rate\MyRateResource`): `{"id":int,"provider_product":{"id":int,"name":string?,"media":R-Media|null},"rate_title":{"id":int,"title":string?}|null,"rate":int,"review":string?,"created_at":"Y-m-d"|null}`.

Image URL rules: uploaded files → `public_storage_url(path)` = `Storage::disk(FILESYSTEM_DRIVER)->url(path)` (for `public` disk: `{APP_URL}/storage/{path}`; for `local`: `asset('storage/'.path)`); defaults/icons → `asset(path)` = **current request scheme+host** + `/path` (not APP_URL — probe shows `http://localhost/dashboardAssets/...` while APP_URL is `http://localhost:8000`). `asset()` of an already-absolute URL returns it unchanged.

---

### Auth (E01–E10)

#### E01 POST /api/provider/first_step_for_register
Purpose: create a not-yet-verified provider account (step 1).
Request (form-data or JSON; multipart when `avatar` sent). Normalisation: `phone` → `filter_mobile_number`; `phone_code` derived from `country_id`; `profile_date` := `{"country_id": country_id|null}`.
Rules: before field validation, `rules()` runs `Country::where('phone_code', derived phone_code)->firstOrFail()` → **404-MNF if `country_id` missing/unknown** (not a 422).
```
full_name   required|string|between:3,250
password    required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/
email       required|email|regex:/^\S+@\S+\.\S+$/|unique:users,email,NULL,id,deleted_at,NULL
phone_code  nullable|string
phone       required|numeric|digits:{country.phone_number_limit}|unique:users,phone,NULL,id,phone_code,{phone_code}
avatar      nullable|image|mimes:jpg,jpeg,png
country_id  nullable|exists:countries,id
profile_date nullable
```
Logic (transaction): code = `1111`, or `mt_rand(1111,9999)` if `setting('use_sms_service')=='enable'` (SMS is NOT sent here). `User::create(validated + {verified_code, is_active:0, is_admin_active_user:0, user_type:'provider', register_complete_step:1})` — `avatar`, `country_id`, `profile_date` keys are silently dropped (not columns); password bcrypt via mutator. `UserObserver::saved`: if `avatar` file valid → upload to `images/user/{hash}` + `app_media` row (option `avatar`). `profiles` row `{country_id, added_by_id: auth('api')->id() (null)}`. No wallet.
Success 200: `{"status":"success","data":null,"message":"<api.auth.success_sign_up>","dev_message":1111}` — `dev_message` is the code as **JSON int** (the in-memory int). AR "تم التسجيل بنجاح" / EN "you are registered successfully".
Errors: Validation 422; 404-MNF (country); any exception → rollback, 422 `{"status":"fail","data":null,"message":"<api.auth.not_registered_try_again>"}` (AR "لم يتم التسجيل ! حاول مرة أخرى" / EN "register failed , please try again").

#### E02 POST /api/provider/edit_number
Purpose: change the phone of an unverified account.
Normalisation: `phone`, `old_phone` → `filter_mobile_number`; `phone_code` derived from `country_id`.
```
old_country_id required|exists:countries,id
country_id     required|exists:countries,id
old_phone      required|numeric|exists:users,phone
phone          required|numeric|unique:users,phone,NULL,id,phone_code,{phone_code}
phone_code     nullable|string
```
Logic: `Country::findOrFail(old_country_id)`; `User where phone_code=oldCountry.phone_code, phone=old_phone, phone_verified_at IS NULL` firstOrFail (any user_type) → 404-MNF. Transaction: update `phone`, `phone_code` (new country); `profiles.country_id` = country_id. The code is computed but **NOT saved** (verified_code unchanged, is_active unchanged).
Success 200: `{"status":"success","data":null,"message":"<api.auth.change_number_successfully>","dev_message":"1111"}` — dev_message = existing DB value (**JSON string** or null). AR "تم تغيير رقم الهاتف بنجاح" / EN "change phone successfully".
Errors: 422 validation; 404-MNF; exception → 422 `not_registered_try_again`.

#### E03 POST /api/provider/verify
Purpose: verify phone with OTP; issues JWT.
Normalisation: `phone` filter; `phone_code` derived. `rules()` first does `User::where(phone, phone_code)->firstOrFail()` → 404-MNF.
```
country_id   required|exists:countries,id,deleted_at,NULL
phone_code   nullable|string
phone        required|numeric|exists:users,phone,phone_code,{phone_code}
code         required|exists:users,reset_code   (if that user has phone_verified_at or email_verified_at)
             required|exists:users,verified_code (otherwise)   -- exists is checked against ALL users
device_token nullable
type         nullable|in:ios,android,huawei
```
Logic: `User where verified_code=code, phone, phone_code, user_type='provider', phone_verified_at IS NULL` firstOrFail → 404-MNF. Transaction: update `is_active=1, verified_code=null, phone_verified_at=now()`; `devices.firstOrCreate({device_token,type} present keys)` scoped to user — if neither sent, matches any existing device of the user or inserts a row with `device_token=''`, `type=''` (non-strict MySQL). JWT issued (`JWTAuth::fromUser`).
Success 200: `{"status":"success","message":"","data":R-SimpleUser(with token)}`. `is_pay_his_arrears` is always `false` here (no auth user).
Errors: 404-MNF; 422; the `else` branch (wrong code) is unreachable. On exception the code calls **`dd($e->getMessage())`** → HTTP 500 with a VarDumper HTML/plain dump body.

#### E04 POST /api/provider/resend_code
```
phone_code  nullable|string|exists:users,phone_code
phone       required|numeric|exists:users,phone
country_id  required|required_with:city_id|exists:countries,id
```
(phone filtered, phone_code derived). Logic: `User where phone, phone_code` firstOrFail (any type, verified or not) → 404-MNF. If `setting('verification_type')=='email'` → nothing; else set `verified_code='1111'` (no SMS).
Success 200: `{"status":"success","message":"<api.auth.sent_code_successfully>","data":null,"dev_message":"1111"}` (AR " تم إرسال الكود بنجاح" with leading space / EN "code sent successfully"). Exception → 422 `{"status":"fail","message":"<api.messages.something_went_wrong_please_try_again>","data":null}`.

#### E05 POST /api/provider/login
Normalisation: if `phone` is a valid email → kept; else `filter_mobile_number(phone)`. `phone_code` derived from `country_id`.
```
(if intval(phone) != 0)  phone      required|numeric|digits_between:5,20|exists:users,phone
                         country_id required|exists:countries,id,deleted_at,NULL
(else)                   phone      required|email|exists:users,email
                         country_id nullable|exists:countries,id,deleted_at,NULL
phone_code           nullable|exists:users,phone_code
password             required
device_token         required
type                 required|in:ios,android,huawei
lat, lng             nullable|numeric
location_description nullable|string|min:2|max:225
locale               nullable|in:ar,en
custom messages: phone.email → api.auth.'enter valid email'; phone.exists → api.auth.'invalid credentials'
```
Logic:
1. Credentials: `{phone|email: value, password}` — **not scoped by user_type or phone_code** (first user with that phone/email). Failure → **HTTP 402** `{"status":"fail","data":null,"message":"<api.auth.failed>"}`.
2. If `is_active==0 && phone_verified_at==null`: new code (1111 or random + `send_sms(phone, trans('api.auth.verified_code_is',[code]))` via OurSMS when sms enabled), save `verified_code`, logout → **403** `{"status":"fail","data":null,"message":"<api.auth.account_is_not_activated>","is_active":false,"is_ban":bool,"is_verify":false,"dev_message":<int code>}`.
3. If `register_complete_step != 2` → **403** `{"status":"fail","data":null,"message":"<api.auth.complete_your_register>","is_active":bool,"is_ban":bool,"token":"<new JWT>","register_complete_step":1}` (the session is NOT logged out; token usable for E09).
4. If `!is_active` → logout, 403 `{status:fail,data:null,message:account_is_not_activated,is_active,is_ban}`; elseif `is_ban` → logout, 403 `{…message: api.auth.account_banned_by_admin(:ban_reason)…}`.
5. If user_type admin/superadmin → logout, **HTTP 200** `{"status":"fail","data":null,"message":"<api.auth.Trying_to_sign_up_for_admin_account>"}`.
6. Success side effects: `users.locale = input locale` (**null if not sent**); `devices.firstOrCreate({device_token,type})`; `profiles.last_login_at=now()`; `providers` update of present `lat/lng/location_description` (+updated_at); `wallets.firstOrCreate({user_id})`.
Success 200: `{"data":R-User(with token),"status":"success","message":""}`.
Messages: failed AR "بيانات الإعتماد هذه غير متطابقة مع البيانات المسجلة لدينا." / EN "These credentials do not match our registered data."; account_is_not_activated "الحساب غير مفعل"/"The account is not activated"; complete_your_register "برجاء اكمال خطوات التسجيل"/"please, complete your register"; account_banned_by_admin "الحساب محظور من الإدارى بسبب:ban_reason"/"The account is banned by admin :ban_reason"; Trying_to_sign_up_for_admin_account "محاولة تسجيل بحساب إدارى"/"Trying to sign up for admin account".

#### E06 POST /api/provider/forgot_password
```
phone_code nullable|string|exists:users,phone_code
country_id required|required_with:city_id|exists:countries,id
phone      required|numeric|exists:users,phone
```
Logic: provider user by phone+phone_code firstOrFail → 404-MNF; `reset_code='1111'` (no SMS).
Success 200: `{"status":"success","message":"<api.auth.sent_code_successfully>","data":{"code":"1111"}}` (code leaked in `data`, string). Exception → 422 something_went_wrong.
Probe: unknown phone (AR) → 422 `{"message":"The given data was invalid.","errors":{"phone":["القيمة المحددة  الهاتف غير موجودة."]}}`.

#### E07 POST /api/provider/check_code
`rules()` first: `User where phone, phone_code` firstOrFail → 404-MNF (probe-verified, before any validation message).
```
country_id required|exists:countries,id,deleted_at,NULL
phone_code nullable|string
phone      required|numeric|digits_between:10,23|exists:users,phone,phone_code,{phone_code}
code       required|exists:users,reset_code (verified user) | required|exists:users,verified_code (unverified)
```
Logic & responses (all HTTP 200, `data:null`):
- unverified and `verified_code==code` → `{"status":"success","data":null,"message":"<api.auth.code_is_true>","is_active":false}`
- verified and `reset_code==code` → same with `"is_active":true`
- otherwise → `{"status":"success","data":null,"message":"<api.auth.first_verify_account>","is_active":true}` (note: success status even on mismatch).
code_is_true AR "الكود المدخل صحيح" / EN missing → literal `"api.auth.code_is_true"`; first_verify_account "تأكد من تفعيل الحساب أولاً"/"first verify your account data". Note `digits_between:10,23` makes 9-digit Saudi numbers fail here.

#### E08 POST /api/provider/reset_password
`rules()` first: User by phone+phone_code firstOrFail (404-MNF).
```
country_id required|exists:countries,id,deleted_at,NULL
phone_code nullable|string
phone      required|numeric|exists:users,phone,phone_code,{phone_code}
code       required|exists:users,reset_code | required|exists:users,verified_code (as E07)
password   required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/
```
Logic: provider user firstOrFail. If unverified & verified_code matches → set password, verified_code null, is_active 1, phone_verified_at now. If verified & reset_code matches → set password, reset_code null. If NEW password equals current hash → 422 `{"status":"fail","message":"<api.messages.please_try_new_password>","data":null}`. Then `update(user_data)`; **if the code matched neither branch, nothing changes but success is still returned**.
Success 200: `{"status":"success","data":null,"message":"<api.auth.success_change_password>"}` ("تم تغيير كلمة المرور بنجاح"/"password changed successfully").

#### E09 POST /api/provider/second_step_for_register (auth)
Normalisation: phone filtered; `phone_code` derived from `country_id`; `rules()` does `Country::where(phone_code)->firstOrFail()` → 404-MNF.
```
store_name           required|string|between:3,250
email                required|email|max:255|regex:/^\S+@\S+\.\S+$/|unique:providers,email,NULL,id,deleted_at,NULL
phone_code           nullable|string
phone                required|numeric|digits:{phone_number_limit}|unique:providers,phone,NULL,id,phone_code,{phone_code}
image                nullable|image|mimes:jpg,jpeg,png
category_ids         required|array
category_ids.*       required|exists:categories,id
country_id           required|exists:countries,id
city_id              required|exists:cities,id
district_id          required|exists:districts,id
location_instruction nullable|string|min:2|max:225
lat, lng             nullable|numeric
location_description nullable|string|min:2|max:225
is_open              nullable|in:0,1
```
Logic (transaction): `providers` row = validated (category_ids/image dropped) + `added_by_id`; `ProviderObserver` uploads `image` → `images/providers/` + app_media. `category_provider` sync = category_ids. For each id whose category has a parent: `provider_categories.updateOrCreate({user_id, category_id: parent.id}, {provider_id})`. `users.register_complete_step=2`. **`wallets` insert (always, even if one exists)**. JWT issued.
Success 200: `{"status":"success","data":R-User(with token),"message":"<api.auth.success_sign_up>"}`.
Exception → `dd($e)` → 500 dump (the 422 branch is unreachable).

#### E10 POST /api/provider/logout (auth)
```
device_token nullable|exists:devices,device_token
type         nullable|exists:devices,type
```
Logic: delete device `{user_id, device_token, type}` if found; `profiles.last_login_at=null`; JWT invalidated (blacklist enabled).
Success 200: `{"status":"success","data":null,"message":"<api.auth.signed_out_successfully>"}` ("تم تسجيل الخروج بنجاح"/"signed out successfully").

### User / profile (E11–E21)

#### E11 POST /api/provider/update_lang
`locale required|in:ar,en`. Updates `users.locale`. 200 `{"status":"success","data":null,"message":"<api.messages.edited_successfully>"}` (AR "تم التعديل بنجاح" / EN " Updated Successfully" — leading space). Exception → **401** `{status:fail,data:null,message:something_went_wrong…}`.

#### E12 POST /api/provider/is_allow_notification
No body. `Profile where user_id` firstOrFail (404-MNF). Toggles `is_allow_notification` 1↔0.
200: `{"data":{"is_allow_notification":true},"status":"success","message":"<api.messages.edited_successfully>"}` (key order data, status, message).

#### E13 DELETE /api/provider/delete_my_account
**Hard delete** of the user (User model does not use SoftDeletes despite the column). DB cascades: providers, profiles, devices, wallets, wallet_transactions, withdrawals, provider_categories, category_provider, provider_products, provider_product_details, products (provider_id cascade); orders/user FKs set null. UserObserver has a `delete()` method that is not an Eloquent event → avatar files NOT removed. Token not blacklisted, but subsequent calls 401 (user gone).
200: `{"data":null,"status":"success","message":"<api.messages.deleted_successfully>"}` ("تم الحذف بنجاح"/"deleted successfully").

#### E14 GET /api/provider/count_of_values
200: `{"status":"success","data":{"count_of_notification":<all notifications count, read+unread>,"count_of_new_orders":<orders where provider_id=me and status='pending'>},"message":""}`.

#### E15 GET /api/provider/profile
Issues a NEW JWT each call. 200: `{"data":R-User(with token),"status":"success","message":""}` (probe-verified).

#### E16 POST /api/provider/profile
Normalisation: phone filtered (phone_code NOT derived here).
```
full_name     nullable|string|between:3,250
email         nullable|email|regex:/^\S+@\S+\.\S+$/|unique:users,email,{auth id}
category_id   nullable|array
category_id.* nullable|exists:categories,id
phone_code    nullable|string
phone         nullable|numeric|PhoneNumberByCountry(phone_code, country_id)|unique users.phone where user_type='provider' and phone_code={phone_code} and id != {auth id}
avatar        nullable|image|mimes:jpg,jpeg,png
country_id    nullable|exists:countries,id,deleted_at,NULL
device_token  nullable
type          nullable|in:ios,android,huawei
```
`PhoneNumberByCountry`: digits-only length check — code `20`: exactly 10 digits and not starting with 0; `966`: exactly 9 digits; else 8–15 digits; phone_code falls back to the country's code when only country_id given. Messages (English only, not translated): "The :attribute must be exactly 10 digits and cannot start with 0 for Egypt." / "The :attribute must be exactly 9 digits for Saudi Arabia." / "The :attribute format is invalid for the selected country."
Logic (transaction): `users` update with validated minus country_id (only real columns survive: full_name, email, phone_code, phone); avatar via UserObserver (replaces previous avatar file+row); `profiles.updateOrCreate({user_id},{country_id if sent})`; if device_token → devices.firstOrCreate. New JWT.
200: `{"data":R-User(with token),"status":"success","message":"<api.messages.edited_successfully>"}`. Exception → 422 something_went_wrong (AR "لم يتم حفظ البيانات رجاء المحاولة مره أخرى" / EN "The data was not saved, please try again").

#### E17 POST /api/provider/edit_password
```
old_password required|min:6|closure: Hash::check(value, current) else fail(api.auth.the_old_password_is_incorrect)
password     required|min:6|regex:(same strong-password regex)
```
Updates password (bcrypt). 200 `{status:success,data:null,message:edited_successfully}`. Exception → **401** `{status:fail,data:null,message:"api.messages.not_modified_try_again"}` (key missing in both lang files → literal key).

#### E18 POST /api/provider/add_phone
`phone required|digits_between:10,23`, `phone_code required|exists:countries,phone_code` (phone: strip one leading 0 only).
If any provider user already has phone+phone_code → 422 `{"status":"fail","data":null,"message":"<api.messages.phone_used_before>"}` ("رقم الهاتف مستخدم من قبل"/"Phone number used before"). Else `update_phones.updateOrCreate({phone,phone_code,added_by_id},{…, code:1111})` (no SMS).
200 `{"status":"success","data":null,"message":"<api.auth.verified_code_send_successfully>"}` ("تم إرسال كود التفعيل بنجاح"/"verified code send successfully").

#### E19 POST /api/provider/verify_phone
`phone required|digits_between:10,23`, `phone_code required|exists:countries,phone_code`, `code required`.
Match `update_phones {phone,phone_code,code,added_by_id}`: set verified_at; `users.phone/phone_code` updated; `profiles.country_id` = country with that phone_code (if any); the update_phones row is hard-deleted.
200 `{status:success,data:null,message:"<api.auth.code_true_update_your_phone_success>"}` ("الكود صحيح تم تعديل رقم الهاتف بنجاح"/"correct code your phone updated successfully"). No match → 422 `{status:fail,data:null,message:"<api.auth.code_not_true>"}` ("الكود غير صحيح"/"The code is incorrect").

#### E20 GET /api/provider/provider_data
200 `{"data":R-Provider,"status":"success","message":""}`. **500 if the user has no providers row** (top-level resource on null).

#### E21 POST /api/provider/provider_data
Normalisation: phone filtered; `phone_code` = country's code if `country_id` valid else the provider's current `phone_code`. `rules()` reads `auth user->provider->id` (500 if no provider).
```
store_name           nullable|string|between:3,250
image                nullable|image|mimes:jpg,jpeg,png
category_id          nullable|array
category_id.*        nullable|exists:categories,id
country_id           nullable|exists:countries,id
city_id              nullable|exists:cities,id
district_id          nullable|exists:districts,id
location_instruction nullable|string|min:2|max:225
lat, lng             nullable|numeric
location_description nullable|string|min:2|max:225
is_open              nullable|in:0,1
email                nullable|email|regex:/^\S+@\S+\.\S+$/|unique:providers,email,{provider id}
phone_code           nullable|string
phone                nullable|numeric|digits_between:10,23|unique:providers,phone,{provider id},id,phone_code,{phone_code}
```
Logic (transaction): `providers` update with validated (non-columns dropped; image via ProviderObserver). If `category_id` sent: delete ALL `provider_categories` rows of the user, sync `category_provider` to category_id, re-create parent rows as in E09.
200 `{"data":R-Provider,"status":"success","message":"<api.messages.edited_successfully>"}`. Exception → 422 something_went_wrong.

### Home / categories / filters (E22–E24, E67–E73)

#### E22 GET /api/provider/home
Logic: `product_media` rows whose product has `provider_id = me` (any option, soft-deleted excluded), `GROUP BY product_id`, latest, take 8.
200 (probe-verified shape):
```json
{"data":[
  {"type":"provider_data","text":null,"data":R-SimpleProvider},
  {"type":"products","text":"<api.messages.products>","data":[R-Media...],"count":<PPD count of provider − number of media returned, or 0 if no PPD; can be negative>},
  {"type":"balance","text":"<api.messages.balance>","data":null,"wallet":<float balance or 0>,"currency":"<api.messages.EGP>"},
  {"type":"finance_request","text":"<api.messages.finance_request>","data":null}],
 "status":"success","message":""}
```
Texts: products "المنتجات"/" Products"; balance "رصيدك"/"Your balance"; finance_request "طلب تمويل"/"finance Request". Note the `provider_data.data` becomes `null` if the user has no provider row (nested null).

#### E23 GET /api/provider/product_categories
Categories that have `category_products` rows whose product has a `provider_products` row with `provider_id = me`. No pagination.
200 `{"data":[R-HelpCategory...],"status":"success","message":""}`.

#### E24 GET /api/provider/category_tree
Active root categories (`is_active=1, parent_id IS NULL`). 200 `{"data":[R-CategoryTree...],"status":"success","message":""}`.

#### E67 GET /api/provider/categories/{category_id?}
- If a valid Bearer token is sent: categories whose id is in `provider_categories(user_id=me)` → 200 `{"data":[R-ProviderCategory...],"status":"success","message":null}` (**`message` is JSON `null`** here). `category_id` ignored.
- Without token: no `category_id` → active roots having children; with `category_id` → `categories where parent_id = category_id` → 200 `{"data":[R-ClientCategory...],"status":"success","message":""}`.

#### E68 GET /api/provider/category/{category_id}/products (public)
Query: `category_id` (overrides path), `sorted` (`new_arrival` → created_at desc, else id desc), `color_ids`, `size_ids`, `features` (arrays or JSON strings; features items `{feature_id,value_id}`), `page`.
Logic: path category findOrFail (404-MNF); leaf categories under the selected one; products whose `category_products` ∈ leaves (or = category if leafless). If ROOT has_color && has_size → applies detail filters and a JOIN written as `': products.id'` → **SQL error → 500 always**. If root has neither → `ORDER BY {column} {dir}`. If root has exactly one → no ORDER BY. No verification/visibility/provider filter (returns every product incl. pending/children of all providers).
200 paginated (20): `{"data":[R-HelpProduct...],"links":{…},"meta":{…},"status":"success","message":""}` (§3.2).

#### E69 GET /api/provider/provider/categories
Requires a token in practice (no token → `null->providerCategory()` → 500, probe-verified). Categories with id in user's `provider_categories.category_id`, each eager-loading only those children that are in the user's `category_provider`.
200 `{"data":[R-ClientCategory...],"status":"success","message":""}` — note `sub_categories` uses the constrained eager-loaded `children` only at the first level; deeper levels are unconstrained.

#### E70 GET /api/provider/provider/categories/{category_id}
Token required in practice. User's `category_provider` categories with `parent_id = category_id`, ordered by `ordering asc`. 200 `{"data":[R-ClientCategory...],"status":"success","message":""}`.

#### E71 GET /api/provider/provider_clients
Users who placed orders with `provider_id = auth id`. **Without token `auth id` is null → returns clients of orders whose provider_id IS NULL**.
200 `{"data":[R-SimpleClient...],"status":"success","message":""}`.

#### E72 GET /api/provider/reject_reasons
Query `type` (optional, exact match). Latest first. 200 `{"data":[{"id":int,"name":string,"type":string?,"desc":string?,"created_at":"Y-m-d"}],"status":"success","message":""}`.

#### E73 GET /api/provider/category/{category_id}/filter
Category findOrFail. `root` = top ancestor.
200 (resource + `additional` merged with `array_merge_recursive`, so `sort` lands INSIDE `data`):
```json
{"data":{"sizes":[R-Size...],"features":[R-Feature...],"colors":[R-Color...],
         "sort":[{"key":"new_arrival","value":"<api.sort.new_arrival>"},{"key":"recommended","value":"<api.sort.recommended>"}]},
 "status":"success","message":""}
```
`sizes` = sizes of category + ancestors (unique) if root.have_size else `[]`; `features` = features of category + ancestors (unique); `colors` = **all colors if root.have_size** (bug: tests have_size, but list fetched only when have_color → if have_size && !have_color → 500), else `[]`. Sort labels: new_arrival "الأحدث"/"New arrival"; recommended "مقترح"/" Recommended".

### Products — provider-product linkage (E25–E31)

#### E27 GET /api/provider/products
Query: `category_id` (optional), `page`. Products (soft-deleted excluded) having a `provider_products` row for me, optional category filter, latest, paginate 20.
200 paginated `{"data":[R-PPD (Product variant)...],"links","meta","status":"success","message":""}`.

#### E29 GET /api/provider/products/{product}
`ProviderProduct::findOrFail(id)` — **no ownership check**. 200 `{"status":"success","data":R-ProviderProduct,"message":""}`.

#### E28 POST /api/provider/products / E30 PUT /api/provider/products/{product}
Rules (`$status` = `nullable` when route param `product` present, else `required`):
```
is_active                                   nullable|in:0,1
ordering                                    nullable|numeric
product_id                                  {status}|exists:products,id
product_details.*                           nullable|array|min:1
product_details.*.provider_product_detail_id nullable|exists:provider_product_details,id
product_details.*.product_detail_id         nullable|exists:product_details,id,product_id,{product_id}
product_details.*.quantity                  {status}|numeric|min:1
product_details.*.price                     {status}|numeric|min:1
product_details.*.is_offer                  {status}|in:0,1
product_details.*.percentage                nullable|numeric|min:1
```
Store logic (transaction): `provider_products.updateOrCreate({provider_id:me, product_id},{is_active, ordering})`; per detail `provider_product_details.updateOrCreate({product_id, product_detail_id|null, provider_id},{quantity, price, price_after: is_offer==1 ? price − price*percentage/100 : price, is_offer, percentage|null, …})`. Missing `percentage` with is_offer=1 → warning → caught → 422.
200 `{"status":"success","data":R-ProviderProduct,"message":"<api.messages.added_successfully>"}` ("تم الاضافه بنجاح"/"added successfully"). Exception → 422 something_went_wrong.
Update logic: `ProviderProduct where id, provider_id=me` firstOrFail (404-MNF); update is_active/ordering only when non-null; per detail updateOrCreate keyed additionally by `id = provider_product_detail_id|null`.
200 `{"data":R-ProviderProduct(refreshed),"status":"success","message":"<api.messages.edited_successfully>"}`.

#### E31 DELETE /api/provider/products/{product}
ProviderProduct (mine) firstOrFail → delete (PPDs cascade by FK). Then returns my provider products in `request.category_id` or the first category from E23's query, paginate 20:
200 `{"data":[R-SimpleProductV1 branch1...],"links","meta","status":"success","message":"<api.messages.deleted_successfully>"}`.

#### E25 DELETE /api/provider/product_detail/{id}
PPD where id & provider_id=me firstOrFail. If its ProviderProduct has ≤1 details → delete the ProviderProduct; delete the PPD. Response identical to E31.

#### E26 DELETE /api/provider/products/images/{image}
`ProductMedia::findOrFail` — **no ownership check**. Soft-deletes the row, deletes the file (`images/products/{pid}/{file}` or `{pid}/{details_id}/{file}`).
200 `{"status":"success","data":null,"messages":"<api.messages.deleted_successfully>"}` — **key is `messages` (plural)**. Failure → 422 `{"status":"fail","data":null,"messages":"…something_went_wrong…"}`.

### Own products v1 (E32–E36) and v2 (E74–E78)

Shared request `OwnProductRequest` (create when route param `own_product` absent → `$status='required'`; update → `nullable`, and `Product::findOrFail(own_product)` runs inside `rules()` → 404-MNF). Input additions before validation: `added_by_id`, `slug` (not validated, not used).
```
images        {status}|array
images.*      {status}|image|mimes:jpg,jpeg,png
category_ids  {status}|array|min:1
category_ids.* nullable|exists:categories,id
price         {status}|numeric|gt:0
offer_price   nullable|numeric|gt:0|lt:price
quantity      {status}|numeric|gt:0
limit_num     {status}|numeric|gt:0
code          nullable|string|min:3|max:1000|unique products.code (ignoring this product, its children, its parent and the parent's children — incl. trashed)
ar.name, en.name  {status}|string|between:2,255
ar.desc, en.desc  {status}|string|between:2,500
```
Pre-validation hard checks (thrown as HTTP 422 `{"status":"fail","data":null,"message":…}` BEFORE field validation, in this order):
- for each `product_details[]` item: features value mismatch → `dashboard.error.value_id_not_true` ("تأكد من وجود هذه القيمة"/"value not found"); both detail `media` and `products_image` → `add_picture_details_or_product`; create without either → `image_required` ("الصورة مطلوبة"/"image required"); `color_id` but root.have_color false → `you_cant_add_color_in_this_category`; `size_id` but root.have_size false → `you_cant_add_size_in_this_category`.
- `category_ids` whose roots differ → `dashboard.error.root_not_true` ("تأكد من وجود الاقسام  المضافه في نفس القسم الرئيسي"/"Make sure that the added categories are in the same main category."). An unknown first category id → `root(null)` → 500 (before `exists` validation runs).
Images: `ProductObserver::saved` uploads every `images[]` file to `images/products/{id}/{hash}` and inserts `product_media{option:'product',media_type:'image'}` **on every Product save** (also `size_guide` single file → option `size_guide`, replacing the previous one).

#### E32 GET /api/provider/own_products (v1)
Query: `keyword`, `code`, `category_ids[]`, `sorted` (`most_popular`, `least_popular`, `old_to_new`, `new_to_old`; others ignored), `page`.
Logic: `products where provider_id=me` (+not deleted). `keyword` adds `code = kw OR name LIKE %kw% OR desc LIKE %kw%` **ungrouped** (OR leaks other providers' products matching name/desc). `most_popular/least_popular` add joins with unqualified `provider_id`/`created_at` → **ambiguous column → 500**. Always ends with `latest()->paginate(16)`.
200 paginated(16) `{"data":[R-SimpleProductV1 branch2...],"links","meta","status":"success","message":""}`.

#### E34 / E76 GET own_products/{own_product}
`Product::findOrFail` (no ownership; soft-deleted → 404-MNF). v2 eager-loads pending children/parent (no shape change). 200 `{"status":"success","data":R-HelpProduct,"message":""}`.

#### E33 POST /api/provider/own_products (v1)
Transaction: product = `{ar:{name,desc}, en:{name,desc}, code}` created with `provider_id=me` (verification_status DB default `pending`); images via observer; `provider_products {product_id, provider_id:me, is_active:1}`; `product_details {price, offer_price, quantity}` (**no limit_num in v1**); `provider_product_details {quantity, limit_num, price, price_after: offer_price, is_offer: offer_price?1:0, percentage: offer_price ? (price−offer)/price*100 : null, provider_id, product_id, product_detail_id:null, provider_product_id}`; `category_products` sync.
200 `{"status":"success","data":R-HelpProduct,"message":"<dashboard.messages.success_add>"}` ("تمت الإضافة بنجاح"/"added successfully"). Exception → 422 `{"status":"fail","data":null,"messages":"<dashboard.messages.something_went_wrong_please_try_again>"}` (key `messages`; text is Arabic in BOTH locales).

#### E35 PUT /api/provider/own_products/{own_product} (v1)
No ownership check. Transaction: product update (translations + code; observer appends new images); **all** `product_details` rows updated with present `price/offer_price/quantity/limit_num` (query update); if `offer_price` present → first PPD gets those + `price_after=offer_price, is_offer=1` (percentage NOT recomputed); else `product_details.offer_price=null`, first PPD `price_after=null, is_offer=0`. `category_ids` sync if sent.
200 `{"status":"success","data":R-HelpProduct(refreshed),"message":"<dashboard.messages.success_update>"}` ("تم التعديل بنجاح"/"update successfully"). Exception → **`dd($e)` → 500 dump**. Product without PPD → 500.

#### E36 / E78 DELETE own_products/{own_product}
No ownership check. Soft-deletes the product; `ProductObserver::deleted` deletes size_guide/product media rows+files. Then `auth user->providerProducts()->where('product_id',id)->delete()` — this targets the **products** table through the pivot (soft-delete scope) and is a no-op; `provider_products` rows are NOT deleted. v2 also soft-deletes `children` (query-level, no observer).
200 `{"data":null,"status":"success","message":"<api.messages.deleted_successfully>"}`.

#### E74 GET /api/v2/provider/own_products
As E32 (no `sorted` switch for top_rate etc., same broken joins for most/least popular) plus:
- `verification_status` filter: `accepted`→`verified`, `refused`→`rejected`, other values literal.
- `parentsOnly()` (`parent_id IS NULL`) unless `verification_status` ∈ {pending, refused, rejected}.
200 paginated(16) `{"data":[R-SimpleProductV2...],"links","meta","status":"success","message":""}`.

#### E75 POST /api/v2/provider/own_products
As E33 but explicitly `verification_status='pending'`, and `product_details` also gets `limit_num`. Same responses (E33).

#### E77 PUT /api/v2/provider/own_products/{own_product}
Flow:
1. `Product::findOrFail` (no ownership).
2. If product is a child (`parent_id` set) → direct update.
3. Else if it has a `pending` child → **422** `{"status":"error","data":null,"message":"This product has pending changes that need to be reviewed first. Please wait for the pending changes to be approved or rejected before making new updates.","has_pending_update":true,"requires_action":false}` (status literal `"error"`, English only).
4. Else if not `verified` OR no trackable change → direct update. Trackable change = any of: non-null `ar/en.name|desc` differing (trimmed) from current; `code`/`is_active` present and `!=`; `price|offer_price|quantity|limit_num` present and differing from the first product_detail (float compare; null vs value counts as change); `category_ids` present and sorted int set differs; `images` or `size_guide` file present.
5. Else create a pending child (ProductVerificationService::createChildProduct): clone product row (parent_id=id, status pending, verified_by null) with translations overridden by request; clone first product_detail with request overrides; clone first provider_product and first PPD (with offer/percentage/quantity/limit/price overrides); categories = request or parent's; if no `images` uploaded, copy parent's media files+rows to the child folder. Observer: child created then saved again → **uploaded images are inserted TWICE for the child**.
Direct update: product translations (code NOT updated in v2), product_details/PPD as E35, categories, and if product was `rejected` → set `pending` (second save → images uploaded twice). Not wrapped in try for `DB::commit` errors.
Responses:
- direct: 200 `{"status":"success","data":R-HelpProduct,"message":"<dashboard.verification.changes_approved>","verification_required":false}` (EN "Changes approved"; AR file lacks the key → falls back to EN).
- child: 200 `{"status":"success","data":R-HelpProduct(child),"message":"<dashboard.verification.changes_submitted_for_verification>","verification_required":true,"changed_fields":{"basic_info":{"label":"Basic Information","fields":["ar.name",…]},"pricing":{"label":"Pricing Information","fields":[…]},"inventory":{…},"categorization":{…},"media":{…}}}` — only categories with changes appear (`changed_fields` is `[]` when empty).
- exception → 422 `{"status":"fail","data":null,"messages":"<dashboard.messages.something_went_wrong_please_try_again>"}`.

### Orders (E37–E46)

#### E37 GET /api/provider/orders
Query: `pay_type`, `from_date` (+`to_date`, default today; `whereDate` inclusive), `status` (`canceled` → client_cancel/provider_cancel/provider_reject; `returned` → `item_returned=1`; else exact), `user_id`, `page`.
Pagination: `latest()->paginate()` (Order default **15/page**) but the collection is embedded in `response()->json`, so **no `links`/`meta` are returned — only the current page's items**.
200 (probe-verified):
```json
{"data":[R-Order...],"status":"success","message":"",
 "available_status":[
  {"key":"pending","value":"<api.orders.status.pending>","status":["pending"]},
  {"key":"preparing","value":"…","status":["preparing"]},
  {"key":"exit_from_the_store","value":"…","status":["exit_from_the_store"]},
  {"key":"in_the_way","value":"…","status":["in_the_way"]},
  {"key":"delivered","value":"…","status":["delivered"]},
  {"key":"finished","value":"…","status":["finished"]},
  {"key":"canceled","value":"…","status":["client_cancel","provider_cancel","provider_reject"]},
  {"key":"returned","value":"…","status":["returned"]}]}
```

#### E39 GET /api/provider/orders/{order}
`Order where id, provider_id=me` firstOrFail (404-MNF). 200 `{"data":R-Order,"status":"success","message":""}`.

#### E38/E40/E41, E45/E46
Controller methods do not exist → `BadMethodCallException` → 500. Keep as 500 (or 404/405) — no client can depend on success.

#### E42 POST /api/provider/change_status/{order_id}
Rules: `status required|in:preparing,exit_from_the_store,provider_reject,in_the_way,provider_cancel,client_cancel,delivered,finished`. Only when status ∈ {`provider_reject`, `client_cancel`} (the list contains `'provider_cancel '` with a trailing space, so provider_cancel is NOT included):
```
rejected_reason  required_without:reject_reason_id|string|max:225|min:2
reject_reason_id required_without:rejected_reason|numeric|exists:reject_reasons,id
```
Per status (all updates also pass a `status_times` key that is **silently dropped — `order_status_times` is never updated by the provider**):
| status | guard query (404-MNF if none) | action | success `message` key |
|---|---|---|---|
| preparing | `Order::firstOrFail()` (ANY order exists) | `Order::findOrFail(id)` → status=preparing (**no ownership/state check**) | dashboard.provider.order.preparing ("تم قبول الطلب"/"order accepted") |
| exit_from_the_store | mine, status=preparing, id | status=exit_from_the_store | **dashboard.provider.order.in_the_way** ("الطلب في الطريق"/"order in the way") |
| provider_reject | mine, status=pending, id | transaction: status, reject_reason_id, provider_reject_reason; restock every item (`provider_product_details.quantity += item.quantity`); refund client if (card & paid) or wallet | dashboard.provider.order.provider_reject ("تم رفض الطلب"/"order rejected") |
| in_the_way | `where provider_id=me` (any of mine) | `findOrFail(id)` → in_the_way (no ownership) | dashboard.provider.order.in_the_way |
| provider_cancel | mine, id, status not in finished/client_cancel/provider_reject/delivered | **always 500** (`$order->update()` called on the id string) | – |
| delivered | any of mine | findOrFail(id) → delivered + `is_payment='paid'` | dashboard.provider.order.delivered ("تم استلام الطلب"/"order delivered") |
| finished | any of mine | transaction: finished; non-cash → credit provider `total_price − app_price` (wallet tx type `charge`); cash → debit provider `app_price` (type `withdrawal`, balance may go negative) | dashboard.provider.order.finished ("تم إنهاء الطلب"/"order finished") |
| client_cancel | – | none | 200 `{"status":"fail","data":null,"message":""}` |
Wallet refund/credit writes `wallet_transactions {user_id, wallet_id, balance_before, balance_after, amount, type}` then `wallets.balance += / -= amount` (500 if the target has no wallet). Refund amount to a client = `order_prices.total_price`.
Notification to `order.user` (`ChangeOrderStatusNotification`, sync): DB notification `{sender_data:{id,full_name,avatar} of auth provider, title:{ar,en}, body:{ar,en}, notify_type:"provider", notify_status:<new status>, notify_id:<order id>}` + FCM v1 push to each of the client's android/ios device tokens (title/body in `client.locale ?? 'en'`; android sound `res_audio.mp3`, channel `home_food`; data `click_action: FLUTTER_NOTIFICATION_CLICK`; ios apns sound `notification_sound.mp3`). Titles/bodies: `dashboard.provider.order.notifications.title|body.{status}` with `:order_id`, `:provider_name` = `order.provider.store_name` — `order.provider` is a **User**, which has no store_name → placeholder replaced by empty string.
Success 200: `{"status":"success","data":R-Order(refreshed),"message":<per table>}`.

#### E43 POST /api/provider/change_return_status/{item_id}
```
status          required|in:accepted,rejected
rejected_reason (required if status=rejected, else nullable)|string|max:225|min:2
```
Guard: `return_order_items where id, status='pending'` whose returnOrder→order→provider(User).id = me, firstOrFail (404-MNF).
- accepted: price = returned_price, or `returned_price * coupon_percentage / 100` when the order has a coupon; item status accepted; `order_items {item_returned:1, returned_quantity, returned_price:price, total_price_after_returned: item.total_price − price}`; `orders.item_returned=1`; `order_prices {returned_price += price, total_price_after_returned = (prev ?? total_price) − price}`; notify client (ChangeReturnOrderStatusNotification: `notify_status:"accepted"`, `notify_id:<return item id>`); restock PPD `+= returned_quantity`; if pay_type card or wallet → credit client (`charge`) and debit provider (`withdrawal`) by price. No transaction.
- rejected: status rejected, `reject_reason = null` (**the validated `rejected_reason` is discarded**); notify client.
Success 200: `{"status":"success","data":R-ReturnOrderItem,"message":"<dashboard.provider.order.accept_return|reject_return>"}` (accept "تم قبول طلب الإسترجاع"/"The return request has been accepted"; reject "تم رفض طلب الإسترجاع"/"The return request has been rejected"). Notification text gaps: AR lacks `title/body.accept_return` (falls back to EN); EN lacks `body.reject_return` (literal key).

#### E44 GET /api/provider/return_orders
All return orders of my orders, latest, no pagination. 200 `{"data":[R-ReturnOrder...],"status":"success","message":""}`.

### Wallet (E47–E50)

#### E47 GET /api/provider/wallet_transations
Last 4 of my wallet_transactions by id desc. 200 (probe-verified) `{"status":"success","message":"","data":[R-WalletTransaction...],"balance":<float|0>,"currency":"SAR|ر.س"}`.

#### E48 GET /api/provider/all_transations
All, id desc. 200 `{"status":"success","message":"","data":[R-WalletTransaction...]}`.

#### E49 POST /api/provider/charge
```
transaction_id required|string
amount         required|numeric|min:1|max:{setting('max_charge') ?: 10000}
```
No payment verification. Transaction: wallet firstOrCreate; tx `{type:'charge', balance_before: balance?:0, balance_after: balance+amount, amount, wallet_id, transaction_id}`; balance += amount.
200 `{"status":"success","message":"<api.messages.charge_wallet_successfully>","data":R-WalletTransaction}` ("تم الشحن بنجاح"/"Charge wallet successfully"). Exception → 422 something_went_wrong.

#### E50 POST /api/provider/withdrawals
Checks run inside `rules()` BEFORE validation, each throws 422 `{"status":"fail","message":…,"data":null}`:
1. wallet balance (0 if none) < `amount` → `api.messages.no_balance_withdrawal` ("لا يوجد رصيد كافي للسحب"/"There is not enough balance to withdraw").
2. a `pending` withdrawal exists → `api.messages.you_have_another_withdrawals_request_still_pending`.
Then:
```
amount         required|numeric|min:1
iban           required|max:225
bank_name      required|max:225
city           nullable|max:225
branch         nullable|max:225
account_number required|max:225
```
Creates `withdrawals {validated…, user_id, currency:'EGP', status:'pending'}` (balance NOT debited).
200 `{"status":"success","message":"<api.messages.wait_withdrawal>","data":null}` ("إنتظر تأكيد عملية السحب"/"Wait for the withdrawal confirmation").

### Rates (E51)
`provider_product_rates where provider_id=me` latest, no pagination. 200 `{"data":[R-MyRate...],"status":"success","message":""}`.

### Notifications (E52–E55)
- E53 GET notifications: `notifications()` (ordered `created_at desc`) paginate **20**; THEN marks ALL the user's notifications read (response shows pre-update `read_at`). 200 paginated `{"data":[R-Notification...],"links","meta","status":"success","message":""}` (probe-verified).
- E54 GET notifications/{id} (uuid): own notification findOrFail (404-MNF); marks read if unread. 200 `{"data":R-Notification,"status":"success","message":""}`.
- E55 DELETE notifications/{id}: own findOrFail, delete. 200 `{"data":null,"status":"success","message":"<api.messages.deleted_successfully>"}`.
- E52 DELETE delete_all_notifications: delete all. 200 `{"status":"success","message":"<deleted_successfully>","data":null}` (key order status, message, data).

### Search (E56–E58)
- E56 GET search: query `name`, `category_id`, `page`. Requires the user's first `provider_categories` row (`providerCategory->catgeory`) → **500 if none**. Leaf categories under it (or under `category_id`). SQL: `is_active=1 AND category IN leaves AND name LIKE %name% OR desc LIKE %name%` (OR ungrouped → any product whose desc matches, across all providers), latest, paginate 20. If `3 <= strlen(name) < 180` and no existing `searches` row with same name+user → insert. 200 paginated `{"data":[R-HelpProduct...],"links","meta","status":"success","message":""}`.
- E57 GET get_search_history: 200 `{"data":[{"id":int,"name":string?}...],"popular":[{"name":"…"} x≤5 (global, grouped by name, COUNT desc)],"status":"success","message":""}`.
- E58 GET clear_search_history: optional `search_id` → delete that one, else all of mine. 200 `{"data":[],"status":"success","message":""}`.

### Static content & lookups (E59–E66)
- E59/E60/E61 about/terms/policy: ordered `ordering asc`. 200 `{"data":[{"id":int,"title":string?,"desc":string?,"image":url|null (media whose option == current locale),"created_at":"Y-m-d"|null}],"status":"success","message":""}`.
- E62 GET contact: 200 (probe-verified) `{"data":{"lat":"","lng":"","description_location":"","phone":"","email":"","whatsapp":"","ios_link":"","android_link":"","social":{"facebook":"","twitter":"","instagram":"","youtube":"","pinterest":"","snapchat":"","tik_tok":""}},"status":"success","message":""}` — every value `(string) setting(key)`; missing → `""`; `phone` = first element of the JSON array stored under `phones`.
- E63 POST contact:
  ```
  full_name  nullable|string|between:2,250
  phone_code nullable|exists:countries,phone_code
  phone      nullable|numeric|digits_between:10,23
  email      nullable|email
  title      nullable|string|between:2,250
  content    required|string|between:2,10000
  user_id    nullable|exists:users,id   (overwritten with auth id when a token is sent)
  ```
  `contacts` insert; with a token, model mutators overwrite full_name/email/phone/user_id from the auth user; without a token `user_id` mutator never sets the column. 200 `{"status":"success","data":null,"message":"<api.messages.send_successfully>"}` ("تم الإرسال بنجاح"/"Send successfully").
- E64 countries: all, `created_at desc`. E65 `country/{id}/cities`: cities of country, created_at desc. E66 `city/{id}/districts`: districts of city, created_at desc. 200 `{"data":[R-Country|R-City|R-District...],"status":"success","message":""}` (unknown parent id → `[]`, not 404).

---

## 3. Common envelope, helpers, error formats

### 3.1 Envelope variants (must be reproduced per endpoint, key order as listed)
1. Hand-built: `{"status":"success"|"fail","data":…,"message":"…"}` — key order varies per endpoint (e.g. E12/E13 put `data` first; E52 `status,message,data`). JSON object key order is not semantically significant for the clients, but keep it for byte-level diffs.
2. Resource + `additional`: `{"data":…,"status":"success","message":""}` (data first, extra keys after).
3. Paginated resource collection: `{"data":[…],"links":{…},"meta":{…},"status":"success","message":""}`.
4. Extra top-level keys on some responses: `dev_message` (E01/E02/E04/E05), `is_active`/`is_ban`/`is_verify`/`token`/`register_complete_step` (E05 403s), `is_active` (E07), `available_status` (E37), `balance`/`currency` (E47), `popular` (E57), `verification_required`/`changed_fields`/`has_pending_update`/`requires_action` (E77).
5. Anomalies: `"messages"` instead of `"message"` (E26, E33/E35/E75/E77 failure); `"status":"error"` (E77 pending-child); `"message":null` (E67 with token).
There is no shared response trait/helper — every controller builds its own envelope.

### 3.2 Pagination (Laravel 8 `PaginatedResourceResponse`)
```json
"links":{"first":"http://host/api/provider/notifications?page=1","last":"…?page=N","prev":null|"…","next":null|"…"},
"meta":{"current_page":1,"from":1|null,"last_page":1,"links":[{"url":null,"label":"&laquo; Previous","active":false},{"url":"…?page=1","label":"1","active":true},{"url":null,"label":"Next &raquo;","active":false}],"path":"http://host/api/provider/notifications","per_page":20,"to":1|null,"total":0}
```
`from`/`to` null on empty page. URLs use the request scheme/host + path and carry only `page` (other query params such as `category_id`/`keyword` are NOT appended; `appends()` is never called). Labels are translated: AR `"&laquo; السابق"` / `"التالي &raquo;"`; EN `"&laquo; Previous"` / `"Next &raquo;"`. `page` query param selects the page. Page sizes: E27/E31/E25/E56/E68/E53 = 20; E32/E74 = 16; E37 = 15 but with NO links/meta.

### 3.3 Validation error format (Laravel default, status 422)
```json
{"message":"The given data was invalid.","errors":{"field":["<translated message>", "..."], "other_field":[...]}}
```
- `message` is the hardcoded English string in BOTH locales.
- Messages come from `resources/lang/{locale}/validation.php`; attribute names come from that file's `attributes` (EN file contains several Arabic attribute names, e.g. probe: `"The حقل الدولة field is required."`, `"The حقل كلمة المرور field is required."`). Port the PHP lang files verbatim.
- Array fields use dotted keys (`"product_details.0.price"`, `"category_ids.1"`).
- Only rendered as JSON when the request expects JSON; otherwise Laravel 302-redirects back.
- Exceptions to this format: requests that throw `HttpResponseException` in `rules()` (E50, OwnProductRequest checks) return `{"status":"fail",…}` 422; `firstOrFail()` inside `rules()` (E01, E07, E08, E03, E09, E34/E35/E77 update) returns 404-MNF before validation.

### 3.4 Exception → HTTP mapping (`app/Exceptions/Handler.php`)
| Exception | wantsJson | Response |
|---|---|---|
| HttpException 404 (unknown route) | yes | 404 `{"status":"fail","message":"الصفحة غير موجودة","data":null}` (probe-verified) |
| HttpException 403 | yes | 403 `{"status":"fail","message":"ليس لديك صلاحيات الدخول","data":null}` |
| any other HttpException (405 wrong verb, **429 throttle**, 419…) | yes | **403** `{"status":"fail","message":"الصفحة غير موجودة","data":null}` (Retry-After / X-RateLimit headers lost) |
| HttpException | no | HTML views (404/403) or abort(404) |
| ModelNotFoundException | any | 404 `{"status":"fail","message":"لم يتم العثور علي بيانات","data":null}` |
| AuthenticationException | yes | 401 `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` |
| AuthenticationException | no | redirect to undefined route → 500 HTML |
| ValidationException | expectsJson | 422 (3.3) |
| other | – | 500 (debug JSON or `{"message":"Server Error"}`) |
Successful responses carry `X-RateLimit-Limit: 60` and `X-RateLimit-Remaining` headers (throttle middleware).

### 3.5 Localisation
- `setLocale` middleware: `app()->setLocale(<raw Accept-Language header>)` if the header is non-empty, else `ar`. No parsing. Consequences:
  - Header `ar` / `en` → that locale.
  - Any other simple tag (`fr`, `en-US`) → trans() lookups fall back to `en` (fallback_locale); translatable model attributes (`name`, `title`, …) have NO fallback (`use_fallback=false`) → `""`/null; NotificationResource → 500.
  - A header containing `,` `;` `=` (browser default like `en-US,en;q=0.9`) → Carbon's translator rejects it → **500 on every provider route** (probe-verified: `Invalid "en_US,en;q=0.5" locale.`). So the portal/app must be sending a bare `ar`/`en`.
- The `lang` query param is NOT used. `users.locale` is only used to pick FCM push language.
- `trans()` with a missing key returns the key string itself (e.g. `"api.messages.not_modified_try_again"`). AR missing keys fall back to EN; EN missing keys return the key.
- Currency label is `api.messages.EGP` but the text is Saudi Riyal: AR `ر.س`, EN `SAR`.

Key message catalogue used by provider endpoints (AR / EN):
| key | AR | EN |
|---|---|---|
| api.messages.something_went_wrong_please_try_again | لم يتم حفظ البيانات رجاء المحاولة مره أخرى | The data was not saved, please try again |
| api.messages.edited_successfully | تم التعديل بنجاح | " Updated Successfully" (leading space) |
| api.messages.added_successfully | تم الاضافه بنجاح | added successfully |
| api.messages.deleted_successfully | تم الحذف بنجاح | deleted successfully |
| api.messages.send_successfully | تم الإرسال بنجاح | Send successfully |
| api.messages.please_try_new_password | من فضلك قم بإضافة كلمة مرور جديدة | please try new password |
| api.auth.sent_code_successfully | " تم إرسال الكود بنجاح" | code sent successfully |
| api.auth.code_is_true | الكود المدخل صحيح | (missing → key) |
| api.orders.status.* | طلب جديد، طلب مقبول، طلب خرج من المتجر، طلب في الطريق، طلب تم تسليمه، طلب منتهي، طلب تم رفضه من المحل، طلب ألغي من قبل العميل، طلب ألغي من قبل المحل، طلب مرتجع، مقبول، مرفوض، (canceled) طلب ملغي او مرفوض | new order, accepted order, order exit from the store, in the way, delivered order, finished order, rejected order by shop, canceled order by client, canceled order by shop, returned order, accepted, rejected, canceled or rejected order |
| api.orders.pay_type.cash/card/wallet | نقدي / بطاقة اِئْتمان / محفظة | (missing → key) |
| api.orders.not_paid / paid | لم يتم الدفع / تم الدفع | not paid / paid |
Full source: `resources/lang/{ar,en}/api.php`, `dashboard.php` (keys `provider.order.*`, `messages.*`, `verification.*`, `error.*`).

### 3.6 Authentication (JWT)
- `Authorization: Bearer <token>` (tymon also accepts `?token=` query param and cookie by default parsers).
- HS256 with `JWT_SECRET`; `ttl = null` → **no `exp` claim; tokens never expire**; required claims `iss, iat, nbf, sub, jti`; `prv` = sha1 of `App\Models\User` (`lock_subject=true`); `sub` = user id as string; `iss` = full URL of the request that minted it. Blacklist enabled (grace 0) — logout invalidates by `jti`. Probe token payload: `{"iss":"http://localhost/api/provider/profile","iat":…,"nbf":…,"jti":"…","sub":"2","prv":"23bd5c8949f600adb39e701c4008872db7a5976f"}`.
- **The .NET service must accept already-issued Laravel tokens** (same secret, same claim checks, honour the existing blacklist store) or every logged-in app user is logged out.

### 3.7 Side-effect helpers
- `pushFcmNotes($data, $userIds)`: FCM HTTP v1 (`projects/ewanapp-119ff`), OAuth token minted per send from `FIREBASE_CREDENTIALS` (base64 JSON). Only `android` and `ios` device types (huawei ignored). Payload uses only `title`/`body`; extra data keys are not sent.
- `send_sms($mobile,$msg)`: OurSMS form POST `{token, src:'Ewan-Q', dests:'966'.$mobile, body}`.
- Uploads (`uploadImg`): images re-encoded via Intervention (same dimensions, aspect kept), stored as `images/{folder}/{hashName}`; GIFs stored raw as `{uuid}___{originalName}`.

---

## 4. Migration gotchas (must be reproduced byte-for-byte unless marked)

1. **Unknown attributes are silently dropped** on create/update (Laravel 8 guarded-column check). `status_times`, `profile_date`, `avatar`, `country_id` on users, `category_id(s)`/`image` on providers, `'user_id '` (trailing space), PPD `offer_price` — no error, no write.
2. **`order_status_times` is never updated by provider status changes** (key `status_times` dropped). `order_status[].status` therefore stays `waiting` for past steps except `pending` (`done`) and the current one (`in_progress`). `orderStatus()` uses `strpos` on the raw JSON text.
3. Floats serialize like PHP `json_encode`: whole numbers without `.0` (`0`, `150`), otherwise shortest round-trip (`12.5`). Ints from `(int)` casts; raw DB doubles stay floats. `offer_price` in R-HelpProductDetail is truncated to int. `dev_message` is an int in E01/E05 but a string in E02/E04.
4. Non-ASCII is emitted as `\uXXXX` and `/` as `\/` (PHP default) — semantically equal JSON; only matters for byte diffs.
5. `Accept-Language` is used raw as the locale; complex headers → 500; unknown simple tags → EN messages + empty translated model fields. Port must not "improve" this in a way that changes `ar`/`en` behaviour; making complex headers not crash is safe.
6. Default for missing header = `ar`. Model-translated fields use `use_fallback=false` (missing translation → `""` via `(string)` or `null`, and direct `->translate(x)->name` → 500).
7. 401/404 JSON bodies are always Arabic; validation `message` is always English "The given data was invalid."; EN validation attribute names partly Arabic.
8. Wrong-credential login is **402**, not 401. Admin login attempt returns **200** with `status:"fail"`. 403 bodies for inactive/incomplete accounts carry extra top-level keys (and a working token when step 1 is incomplete).
9. `firstOrFail()` in FormRequest `rules()` → 404 before any field validation (E01/E03/E07/E08/E09 when phone/country not found).
10. Phone normalisation: `filter_mobile_number` (Arabic-Indic digits → ASCII, strip one leading 0) vs `validateIfPhoneStartWithZero` (strip only); `phone_code` is derived from `country_id` and client value ignored in most auth requests.
11. OTP codes are fixed `1111` unless `setting('use_sms_service')=='enable'`; codes are returned in `dev_message`/`data.code`. Keep for parity (clients/QA may rely on it) — flag security.
12. E37 orders list: paginated 15/page but returns **no links/meta**; clients must page via `?page=` blindly.
13. `NotificationResource`: `title`/`body` flattened to the current locale only when both are `{ar,en}` arrays, `order_id` appended; base keys override data keys; listing marks all as read after reading; `created_time` localized relative time.
14. `R-ReturnOrder.images` is a JSON object keyed `"1","2",…` (or `[]` when empty).
15. `R-WalletTransaction.object` always describes the auth user; `create_time` uses `H:i a` (e.g. "14:05 pm"); key `create_at`.
16. `is_pay_his_arrears` uses PHP loose comparison against a possibly-missing setting (see §2.A formula) and is computed from the AUTH user's wallet.
17. `icon` for `exit_from_the_store` is `null`; `pay_type_trans` in EN is the raw key string.
18. `exit_from_the_store` success message uses the `in_the_way` text.
19. `provider_cancel` always 500 (bug — safe to fix only if the fix returns the same success shape as other transitions; current clients can only have seen 500).
20. `preparing`/`in_the_way`/`delivered`/`finished` do not verify that the order belongs to the caller or its current state (security bug; fixing changes behaviour only for malicious calls).
21. Notification `provider_name` placeholder resolves to `""` (`order.provider` is a User without `store_name`).
22. Missing controller methods (E38, E40, E41, E45, E46) → 500.
23. `messages` (plural) key on E26 and on own-product failure responses; `status:"error"` on E77 pending-child; `message:null` on E67 with token.
24. CategoryWithAllChildrenResource omits `children` when empty; other recursive category resources always emit `sub_categories` (possibly `[]`).
25. Image URLs: uploaded → `{APP_URL}/storage/...` (disk URL); defaults/icons → request host (`asset()`), e.g. `http://localhost/dashboardAssets/images/backgrounds/avatar.jpg`. Product media path segments differ by `option`.
26. ProductObserver uploads `request()->images` on EVERY product save → duplicate media on v2 child creation and on v2 direct update of a rejected product (bug; decide consciously).
27. Own-products and products endpoints lack ownership checks (show/update/destroy, image delete, provider product show) and the keyword `OR` leaks other providers' products; E71 without token lists clients of provider-less orders. Fixing is a behaviour change visible only to cross-tenant calls.
28. `most_popular` / `least_popular` sort on own_products → 500 (ambiguous columns); E68 with color+size root → 500 (malformed join); E73 colors bug; E56 requires a `provider_categories` row.
29. PPD/Product `percentage` accessor = `offer/price*100` and throws on price 0 → 500; `R-PPD.price_after` always 0 for Product models.
30. Withdrawal/insufficient-balance checks run before field validation and return the custom 422 envelope.
31. `edit_password`/`update_lang` failures return **401** (not 422).
32. JWT: no expiry, `prv` claim, blacklist on logout, new token minted on every `GET /profile`, `POST /profile`, login, verify, second step.
33. Method override via `_method` must work (multipart updates).
34. Rate limit 60/min/user-or-IP; exceeding it yields 403 "الصفحة غير موجودة" for JSON clients.
35. `DELETE delete_my_account` is a hard delete with DB cascades (wallet, provider, products…).
36. MySQL non-strict mode: inserting a device with no token stores `''` rather than failing (E03).
37. `GET` routes that mutate: E53 (mark all read), E58 `clear_search_history` (delete), E56 (insert search history).
38. `second_step_for_register` always inserts a new `wallets` row; login `firstOrCreate`s one; charge `firstOrCreate`s — duplicates possible, `user->wallet` picks the first.
39. Error branches using `dd()` (E03, E09 exception paths, E35 v1 update) return a 500 debug dump instead of JSON.

---

## 5. Unresolved items / needs confirmation

1. Production DB schema vs migrations: local DB has no `orders.status_times` column (verified) — confirm prod is the same (if prod has the column, provider transitions DO write it as JSON and `order_status` output differs).
2. Which provider endpoints the Vue portal / Flutter app actually call (frontend repos are not in this workspace) — needed to decide which bugs (E42 ownership, provider_cancel 500, sort 500s, E68 500) are safe to fix.
3. Exact `Accept-Language` and `Accept` headers sent by each client (all behaviour above assumes `Accept: application/json` and a bare `ar`/`en`).
4. Production `settings` values (`min_provider_wallet`, `use_sms_service`, `max_charge`, `verification_type`, contact keys) — local table is empty, which changes `is_pay_his_arrears`, OTP and max charge.
5. Production `FILESYSTEM_DRIVER` / `APP_URL` (determines uploaded-image URL host and `/storage` prefix).
6. PHP float formatting of MySQL `FLOAT(8,4)` `lat/lng` from mysqlnd in production (e.g. `30.0444` vs `30.044399…`) — capture real samples.
7. Whether stored notification `data` for older records contains shapes other than the ones documented (dashboard General/Management notifications) — sample the prod `notifications.data` column.

---

## Appendix A — Files read (full, with line counts)

Routes / bootstrap / framework glue: routes/api.php (165, fully commented), routes/api/provider.php (134), routes/api/v2/provider.php (20), app/Providers/RouteServiceProvider.php (97), app/Providers/AppServiceProvider.php (41), app/Http/Kernel.php (82), app/Exceptions/Handler.php (110), app/Http/Middleware/setLocale.php (21), Authenticate.php (24), ProviderMiddleware.php (27), TrimStrings.php (19), app/Http/Controllers/Controller.php (13), app/Http/helpers.php (659), app/Rules/PhoneNumberByCountry.php (60), app/Traits/OrderOperation.php (378), app/Services/ProductVerificationService.php (714).

Config: config/auth.php (117), config/jwt.php (304, relevant sections), config/cors.php (34), config/translatable.php (145, relevant sections), config/trackable_product_fields.php (113), config/app.php (locale/timezone lines), config/database.php (mysql strict line), config/filesystems.php (default/url lines).

Controllers: Api/Provider/Auth/AuthController.php (337), Auth/SocialController.php (61, unrouted), Category/CategoryController.php (40), Filter/FilterController.php (31), Help/CategoryController.php (90), Help/CityController.php (17), Help/CountryController.php (17), Help/DistrictController.php (17), Help/ProductController.php (125), Help/SettingController.php (60), Home/HomeController.php (61), Notification/NotificationController.php (39), Order/OrderController.php (372), Order/ReturnOrderController.php (182), Product/OwnProductsController.php (191), Product/ProductController.php (259), Rate/RateController.php (22), User/UserController.php (217), Wallet/WalletController.php (76), Api/V2/Provider/Product/OwnProductsController.php (221).

FormRequests: Api/ApiMasterRequest.php (29); Api/Provider/Auth: CheckCodeRequest (53), EditNumberRequest (50), FirstStepForRegisterRequest (59), ForgetPasswordRequest (45), LoginRequest (88), LogoutRequest (31), ResendCodeRequest (45), ResetPasswordRequest (55), SecondStepForRegisterRequest (66), VerifyRequest (53); Help/ContactRequest (49); Order/ChangeReturnStatusRequest (32), Order/ChangeStatusRequest (41); Product/OwnProduct/OwnProductRequest (162); Product/Product/ProductRequest (43); User: AddPhoneRequest (41), EditProfileRequest (64), UpdateLangRequest (30), UpdatePasswordRequest (40), UpdateProviderDataRequest (62), VerifyCodeRequest (43); Wallet: ChargeRequest (32), WithdrawalRequest (55).

Resources (Api/Provider): Filter/CategoryFilterResource (32); Help: AboutResource (25), CategoryResource (30), CityResource (22), ColorResource (24), CountryResource (25), DistrictResource (22), FeatureResource (23), FeatureValueResource (22), PrivacyResource (25), ProductDetailMediaResource (22), ProductDetailResource (29), ProductMediaResource (33), ProductResource (33), SizeResource (23), TermsResource (25); Home: ProductMediaResource (33), SearchResource (22); Notification/NotificationResource (32); Order: OrderItemResource (30), OrderPriceResource (33), OrderResource (118), ReturnOrderItemResource (27), ReturnOrderResource (30), SimpleOrderResource (39, unused by routes); Product: CategoryResource (31), ProductMediaResource (33), ProviderProductDetailResource (103), ProviderProductResource (26), SimpleProductDetailResource (38, unused), SimpleProductResource (38); User: ProviderResource (54), SimpleProviderResource (29), SimpleUserResource (31), UserResource (40); Wallet/WalletTransactionResource (30).
Resources (Api/V2/Provider/Product): ProductDetailResource (31, unused), ProviderProductDetailResource (78), SimpleProductResource (69).
Shared nested resources: Client/Help/ProviderCategoryResource (39), Client/Help/ProviderSubCategoryResource (31), Client/Help/CategoryResource (29), Client/Help/CountryResource (25), Client/Help/CityResource (22), Client/Help/ColorResource (24), Client/Help/SizeResource (23), Client/Address/AddressResource (34), Client/Product/SimpleProductDetailResource (37), Client/Product/ProductMediaResource (33), Client/User/SimpleUserResource (32), Client/Rate/MyRateResource (41), Client/Rate/RateTitleResource (23), Dashboard/Client/SimpleClientResource (31), Dashboard/Country/SimpleCountryResource (31), Dashboard/Category/SimpleCategoryResource (46), Dashboard/Category/CategoryWithAllChildrenResource (28), Help/RejectReasonResource (27), General/SimpleUserResource.

Models: User (269), Provider (64), ProviderCategory (21), Profile (33), Country (81), City (71), District (56), Category (74), Device (15), UpdatePhone (11), wallet (11), walletTransaction (37), withdrawal (16), Search (15), Product (181), ProductDetail (92), ProductMedia (17), ProviderProduct (41), ProviderProductDetail (49), AppMedia (15), Order (45), OrderItem (19), OrderPrice (15), OrderCoupon (27), ReturnOrder (57), ReturnOrderItem (26), ProviderProductRate (71), RejectReason (20), Address (26), Color (35), Size (25), Feature (26), FeatureValue (21), About (45), Term (46), Privacy (45), Contact (112), Setting (10), RateTitle (17).

Observers: ProductObserver (76), UserObserver (88), ProviderObserver (43), ReturnOrderObserver (36), CategoryObserver (43), CountryObserver (59), AboutObserver (48), ColorObserver (42).
Notifications: Order/Provider/ChangeOrderStatusNotification (77), Order/Provider/ChangeReturnOrderStatusNotification (75), Product/ProductVerificationApprovedNotification (74), Product/ProductVerificationRejectedNotification (74, same shape), General/GeneralNotification (96, payload keys only), ManagementNotification (61, payload keys only).
Language files: resources/lang/ar/api.php (121), resources/lang/en/api.php (123), ar/en dashboard.php (684/140 — `provider.order`, `messages`, `verification`, `error` sections extracted), ar/en pagination.php (17/19), ar/en validation.php (359/362 — rule messages and `attributes` sections sampled, not every line).
Migrations (column types/defaults): users, orders, order_items, order_prices, wallets, wallet_transactions, withdrawals, providers, provider_categories, category_provider, return_order_items, return_orders, product_details (+offer_price, +limit_num), provider_product_details (+percentage, +limit_num), provider_products, products (+provider_id, +parent_id, +verification fields), product_media, notifications, profiles, devices, searches (+user_id), contacts, update_phones.
Vendor checked for semantics: Illuminate ConditionallyLoadsAttributes::filter, ResourceResponse::wrap, PaginatedResourceResponse, LengthAwarePaginator labels, Carbon Localization::setLocale.
