# 02 — Client (Flutter) API: exact wire contract

> Scope: every route reachable under `/api/client/*` (v1, `routes/api/client.php`) and `/api/v2/client/*` (`routes/api/v2/client.php`).
> Source of truth: Laravel 8.83.29, PHP 8.2, tymon/jwt-auth `dev-develop`, astrotomic/laravel-translatable 11.12.1, MySQL 8 (`strict => false`).
> Hard rule driving this document: the Flutter app (`D:\Ewan-Flutter\Ewan-Flutter`) must work against the .NET port **unchanged**.

## 0. Method and evidence

* Every route, controller, FormRequest, Resource (nested resources followed to the leaves), trait, helper, model, observer and notification that a client route touches was read in full (see Appendix A, 186 files / 10,662 lines).
* `php artisan route:list --path=api/client` and `--path=api/v2/client` were run to confirm the **live** route table: **78 v1 + 2 v2 = 80 endpoints**.
* `routes/api.php` is **entirely commented out**: the `/*` that opens the doc-block on line 6 is not closed until line 165. So the `Api\User\*`, `Api\Help\*`, and `client_middleware` routes in that file are **dead**. They are not part of the contract.
* Runtime probes ran through the real HTTP kernel against the local MySQL `ewan` database, which is built from the migrations. Writes ran inside an outer transaction that was rolled back, so no data changed. Probes covered `GET /carts`, `/home`, `/countries`, `/coupons`, `/orders`, `/notifications`, `/profile`, `/wallet_transations`, `/rates/{id}`, unknown routes, 405s, `POST /register`, `/profile`, `/addresses`, `/update_lang`, `/orders/cancel_order/{id}`, `/login`, and `/return_orders`. Results are quoted where relevant (marked **[probed]**).
* I checked the Flutter client's `lib/config/server_gate.dart` only to learn which request headers it sends:
  * `Accept: application/json` on every call.
  * `Accept-Language` set to exactly `ar` or `en`.
  * `Authorization: Bearer <token>` when logged in.
  * POST bodies sent as **multipart `FormData`**, with null/empty values stripped client-side.

---

## 1. Endpoint summary

Every route has the `api` middleware group (`throttle:api` = 60 req/min keyed by user id or IP, plus `SubstituteBindings`) and `setLocale`. "auth" = `auth:api` (JWT guard). "opt" = public route whose code still calls `auth('api')->user()`, so a valid Bearer token changes behaviour (guest vs user).
**`client_middleware` (the user_type=client / ban check) is NOT applied to any live route.** A provider's token can call every client endpoint.

| # | Method | Full URL | Route name | Auth | Controller@method | Ver |
|---|---|---|---|---|---|---|
| 1 | POST | /api/client/register | – | none | Client\Auth\AuthController@register | v1 |
| 2 | POST | /api/client/edit_number | – | none | Client\Auth\AuthController@editNumber | v1 |
| 3 | POST | /api/client/verify | – | none | Client\Auth\AuthController@verify | v1 |
| 4 | POST | /api/client/resend_code | – | none | Client\Auth\AuthController@resendCode | v1 |
| 5 | POST | /api/client/login | – | none | Client\Auth\AuthController@login | v1 |
| 6 | POST | /api/client/forgot_password | – | none | Client\Auth\AuthController@forgotPassword | v1 |
| 7 | POST | /api/client/check_code | – | none | Client\Auth\AuthController@checkCode | v1 |
| 8 | POST | /api/client/reset_password | – | none | Client\Auth\AuthController@resetPassword | v1 |
| 9 | POST | /api/client/logout | – | auth (route + ctor) | Client\Auth\AuthController@logout | v1 |
| 10 | POST | /api/client/addresses/{address_id}/is_default | – | auth | Client\Address\AddressController@is_default | v1 |
| 11 | GET | /api/client/addresses | addresses.index | auth | AddressController@index | v1 |
| 12 | POST | /api/client/addresses | addresses.store | auth | AddressController@store | v1 |
| 13 | GET | /api/client/addresses/{address} | addresses.show | auth | AddressController@show | v1 |
| 14 | PUT/PATCH | /api/client/addresses/{address} | addresses.update | auth | AddressController@update | v1 |
| 15 | DELETE | /api/client/addresses/{address} | addresses.destroy | auth | AddressController@destroy | v1 |
| 16 | POST | /api/client/update_lang | – | auth | Client\User\UserController@updateLang | v1 |
| 17 | POST | /api/client/is_allow_notification | – | auth | UserController@isNotification | v1 |
| 18 | DELETE | /api/client/delete_my_account | – | auth | UserController@deleteMyAccount | v1 |
| 19 | GET | /api/client/profile | – | auth | UserController@profile | v1 |
| 20 | POST | /api/client/profile | – | auth | UserController@updateProfile | v1 |
| 21 | POST | /api/client/edit_password | – | auth | UserController@editPassword | v1 |
| 22 | POST | /api/client/add_phone | – | auth | UserController@addPhone | v1 |
| 23 | POST | /api/client/verify_phone | – | auth | UserController@verifyPhone | v1 |
| 24 | GET | /api/client/count_of_values | – | auth | UserController@countValues | v1 |
| 25 | GET | /api/client/rates/{provider_product_detail_id} | – | auth | Client\Rate\RateController@index | v1 |
| 26 | POST | /api/client/rates | – | auth | RateController@store | v1 |
| 27 | GET | /api/client/rates/show/{rate_id} | – | auth | RateController@show | v1 |
| 28 | GET | /api/client/my_rates | – | auth | RateController@myRates | v1 |
| 29 | GET | /api/client/wallet_transations *(sic)* | – | auth | Client\Wallet\WalletController@index | v1 |
| 30 | GET | /api/client/all_transations *(sic)* | – | auth | WalletController@transactions | v1 |
| 31 | POST | /api/client/charge | – | auth | WalletController@charge | v1 |
| 32 | POST | /api/client/withdrawals | – | auth | WalletController@cacheOutRequest | v1 |
| 33 | DELETE | /api/client/delete_all_notifications | – | auth | Client\Notification\NotificationController@delete_all_notifications | v1 |
| 34 | GET | /api/client/notifications/unread_notifications_count | – | auth | NotificationController@getUnreadNotificationsCount | v1 |
| 35 | GET | /api/client/notifications | notifications.index | auth | NotificationController@index | v1 |
| 36 | GET | /api/client/notifications/{notification} | notifications.show | auth | NotificationController@show | v1 |
| 37 | DELETE | /api/client/notifications/{notification} | notifications.destroy | auth | NotificationController@destroy | v1 |
| 38 | POST | /api/client/return_orders | return_orders.store | auth | Client\Order\ReturnOrderController@store | v1 |
| 39 | POST | /api/client/orders | – | auth | Client\Order\OrderController@store | v1 |
| 40 | GET | /api/client/orders | – | auth | OrderController@index | v1 |
| 41 | GET | /api/client/orders/{id} | – | auth | OrderController@show | v1 |
| 42 | POST | /api/client/orders/{id}/is_payment | – | auth | OrderController@isPayment | v1 |
| 43 | POST | /api/client/orders/cancel_order/{order_id} | – | auth | OrderController@changeStatus | v1 |
| 44 | GET | /api/client/countries | – | none | Client\Help\CountryController@index | v1 |
| 45 | GET | /api/client/country/{country_id}/cities | – | none | Client\Help\CityController@index | v1 |
| 46 | GET | /api/client/all_cities | – | none | CityController@all_cities | v1 |
| 47 | GET | /api/client/about | – | none | Client\Help\SettingController@getAbout | v1 |
| 48 | GET | /api/client/policy | – | none | SettingController@getPrivacy | v1 |
| 49 | GET | /api/client/terms | – | none | SettingController@getTerms | v1 |
| 50 | GET | /api/client/contact | – | none | SettingController@getContact | v1 |
| 51 | GET | /api/client/return_policy | – | none | SettingController@getReturnPolicy | v1 |
| 52 | POST | /api/client/contact | – | opt | SettingController@contact | v1 |
| 53 | GET | /api/client/main_category | – | none | Client\Help\CategoryController@index | v1 |
| 54 | GET | /api/client/provider_categories/{provider_id} | – | none | CategoryController@providerCategories | v1 |
| 55 | GET | /api/client/carts | – | opt | Client\Cart\CartController@index | v1 |
| 56 | POST | /api/client/carts | – | opt | CartController@store | v1 |
| 57 | DELETE | /api/client/carts/{item_id} | – | opt | CartController@deleteItem | v1 |
| 58 | DELETE | /api/client/carts | – | opt | CartController@deleteAllCart | v1 |
| 59 | PUT | /api/client/carts/update_count | – | opt | CartController@cartProductCount | v1 |
| 60 | POST | /api/client/carts/reorder/{order_id} | – | opt (needs token) | CartController@reOrder | v1 |
| 61 | GET | /api/client/providers | – | opt | Client\Home\HomeController@providers | v1 |
| 62 | GET | /api/client/providers/{user} | – | none | HomeController@showProviderDetails | v1 |
| 63 | GET | /api/client/home | – | opt | HomeController@index | v1 |
| 64 | GET | /api/client/categories/{id} | – | none | HomeController@categories | v1 |
| 65 | GET | /api/client/get_categories | – | opt | HomeController@main_categories | v1 |
| 66 | GET | /api/client/rate_titles | – | none | HomeController@rateTitle | v1 |
| 67 | GET | /api/client/reject_reasons | – | none | HomeController@getRejectReason | v1 |
| 68 | GET | /api/client/products/search | – | opt | Client\Product\ProductController@search | v1 |
| 69 | GET | /api/client/get_search_history | – | none | ProductController@getSearchHistory | v1 |
| 70 | GET | /api/client/clear_search_history | – | none | ProductController@deleteSearchHistory (GET that deletes) | v1 |
| 71 | GET | /api/client/category/{id}/products | – | opt | ProductController@index | v1 |
| 72 | GET | /api/client/products/{id} | – | opt | ProductController@show | v1 |
| 73 | GET | /api/client/provider/{user}/category/{category}/products | – | none | ProductController@getCategoryProducts (implicit model binding) | v1 |
| 74 | GET | /api/client/favourites | – | opt | Client\Favourite\FavouriteController@index | v1 |
| 75 | POST | /api/client/products/{provider_product_detail_id}/fav | – | opt | FavouriteController@fav | v1 |
| 76 | GET | /api/client/coupons | – | none | Client\Coupon\CouponController@index | v1 |
| 77 | POST | /api/client/check_coupon | – | opt | CouponController@checkCoupon | v1 |
| 78 | GET | /api/client/category/{category_id}/filter | – | none | Client\Filter\FilterController@getCategoryFeatures | v1 |
| 79 | GET | /api/v2/client/favourites | – | opt | V2\Client\Favourite\FavouriteController@index | v2 |
| 80 | POST | /api/v2/client/products/{provider_product_detail_id}/fav | – | opt | V2\Client\Favourite\FavouriteController@fav | v2 |

GET routes also answer `HEAD`. Route registration order matters in two places:
* `products/search` is declared before `products/{id}`.
* `notifications/unread_notifications_count` is declared before the `notifications/{notification}` resource route.

Neither is ambiguous by verb + segment count, but ASP.NET routing must keep the literal segments winning. Dead code that is not routed: `SocialLoginController@socialLogin` (route commented out) and `HomeController@provider` (route commented out; it also references an un-imported class).

---

## 2. Cross-cutting contract

### 2.1 Locale (`setLocale` middleware)
`app()->setLocale($request->header('Accept-Language') ?: 'ar')`, applied **verbatim and unparsed**. Consequences:
* Default when the header is absent: `ar`.
* `en-US`, `ar-SA`, or `ar,en;q=0.9` become the app locale string as-is. Translator files then do not exist, so messages fall back to `fallback_locale = en`, even for `ar-SA`.
* Translatable model attributes use `use_property_fallback = true` with fallback `en`, so `name` resolves via `en`.
* `NotificationResource` does `$data['title'][app()->getLocale()]`, so an unknown locale → PHP warning → **500**.
* Carbon `diffForHumans()` follows the app locale (Carbon's Laravel provider listens to `LocaleUpdated`).
* Flutter always sends exactly `ar` or `en`, so the port only has to be exact for those two. It should still mimic the "unknown locale → en fallback" behaviour.

### 2.2 Authentication (tymon/jwt-auth, guard `api`)
* HS256 signed with `JWT_SECRET`. **`ttl = null`: tokens never expire.** `exp` is not issued and is not in `required_claims`.
* Required claims: `iss, iat, nbf, sub, jti`. Real payload **[probed]**: `{"iss":"http://localhost:8000/api/client/profile","iat":…,"nbf":…,"jti":"X3M1klCm9oTdt5BU","sub":"3","prv":"23bd5c8949f600adb39e701c400872db7a5976f7"}`.
  * `sub` is the user id **as a string**.
  * `prv` = `sha1("App\Models\User")` (subject lock) and must be validated.
  * `iss` = full URL of the issuing request.
* Token sources the guard accepts:
  * `Authorization: Bearer <t>`
  * query `?token=`
  * body `token`
  * route param `token`
  * cookie `token`
* Blacklist enabled. `logout` blacklists the token's `jti` (cache store). The .NET port must honour existing tokens issued by Laravel (same secret, `sub`, `prv`) and the blacklist semantics.
* Failed auth (missing, invalid, or blacklisted token) on an `auth:api` route, with `Accept: application/json`: **HTTP 401** `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` **[probed]**. The message is hard-coded Arabic regardless of locale.
  * Without a JSON Accept header, `Authenticate::redirectTo()` calls `route('login')`. That route does not exist, so the response is HTTP 500.
* On public ("opt") routes an invalid token is silently treated as guest. `JWTGuard::user()` swallows JWT exceptions.

### 2.3 Global exception rendering (`app/Exceptions/Handler.php`) — exact bodies
| Situation (Accept: application/json) | HTTP | Body |
|---|---|---|
| Unknown URL (NotFoundHttpException) | 404 | `{"status":"fail","message":"الصفحة غير موجودة","data":null}` |
| Wrong verb (405 MethodNotAllowed) | **403** | `{"status":"fail","message":"الصفحة غير موجودة","data":null}` **[probed]** |
| Rate limit hit (429 ThrottleRequestsException) | **403** | same body as above (falls into the `default:` branch; the `Retry-After` header is lost) |
| Any other HttpException with code ≠ 404/403 | 403 | same body |
| `abort(403)` | 403 | `{"status":"fail","message":"ليس لديك صلاحيات الدخول","data":null}` |
| `ModelNotFoundException` (`findOrFail`, `firstOrFail`, implicit binding) | 404 | `{"status":"fail","message":"لم يتم العثور علي بيانات","data":null}` (returned even without a JSON Accept header) |
| AuthenticationException | 401 | `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` |
| ValidationException (FormRequest) | 422 | `{"message":"The given data was invalid.","errors":{"field":["msg", …]}}` (see 2.4) |
| Any other uncaught Throwable | 500 | `APP_DEBUG=true`: `{"message","exception","file","line","trace":[…]}` pretty-printed; `APP_DEBUG=false`: `{"message":"Server Error"}` |

All handler-built messages are fixed Arabic strings, not translated.

### 2.4 Validation error envelope
`ApiMasterRequest::failedValidation` is commented out, so the stock Laravel 8 shape applies:
```json
{"message":"The given data was invalid.","errors":{"city_id":["The selected حقل المدينة is invalid."]}}
```
* `message` is **always the English literal** `The given data was invalid.`, whatever the locale.
* `errors` holds every failing field in rule order, each with an array of messages, rendered from `resources/lang/{locale}/validation.php` (messages + `attributes`). The **en** attribute map contains Arabic names for several fields (e.g. `city_id` → `حقل المدينة`, `password` → `حقل كلمة المرور`, `image` → `حقل الصوره`), giving mixed-language strings **[probed]**. Port both validation files verbatim.
* Custom `messages()` overrides: `ChargeRequest` (`amount.min`, `amount.max`). Closure rule message: `UpdatePasswordRequest.old_password` → `api.auth.the_old_password_is_incorrect`. Rule-object message: `PhoneNumberByCountry` (English only, see 2.9).
* Several FormRequests throw a **custom** 422 from inside `rules()`, **before** validation runs. Body: `{"status":"fail","message":"<translated>","data":null}`. These are listed per endpoint.
* Several FormRequests call `firstOrFail()` inside `rules()`. A miss gives **404** "لم يتم العثور علي بيانات" before validation runs.
* Rule order matters: FormRequests override `getValidatorInstance()` to mutate input (phone normalisation, computed `phone_code`, injected `user_id`/`profile_date`), and `rules()` is evaluated **after** that mutation.

### 2.5 Success envelopes (three distinct shapes)
1. **Hand-built** `response()->json([...])`: key order as written in each controller. Usually `data, status, message`, but some use `status, message, data` or `status, data, message`. Order is irrelevant to JSON parsers but preserved below.
2. **Resource + `additional()`**: `{"data": <resource>, <additional keys…>}`. Laravel's `ResourceResponse::wrap` uses `array_merge_recursive($data, $with, $additional)`. If `additional` also contains `data`, its contents are merged **into** the resource object (used by the filter endpoint).
3. **Paginated resource collection** (`Resource::collection($paginator)` returned directly):
```json
{"data":[…],
 "links":{"first":"http://host/api/client/coupons?page=1","last":"…?page=1","prev":null,"next":null},
 "meta":{"current_page":1,"from":null,"last_page":1,
         "links":[{"url":null,"label":"&laquo; Previous","active":false},
                  {"url":"http://host/api/client/coupons?page=1","label":"1","active":true},
                  {"url":null,"label":"Next &raquo;","active":false}],
         "path":"http://host/api/client/coupons","per_page":6,"to":null,"total":0},
 "status":"success","message":""}
```
   **[probed]** Details:
   * `meta.links` labels come from `resources/lang/{locale}/pagination.php`: ar `&laquo; السابق` / `التالي &raquo;`, en `&laquo; Previous` / `Next &raquo;`. They are HTML entities, not decoded.
   * `from`/`to` are `null` when the page is empty.
   * Page URLs carry **only** `?page=N`; other query parameters are not appended (no `appends()`/`withQueryString()` is used).
   * Page param: `page`. Page sizes: coupons 6, notifications 20, product list/search 16.
   * When a paginator is wrapped inside `response()->json(['data' => Resource::collection($paginator)])` (orders index), only the item array is emitted and **pagination metadata is lost**.

HTTP status for a directly returned `JsonResource` would be 201 if its model was just created. **No client endpoint hits that case.** Every success is **200**.

### 2.6 JSON encoding details
* `JsonResponse` default flags: Unicode escaped (`\u0644…`) and slashes escaped (`http:\/\/…`). Semantically identical JSON. Byte-for-byte parity requires `JavaScriptEncoder`-style escaping of non-ASCII and `/`.
* PHP floats with zero fraction serialise **without** `.0` (`(float)10` → `10`, `0.0` → `0`) **[probed]**. Matches .NET `System.Text.Json` double output.
* Raw DB values without casts: MySQL `DOUBLE`/`FLOAT` → JSON number, `TINYINT(1)` boolean columns → JSON **`0`/`1` integers** (not `true`/`false`), `DECIMAL` → string (none in client payloads). Native prepares are on (`ATTR_EMULATE_PREPARES=false`).
* Dates: resources format explicitly (`Y-m-d`, `d/m/Y`, `H:i a`). App timezone `Asia/Riyadh`. `read_at` in notifications is a raw Carbon serialised as ISO-8601 UTC with microseconds (`2025-01-01T10:00:00.000000Z`) or `null`.

### 2.7 Image / file URL formats
`public_storage_url($path)` with `FILESYSTEM_DRIVER=public` → `Storage::disk('public')->url()` = `{APP_URL}/storage/{path}`. `asset(...)` of an absolute URL returns it unchanged. Defaults use `asset('dashboardAssets/...')` = `{request scheme+host}/dashboardAssets/...` (request host, **not** APP_URL).

| Entity | Present | Default |
|---|---|---|
| User `avatar` (`app_media` option `avatar`) | `{APP_URL}/storage/images/user/{media}` | `{host}/dashboardAssets/images/backgrounds/avatar.jpg` |
| Provider `image` (first `app_media`) | `/storage/images/providers/{media}` | `…/dashboardAssets/images/backgrounds/avatar.jpg` |
| Category `image` | `/storage/images/categories/{media}` | `…/dashboardAssets/images/banner/banner-2.jpg` |
| Country `flag` | `/storage/images/country/{media}` | `…/dashboardAssets/images/cover/cover_sm.png` |
| Coupon `image` | `/storage/images/coupons/{media}` | `…/dashboardAssets/images/banner/banner-2.jpg` |
| Color `image` | `/storage/images/colors/{media}` | `null` (rendered `""` because resources cast `(string)`) |
| Slider `image` (media whose `option` = current locale) | `/storage/images/sliders/{media}` | `…/dashboardAssets/global/images/cover/consult-cover2.jpg` |
| About/Term/Privacy `image` (media option = locale) | `/storage/images/{abouts|terms|privacies}/{media}` | `null` |
| Product media (`ProductMediaResource`) | option `product`: `/storage/images/products/{product_id}/{media}`; any other option: `/storage/images/products/{product_id}/{product_details_id}/{media}` (with `product_details_id` NULL → `products/12//file.jpg`, double slash) | `null` |
| Rate images | `/storage/images/provider_product_rates/{media}` | – |

Uploads (`uploadImg`) store `images/{folder}/{hashName}` on the default disk, resized to the original dimensions (Intervention). GIFs are stored unresized as `{uuid}___{originalName}`.

### 2.8 `setting($key)` semantics (used everywhere)
* Reads `settings.value` by `key` and returns the raw string, or **`false`** if the row is missing.
* `phone`: `json_decode(settings['phones'])[0]`. `phones`: comma-joined list.
* `logo` and `project_name` have special defaults.

Keys used by client endpoints: `use_sms_service`, `verification_type`, `vat_percentage`, `shipping_on` (`distance`|`city`), `shipping_price`, `total_product_for_discount_shipping`, `app_percentage`, `min_provider_wallet`, `allowed_days_for_return`, `max_charge`, `return_policy_ar`, `return_policy_en`, `lat`, `lng`, `description_location`, `phones`, `email`, `whatsapp`, `ios_link`, `android_link`, `facebook`, `twitter`, `instagram`, `youtube`, `pinterest`, `snapchat`, `tik_tok`.

### 2.9 Phone normalisation and `PhoneNumberByCountry`
* `filter_mobile_number()`: converts Arabic-Indic and Persian digits to ASCII, then strips **one** leading `0`.
* `validateIfPhoneStartWithZero()`: strips one leading `0` only.
* `PhoneNumberByCountry($phoneCode, $countryId)`: digits-only length check. `20` → exactly 10 digits and not starting with 0; `966` → exactly 9 digits; else 8–15. If `phoneCode` is empty it is looked up from `countryId`.
  * Messages (always English): `The :attribute must be exactly 10 digits and cannot start with 0 for Egypt.` / `The :attribute must be exactly 9 digits for Saudi Arabia.` / `The :attribute format is invalid for the selected country.`

### 2.10 Mass assignment (important for writes)
All models use `$guarded` (not `$fillable`). Laravel 8's `isGuardableColumn()` **silently drops keys that are not real table columns** during `create()`/`update()`/`fill()`. **[probed]** `POST /register` succeeds even though `validated()` carries `profile_date`, `lat`, `country_id`, `avatar`, and `guest_token`, none of which exist on `users`. Several controllers pass junk keys; the port must ignore unknown keys rather than fail:
* `status_times` (orders)
* `code` (orders)
* `order_id` (wallet_transactions)
* `order_price_detail_id` (order_coupons; the real column is `order_price_id`, which therefore stays NULL)
* `images` (provider_product_rates)
* `desc` (addresses)
* `profile_data`, `lat`, `lng`, `avatar`, `device_token`, `type` (users)

Query-builder `->update([...])` calls (e.g. `$user->profile()->update(...)`) are **not** filtered, but every such call in client code uses real columns.

### 2.11 Request body encoding
* Flutter sends multipart/form-data for POST and DELETE bodies, and query strings for GET. Arrays use PHP bracket notation (`items[0][id]`, `items[0][quantity]`, `images[]`, `color_ids[]` or a JSON string). The port's model binder must accept that.
* Laravel also accepts JSON and urlencoded bodies, and `_method` override on POST for PUT/PATCH/DELETE. PHP does not parse multipart bodies on real PUT, so a PUT with FormData arrives **empty**.
* Global middleware: `TrimStrings` (except password fields) and `ConvertEmptyStringsToNull`.

---

## 3. Shared resource shapes (referenced by the endpoints below)

Types: `int`, `float` (JSON number, may print as integer), `str`, `bool`, `?` = nullable. "raw" = value emitted uncast from the DB column type.

**R.Country** (`Client\Help\CountryResource`):
`{"id":int,"name":str,"nationality":str,"phone_code":str,"flag":url}`. `name`/`nationality` are cast `(string)`, so a missing translation gives `""` **[probed]**.

**R.City**: `{"id":int,"name":str}`.

**R.Address** (`AddressResource`):
```json
{"id":5,"name":"Home"|null,"full_name":"Ali"|null,"phone_code":"966"|null,"phone":"512345678"|null,
 "country":R.Country|null,"city":R.City|null,"lat":24.7136|null,"lng":46.6753|null,
 "location_description":"…"|null,"desc":null,"postal_code":"12345"|null,"is_default":true}
```
`lat`/`lng` are `null` when the value is 0 (`!= null` loose check). `desc` is always `null` because the `addresses` table has no `desc` column.

**R.SimpleUser** (`Client\User\SimpleUserResource`):
```json
{"id":3,"full_name":"Test Client","email":"client@info.com"|null,"phone_code":"966"|null,"phone":"500000002"|null,
 "avatar":url,"country":R.Country|null,"token":"<jwt>",            // token key present ONLY when a token was attached (when())
 "is_allow_notification":true}
```
`is_allow_notification` reads `profile->is_allow_notification`. A user with **no profile → 500**.

**R.User** (`Client\User\UserResource`):
`{"id","full_name","email"?,"phone_code"?,"phone"?,"avatar","country":R.Country|null,"lat":float|null(raw),"lng":float|null(raw),"location_description":str|null(raw),"token"(conditional)}`.

**R.GeneralUser** (`Api\General\SimpleUserResource`): `{"id","full_name","phone_code"?,"phone"?,"avatar"}`.

**R.SimpleProvider** (`Client\User\SimpleProviderResource`, on a **User**):
`{"id":int,"user_id":int(=id),"full_name":str,"phone_code":str|null,"phone":str|null,"avatar":url}`.

**R.SimpleStore** (`Client\User\SimpleStoreResource`, on a **Provider** row):
`{"id":int,"store_name":str,"is_open":1|0 (raw tinyint),"phone_code":str|null,"phone":str|null,"image":url}`.

**R.Media** (`Client\Product\ProductMediaResource`): `{"id":int,"image":url|null}`.

**R.Color**: `{"id":int,"name":str,"hex":str|null,"image":str}` (`image` = `""` when none).
**R.Size**: `{"id":int,"name":str|null,"tag":str|null}`.
**R.Feature** (`Client\Help\FeatureResource`, resource is an element of the `product_details.features` JSON array `{feature_id,value_id}`):
`{"feature":{"id":int,"name":str}|null,"value":{"id":int,"name":str}|null}`.

**R.ProductDetail** (`Client\Product\ProductDetailResource`, on ProviderProductDetail):
```json
{"id":11,"quantity":10,"price":100,"is_offer":false,"currency":"ر.س","percentage":0,"price_after":0,
 "media":[R.Media (max 1, from product_detail media)],"is_fav":false,"rate":0}
```
* `price_after` = `price_after` column, or 0 when null.
* `percentage` = column, or 0.
* `is_fav`: a user's favourite, or (no user) the favourite for `?guest_token=` from the request.
* `rate` = `rate_avg`.
* `currency` = `trans('api.messages.EGP')` → **`ر.س` (ar) / `SAR` (en)**.

**R.SimpleProductDetail** (`SimpleProductDetailResource`):
`{"id","quantity","name":str|null (product name),"price","is_offer","percentage","price_after","currency","color":R.Color|null,"size":R.Size|null,"media":[…],"is_fav","rate"}`.
`media` comes from the product_detail's media (first 1). If the provider detail has no linked product_detail, all product media are used.

**R.ProviderProductDetail** (`Client\Product\ProviderProductDetailResource`):
`{"id","quantity","price","is_offer","percentage","price_after","currency","size":R.Size|null,"features":[R.Feature]|null,"media":[≤1],"is_fav","rate","num_of_reviews":int,"reviews":[R.Rate ×≤5, newest first]}`.

**R.SimpleProduct** (`Client\Product\SimpleProductResource`, on ProviderProduct):
`{"id":int (provider_products.id),"user_id":int (provider user id, 0 if none),"provider":R.SimpleProvider|null,"store":R.SimpleStore|null,"name":str|null,"media":[R.Media all product media incl. size_guide],"product_details":[R.ProductDetail]}`.

**R.Product** (`Client\Product\ProductResource`). When the resource has `->product` (a ProviderProduct):
`{"id","provider":R.SimpleProvider,"name","color":[R.Color distinct colors of product_details],"desc":str|null,"code":str|null (provider_products.code),"media":[R.Media],"return_policy":str|false (setting('return_policy_'+locale); **JSON `false`** if unset),"product_details":[R.ProviderProductDetail]}`.
Otherwise (resource is a `Product`, used by provider details):
`{"id","provider":R.SimpleProvider|null,"name":str|null,"desc":null,"code","media":[R.Media],"product_details":[R.ProviderProductDetail]}`.

**R.Rate** (`ProviderProductRateResource`):
```json
{"id":1,"user":R.SimpleUser(without token),"rate_title":{"id":1,"title":"…"}|null,"rate":5,"review":"…"|null,
 "emoji":"3"|null,"images":{"1":{"id":7,"image":"file.jpg","url":"http://…/storage/images/provider_product_rates/file.jpg"}} | [],
 "created_at":"2025-01-31"}
```
* `images` is a PHP array keyed from **1**, so it JSON-encodes as an **object** `{"1":…,"2":…}` when non-empty and as `[]` when empty.
* `emoji` is a raw varchar.

**R.MyRate**:
`{"id","provider_product":{"id":int (provider_product_detail id),"name":str|null,"media":R.Media|null (first product media)},"rate_title":R.RateTitle|null,"rate":int,"review":str|null,"created_at":"Y-m-d"}`.

**R.RateTitle**: `{"id":int,"title":str|null}`.
**R.RejectReason** (`Api\Help\RejectReasonResource`): `{"id":int,"name":str,"type":str|null,"desc":str|null,"created_at":"Y-m-d"}`.

**R.WalletTx** (`Client\Wallet\WalletTransactionResource`):
```json
{"id":1,"balance_before":0,"balance_after":100,"amount":100,"type":"charge",
 "object":{"key":"user","key_data":R.GeneralUser(of the AUTHENTICATED user, not the tx owner)},
 "currency":"ر.س","create_at":"2025-01-31","create_time":"14:05 pm"}
```
* `create_time` uses PHP `H:i a`: 24-hour hour **plus** am/pm.
* `type` ∈ `charge|withdrawal` (as written by client code).

**R.Notification** (`Client\Notification\NotificationResource`):
```json
{"id":"9b1d…-uuid","created_time":"منذ ساعتين","created_at":"31/01/2025","read_at":null,"is_readed":false,
 …every key of notifications.data…}
```
* If `data.title` and `data.body` are both arrays, they are replaced by the current-locale string and an `order_id` key (= `notify_id` or `null`) is appended.
* Keys written for client notifications (by provider-side code): `sender_data` ({id,full_name,avatar}), `title`, `body`, `notify_type`, `notify_status`, `notify_id`, plus `order_id`.
* `created_time` = Carbon `diffForHumans()` in the app locale.

**R.SimpleOrder** (`Client\Order\SimpleOrderResource`):
```json
{"id":10,"status":"pending","status_trans":"طلب جديد","desc_status_trans":"لقد تلقينا طلبك",
 "icon":"http://host/dashboardAssets/order_icons/pending.png","total_price":115.5,"currency":"ر.س",
 "media":[R.Media (first media of each item's product)],"item_returned":0,"created_at":"2025-01-31"}
```
* `icon`: `exit_from_the_store` has no case in `OrderStatusIcon`, so it is `null`.
* `item_returned` is the raw tinyint (`0`/`1`).
* `total_price` = `round(orderPrice.total_price,2)`. An order without an order_prices row → 500.

**R.Order** (`Client\Order\OrderResource`):
```json
{"id":10,"is_payment":"not_paid","is_payment_trans":"لم يتم الدفع","pay_type":"cash","status":"pending",
 "status_trans":"طلب جديد","desc_status_trans":"لقد تلقينا طلبك","icon":url|null,"item_returned":false,
 "note":str|null,"address":R.Address|null,"distance":12.34,
 "price_details":{"id":1,"coupon_price":0,"vat_percentage":15,"vat_price":15,"total_item_price_before_discount":100,
                  "total_item_price_after_discount":0,"app_percentage":0,"app_price":1.3,"shipping_price":0,"total_price":115,
                  "total_price_after_returned":0,"currency":"ر.س"} | null,
 "items":[{"id":1,"product_detail":R.SimpleProductDetail,"main_price":100,"quantity":1,"note":null,"have_offer":false,
           "price":100,"total_price":100,"currency":"ر.س","is_rated":0,"rate":0}],
 "user_cancel_reason":str|null,"provider_reject_reason":str|null,
 "return_order_items":[{"id":1,"item":<order item obj>,"returned_quantity":1,"returned_price":100,"status":"pending","status_trans":"api.orders.status.pending→'طلب جديد'","reject_reason":""}] | [],
 "order_status":[ {"key":"pending","value":"طلب جديد","desc":"لقد تلقينا طلبك","status":"in_progress|done|waiting","icon":url}, … 9 entries in this fixed order:
   pending, preparing, exit_from_the_store, in_the_way, delivered, finished, client_cancel, provider_cancel, provider_reject ]}
```
Field notes:
* `price_details.total_item_price_after_discount` is always 0: the column is never written, and the resource emits it only if it is smaller than `before`.
* `total_price_after_returned` is raw (number) or `0`.
* Item `is_rated`: `1|0` int. Item `rate`: raw double (e.g. `5`) or `0`.
* Item resolution needs an authenticated user (`auth('api')->user()->id`). It is only reached on auth routes.
* `order_status[].status`: `in_progress` if it equals the current status. Otherwise `done` if `strpos(raw orders.order_status_times JSON text, key)` is truthy, else `waiting`. The raw text is `[{"pending":"2025-01-31 10:00"}]`; the setter appends `[value]` to a JSON list.
* Translation keys missing in lang files are returned as the literal key (e.g. `desc_status_trans` for unknown statuses).
* `is_payment_trans` = `trans('api.orders.'+is_payment)` (`not_paid`/`paid`).
* Icons: pending → `pending.png`; preparing and exit_from_the_store → `vuesax-linear-refresh-circle.png`; in_the_way → `shipping.png`; delivered → `vuesax-linear-bag-2.png`; finished → `completed.png`; all cancel/reject → `cancel.png`. All under `{host}/dashboardAssets/order_icons/`.

**R.Cart** (`Client\Cart\CartResource`):
`{"id":int,"store":R.SimpleStore (cart.provider_id → user → provider row),"items":[{"id":int (cart_products.id),"quantity":float,"product_detail":R.SimpleProductDetail,"total_price":float}]}`.
Item `total_price` = qty × (`price_after` if `is_offer`, else `price`). A null `price_after` on an offer item gives 0.

**CartPayload** (built by `cartResponse`), returned by cart, coupon and reorder endpoints.
Non-empty:
```json
{"data":R.Cart,"status":"success","message":"<msg>","coupon_price":0,"currency":"ر.س","vat_percentage":15,
 "vat_price":15,"shipping_price":7.5,"total_product":100,"total_price":125,"count_of_cart":2}
```
Empty (cart row exists with 0 items → the row is deleted first; or cart null in `CouponController`):
```json
{"data":null,"status":"success","message":"السلة فارغة","coupon_price":0,"currency":"ر.س","vat_percentage":0,
 "vat_price":0,"shipping_price":0,"total_product":0,"total_price":0,"count_of_cart":0}
```
Pricing (trait `App\Traits\Cart`):
* `sub_total` = Σ qty × (`price_after` if `is_offer`, else `price`).
* Shipping, when an address resolves (explicit `address_id` owned by the user, else the user's default address; guests never have one):
  * `shipping_on=distance` (default): haversine km(address ↔ cart.provider.provider lat/lng) × `shipping_price` (default 1).
  * `shipping_on=city`: `address.city.shipping_price` if `city.is_shipping`, else 0.
  * Coupon `addtion_options=='free_shipping'` → 0.
  * `total_product_for_discount_shipping` ≠ 0 and `sub_total` ≥ it → 0.
* VAT = `vat_percentage` setting (default **1**) × `sub_total` / 100.
* Coupon price:
  * `value` type → `discount_amount`.
  * `percentage` type → Σ(items) × amount / 100, capped by `max_discount`.
  * Items count only if `apply_coupon_on=='all'`, else the base is 0.
* `total`: if coupon price > `sub_total`, `shipping + vat`; else `(sub_total − coupon) + shipping + vat`.
* Emitted: `coupon_price` = round(coupon, 2), `vat_percentage` = round, `vat_price` = round, `total_product` = round(sub_total, 2), `total_price` = round(total, 2), `count_of_cart` = SUM(quantity).
* `shipping_price`:
  * **CartController only:** `(round(shipping,2) × providerCount × 75) / 100`, where providerCount = distinct non-null `cart_products.provider_id`. `total_price` still uses the **un-multiplied** shipping.
  * CouponController: plain `round(shipping,2)`.

**R.Category** (`Client\Help\CategoryResource`):
`{"id","name":str|null,"image":url,"sub_categories":[R.Category recursive, ALL children incl. inactive],"name_ar":str|null,"name_en":str|null}`.
A missing ar or en translation row → `translate($locale)` returns null → **500**.

**R.SubCategory** (`Client\Help\SubCategoryResource`): `{"id","name","image","sub_categories":[R.SubCategory, first 5 children, recursive]}`.

**R.Coupon**:
`{"id","code":str,"discount_type":str|null,"discount_amount":float|null (null when 0),"start_at":"Y-m-d","end_at":"Y-m-d","image":url,"applly_coupon_on":""}`.
The key name is misspelled and it reads a non-existent attribute, so the value is always `""`.

**R.ProviderUser** (`Api\Provider\User\ProviderResource`, on a Provider row; used by search `type=provider` and sliders):
```json
{"id","user_id","store_name"?,"image","email"?,"phone_code"?,"phone"?,"country":R.Country|null,"city":R.City|null,
 "district":{"id","name"}|null,"location_instruction"?,"lat":raw float|null,"lng":raw|null,"location_description"?,
 "categories":[R.ProviderCategory…],"is_open":bool,"is_pay_his_arrears":bool}
```
* `categories` is built from `provider_categories` rows of the **currently authenticated user**, not this provider. For a client or guest it is normally `[]`.
* `is_pay_his_arrears` = !(auth user's `wallet.balance <= setting('min_provider_wallet')`). For a guest: `null <= x` → `false`.

**R.ProviderCategory** (`Client\Help\ProviderCategoryResource`):
`{"id","name","image","sub_categories":[{"id","name","image","sub_categories":[R.Category],"name_ar","name_en"}],"name_ar","name_en"}`.
Sub-categories are categories in `category_provider` for the provider identified by `?provider_id=`, else the auth user, that are children of this category. With neither present: undefined variable → **500**.

---

## 4. Endpoints

Unless stated: status 200 on success, and the error paths in 2.3/2.4 apply (401 on auth routes, 422 validation, 404 `ModelNotFound`, 500 uncaught). Message keys resolve via `resources/lang/{ar,en}/api.php` (texts in Appendix B).

### 4.1 Auth

#### [1] POST /api/client/register
* **Purpose:** create an unverified client account.
* **Auth:** none.
* **Body** (multipart). Before validation, `phone` is normalised and `phone_code` is **overwritten** from `country_id` (null if the country doesn't exist). `profile_date` is **injected** as `{lat,lng,location_description,country_id}`.

| field | rules (verbatim) |
|---|---|
| full_name | `required|string|between:2,250` |
| password | `required|min:6` |
| email | `required|email|max:255|regex:/^\S+@\S+\.\S+$/|unique:users,email,NULL,id,deleted_at,NULL` |
| phone_code | `nullable|string` (computed) |
| phone | `required`, `numeric`, `PhoneNumberByCountry(phone_code,country_id)`, `unique:users,phone` where `user_type='client'` and `phone_code=<computed>` |
| avatar | `nullable|image|mimes:jpg,jpeg,png` (file) |
| country_id | `required|exists:countries,id` |
| lat, lng | `nullable|numeric` |
| location_description | `nullable|string|between:3,250` |
| profile_date | `nullable` (injected) |
| guest_token | `nullable` (accepted but unused here) |

* **Logic** (one DB transaction):
  1. `code = 1111`, or `mt_rand(1111,9999)` when `setting('use_sms_service')=='enable'`.
  2. **No SMS is sent** (the call is commented out).
  3. `User::create(validated + {verified_code:code, is_active:0, is_admin_active_user:1, user_type:'client'})`. Unknown keys are dropped (2.10). The password is bcrypt-hashed by the mutator.
  4. `UserObserver::saved`: if an `avatar` file was uploaded → `uploadImg(...,'user')`, and an `app_media` row `{media, media_type:'image', option:'avatar'}` is created.
  5. `profile()->create(profile_date + {added_by_id:null})`.
  6. `wallets` row `{user_id}`.
  7. Commit.
* **200:** `{"status":"success","data":null,"message":"<api.auth.success_sign_up>","dev_message":1111}`. `dev_message` is a **JSON number** (the generated code). **[probed]**
* **422 (exception path):** `{"status":"fail","data":null,"message":"<api.auth.not_registered_try_again>"}`.

#### [2] POST /api/client/edit_number
* **Purpose:** change the phone of a not-yet-verified account.
* **Rules:** `old_country_id required|exists:countries,id`; `country_id required|exists:countries,id`; `old_phone required|numeric|digits_between:8,23|exists:users,phone`; `phone` = [`required`,`numeric`,`PhoneNumberByCountry(phone_code,country_id)`,`unique:users,phone,NULL,id,phone_code,<raw phone_code input>`]; `phone_code nullable|string`. `phone`/`old_phone` are normalised; `phone_code` is **not** computed here and is taken from input.
* **Logic:**
  1. Old country `findOrFail` → 404.
  2. User where `phone_code=oldCountry.phone_code`, `phone=old_phone`, `phone_verified_at` NULL → `firstOrFail` → 404.
  3. In a transaction: update `phone` and `phone_code=country.phone_code`.
  4. `send_sms(phone, "كود التحقق لمشروع ايوان القصيم هو {code}")`: a real HTTP POST to OurSMS (`dests = "966"+phone`).
  5. `profile()->update(country_id)`. **`verified_code` is NOT updated**, so the SMS code ≠ the stored code.
* **200:** `{"status":"success","data":null,"message":"<api.auth.change_number_successfully>","dev_message":<existing users.verified_code as stored: string|null>}`.
* **422** on any exception (including SMS failure): `not_registered_try_again`.

#### [3] POST /api/client/verify
* **Purpose:** verify the phone with an OTP and log in.
* **Pre-validation:** `phone` is normalised. Inside `rules()`: `User::where(phone, phone_code = raw input phone_code)->firstOrFail()` → **404** if missing. **The client must send `phone_code`**; it is not computed here.
* **Rules:** `country_id required|exists:countries,id,deleted_at,NULL`; `phone_code nullable|string`; `phone` = [`required`,`numeric`,`PhoneNumberByCountry`,`exists:users,phone,phone_code,<phone_code>`]; `code` = `required|exists:users,reset_code` if the user is already phone/email verified, else `required|exists:users,verified_code`; `device_token` and `type` (`|in:ios,android,huawei`) are `required` if the user has **no** devices, else `nullable`; `guest_token nullable`.
* **Logic:**
  1. User where `verified_code=code, phone, phone_code, user_type=client, phone_verified_at IS NULL` → `firstOrFail` → 404.
  2. Update `is_active=1, verified_code=null, phone_verified_at=now()`.
  3. `devices.firstOrCreate({device_token,type})`.
  4. Mint a JWT.
  5. If `guest_token`: merge guest favourites (`favGuestAndUser`) and the guest cart (`addGuestDataToUserCart`, below).
  6. Commit.
* **200:** `{"status":"success","message":"","data":R.SimpleUser(with token)}`.
* **Exception path:** `dd($e->getMessage())`, i.e. **HTTP 500 with an HTML var-dump page** and the process exits. (The 422 branch below `dd` is unreachable.)
* **Guest-cart merge** (`addGuestDataToUserCart`):
  1. Find the guest cart (`guest_token`, `user_id` NULL) and the user cart.
  2. If the user has no cart and a guest cart exists, create a user cart with `provider_id = guest cart's`.
  3. If the guest cart exists and (user cart provider is null or equals the guest provider):
     * for each guest item, `updateOrCreate` the user item by `provider_product_detail_id`;
     * set quantity to the sum, capped at the provider detail's `quantity`;
     * delete the guest item, then delete the guest cart.
  4. Otherwise, delete the guest cart.
* **Favourites merge:** move guest rows to `user_id`, or delete them if the user already has that favourite.

#### [4] POST /api/client/resend_code
* **Rules:** `phone_code nullable|string|exists:users,phone_code` (computed from country); `phone required|numeric|digits_between:8,23|exists:users,phone`; `country_id required|required_with:city_id|exists:countries,id`.
* **Logic:**
  1. User by `phone+phone_code` (any user_type) → `firstOrFail` → 404.
  2. If `verification_type=='email'`: no-op.
  3. Else: `users.verified_code='1111'` (string, always), then generate `code` (random if SMS is enabled) and `send_sms` with **that** code. The stored and sent codes differ when SMS is enabled.
* **200:** `{"status":"success","message":"<api.auth.sent_code_successfully>","data":null,"dev_message":"1111"}`. Here `dev_message` is the **string** `"1111"`.
* **422** on exception: `messages.something_went_wrong_please_try_again`.

#### [5] POST /api/client/login
* **Pre-validation:** if `phone` is an email, `identifier_type=email`; otherwise `phone` is normalised and `identifier_type=phone`. `phone_code` is computed from `country_id`.
* **Rules:**
  * phone mode: `phone required|numeric|digits_between:5,20|exists:users,phone`, `country_id required|exists:countries,id,deleted_at,NULL`.
  * email mode: `phone required|email|exists:users,email`, `country_id nullable|exists:…`.
  * Always: `phone_code nullable|exists:users,phone_code`; `password required`; `device_token required`; `type required|in:ios,android,huawei`; `lat`/`lng nullable|numeric`; `location_description nullable|string|between:3,250`; `guest_token nullable`; `locale nullable|in:ar,en`; `user_type nullable|in:client`.
* **Logic:**
  1. `attempt({phone|email: value, password})`. **Neither `phone_code` nor `user_type` is in the credentials**: the first user with that phone or email wins.
     * Failure → **402** `{"status":"fail","data":null,"is_active":false,"is_ban":false,"message":"<api.auth.failed>"}` **[probed]**.
  2. `user_type != 'client'` → logout → **403** `{"status":"fail","data":null,"message":"<api.auth.failed>","is_active":bool,"is_ban":bool}`.
  3. `is_active==0 && phone_verified_at==null`:
     * new `code` (1111, or random + SMS when enabled);
     * `users.verified_code=code`; logout;
     * **403** `{"status":"fail","data":null,"message":"<api.auth.account_is_not_activated>","is_active":false,"is_ban":bool,"is_verify":false,"dev_message":<code as JSON number>}`.
  4. `!is_active` → **403** `{status:"fail",data:null,message:account_is_not_activated,is_active,is_ban}`.
  5. `is_ban` → **403** with message `account_banned_by_admin` (`:ban_reason` substituted).
  6. The admin branch (200 without status code) is unreachable.
  7. Side effects:
     * `users.locale = request locale` (**set to NULL if not sent**);
     * `devices.firstOrCreate({device_token,type})`;
     * `profile.last_login_at=now()`;
     * `wallets.firstOrCreate`;
     * guest favourites/cart merge as in [3].
* **200:** `{"data":R.SimpleUser(with token),"status":"success","message":""}`.

#### [6] POST /api/client/forgot_password
* **Rules:** `phone_code nullable|string|exists:users,phone_code` (computed); `country_id required|required_with:city_id|exists:countries,id`; `phone required|numeric|digits_between:8,23|exists:users,phone`.
* **Logic:**
  1. User where `phone, phone_code, user_type=client` → 404.
  2. `reset_code = code` (1111, or random when SMS is enabled).
  3. `send_sms`.
* **200:** `{"status":"success","message":"<api.auth.sent_code_successfully>","data":{"code":1111}}`. The code is **returned in `data`** (JSON number, the in-memory value).
* **422** on exception (e.g. SMS HTTP failure): `something_went_wrong_please_try_again`.

#### [7] POST /api/client/check_code
* **Pre-validation:** `phone` is normalised and `phone_code` is computed. In `rules()`: `User::where(phone)->firstOrFail()` (phone only) → 404.
* **Rules:** `country_id required|exists:countries,id,deleted_at,NULL`; `phone_code nullable|string`; `phone required|numeric|digits_between:8,23|exists:users,phone,phone_code,<phone_code>`; `code` = `required|exists:users,reset_code` (user verified) or `…verified_code`. Note this is **any** user's code.
* **Logic:** user by `phone+phone_code` (any type) → 404.
  * Not verified and `verified_code==code` → `{"status":"success","data":null,"message":"<api.auth.code_is_true>","is_active":false}`.
  * Verified and `reset_code==code` → same body with `"is_active":true`.
  * Otherwise → `{"status":"success","data":null,"message":"<api.auth.first_verify_account>","is_active":true}`. This is **200 with "success"** even for a wrong code.

#### [8] POST /api/client/reset_password
* **Rules:** same lookup as [7] (`rules()` uses `phone+phone_code` → 404); `country_id`, `phone_code`, `phone`, `code` as in [7]; `password required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/`.
* **Logic:**
  * Unverified + `verified_code` matches → set `password`, `verified_code=null`, `is_active=1`, `phone_verified_at=now`.
  * Verified + `reset_code` matches → set `password`, `reset_code=null`.
  * If the new password equals the current one → **422** `{"status":"fail","message":"<api.messages.please_try_new_password>","data":null}`.
  * Then `update($user_data)`. With a non-matching code `$user_data` is empty, so **nothing changes but success is still returned**.
* **200:** `{"status":"success","data":null,"message":"<api.auth.success_change_password>"}`.

#### [9] POST /api/client/logout (auth)
* **Rules:** `device_token nullable|exists:devices,device_token`; `type nullable|exists:devices,type`.
* **Logic:**
  1. Delete the device row matching `{user_id, device_token, type}` if found.
  2. `profile.last_login_at=null`.
  3. Invalidate (blacklist) the JWT.
* **200:** `{"status":"success","data":null,"message":"<api.auth.signed_out_successfully>"}`.

### 4.2 Addresses (auth)

* **AddressRequest rules** (`req` = `required` on store, `nullable` on update): `lat req|numeric`; `lng req|numeric`; `location_description nullable|string|max:255`; `is_default req|in:0,1`; `full_name req|string|max:255`; `name nullable|string|max:255`; `country_id req|exists:countries,id`; `city_id req|exists:cities,id`; `postal_code nullable|string|max:30`; `phone_code req|exists:countries,phone_code`; `phone` = [req,`numeric`,`PhoneNumberByCountry(phone_code,country_id)`]; `desc nullable|string|max:255`. `phone` is normalised. **[probed 422]** `{"message":"The given data was invalid.","errors":{"city_id":["The selected حقل المدينة is invalid."]}}`.
* **checkAddresses:** when `is_default == 1`, all other user addresses (excluding the current id on update) get `is_default=0`.

| # | Endpoint | Behaviour |
|---|---|---|
| 11 | GET /addresses | User's addresses `ORDER BY created_at DESC`. `{"data":[R.Address],"status":"success","message":""}` |
| 12 | POST /addresses | checkAddresses, create (`desc` dropped). `{"data":R.Address,"status":"success","message":"<api.messages.added_successfully>"}`. Exception → 422 `something_went_wrong_please_try_again` |
| 13 | GET /addresses/{address} | Owned or 404. `{"data":R.Address,"status":"success","message":""}` |
| 14 | PUT/PATCH /addresses/{address} | Owned or 404, all fields nullable, update, `refresh`. `{"data":R.Address,"status":"success","message":"<edited_successfully>"}`. Exception → 422. Flutter must use POST + `_method=PUT` for multipart |
| 15 | DELETE /addresses/{address} | Owned or 404, **hard delete** (model lacks SoftDeletes). Returns the remaining list: `{"data":[R.Address],"status":"success","message":"<deleted_successfully>"}` |
| 10 | POST /addresses/{address_id}/is_default | Rule `is_default nullable|in:0,1`. Owned or 404, checkAddresses, update. `{"data":R.Address,"status":"success","message":"<edited_successfully>"}` (not refreshed: shows submitted values) |

### 4.3 User / profile (auth)

* **[16] POST /update_lang**
  * Rule: `locale required|in:ar,en`.
  * Logic: `users.locale=locale`.
  * 200: `{"status":"success","data":null,"message":"<edited_successfully>"}` **[probed]**.
  * Exception → **401** `something_went_wrong_please_try_again`.
* **[17] POST /is_allow_notification**
  * No body. Profile `firstOrFail` → 404. Toggles `profiles.is_allow_notification` 1 ↔ 0.
  * 200: `{"data":{"is_allow_notification":true|false},"status":"success","message":"<edited_successfully>"}`.
* **[18] DELETE /delete_my_account**
  * **Hard delete** of `users` (no SoftDeletes trait despite the column). FK cascades: profiles, devices, wallets, addresses, carts, favourites, … Orders keep `user_id = NULL`. `UserObserver::delete` is not an Eloquent event and never runs.
  * 200: `{"data":null,"status":"success","message":"<deleted_successfully>"}`.
* **[19] GET /profile**
  * Mints a **new JWT on every call**.
  * `{"data":R.User(with token),"status":"success","message":""}` **[probed]**.
* **[20] POST /profile**
  * Rules: `full_name nullable|string|between:3,250`; `email nullable|email|regex:/^\S+@\S+\.\S+$/|unique:users,email,<authId>`; `avatar nullable|image|mimes:jpg,jpeg,png`; `lat`/`lng nullable|numeric`; `location_description nullable|string|between:3,250`; `device_token nullable`; `type nullable|in:ios,android,huawei`; `profile_data nullable` (injected `{lat,lng,location_description}`).
  * Logic (transaction):
    1. `user.update(validated)`. Unknown keys are dropped; the avatar is handled by the observer (old avatar file deleted).
    2. `profile.updateOrCreate({user_id}, profile_data)`. **This always runs, so lat/lng/location_description are set to NULL when not sent.**
    3. If `device_token`: `devices.firstOrCreate({device_token,type})`.
    4. New JWT.
  * 200: `{"data":R.User(with token),"status":"success","message":"<edited_successfully>"}` **[probed]**. Exception → 422 `something_went_wrong`.
* **[21] POST /edit_password**
  * Rules: `old_password` = [`required`,`min:6`, closure → `api.auth.the_old_password_is_incorrect`]; `password required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/`.
  * 200: `{"status":"success","data":null,"message":"<edited_successfully>"}`.
  * Exception → **401** `{"status":"fail","data":null,"message":"<api.messages.not_modified_try_again>"}`. That key is missing from both lang files, so the literal `api.messages.not_modified_try_again` is returned.
* **[22] POST /add_phone**
  * Rules: `phone required|digits_between:10,23` (leading 0 stripped first; **9-digit Saudi numbers fail**); `phone_code required|exists:countries,phone_code`.
  * If any **client** already has this phone+code → 422 `{"status":"fail","data":null,"message":"<api.messages.phone_used_before>"}`.
  * Otherwise `update_phones.updateOrCreate({phone,phone_code,added_by_id}, {…, code:1111})`. **Code is fixed at 1111; no SMS.**
  * 200: `{"status":"success","data":null,"message":"<api.auth.verified_code_send_successfully>"}`.
* **[23] POST /verify_phone**
  * Rules: `phone required|digits_between:10,23`; `phone_code required|exists:countries,phone_code`; `code required`.
  * On a match:
    1. `verified_at=now`.
    2. `users.phone/phone_code` updated.
    3. `profile.country_id` = the country whose `phone_code` matches (if any).
    4. **Hard delete** of the `update_phones` row.
    5. 200 `{"status":"success","data":null,"message":"<api.auth.code_true_update_your_phone_success>"}`.
  * No match → 422 `{"status":"fail","data":null,"message":"<api.auth.code_not_true>"}`.
* **[24] GET /count_of_values**
  * `{"status":"success","data":{"count_of_cart":<SUM cart_products.quantity or 0>,"count_of_notification":<count of ALL notifications, read+unread>},"message":""}` **[probed]**.

### 4.4 Rates (auth)

* **[25] GET /rates/{provider_product_detail_id}**
  * All rates of that detail, newest first (no pagination; no 404 for an unknown id).
  * Response: `{"data":[R.Rate],"status":"success","message":"","num_of_reviews":n,"avg_rate":float|0,"five_stars":pct,"four_stars":pct,"three_stars":pct,"two_stars":pct,"one_star":pct}`.
  * Percentages = count/total × 100 (float). With 0 rates every value is `0` **[probed]**.
* **[26] POST /rates**
  * Rules: `order_id required|exists:orders,id`; `provider_product_detail_id required|exists:provider_product_details,id`; `rate_title_id nullable|exists:rate_titles,id`; `rate required|numeric|min:1|max:5`; `images nullable|array|min:1`; `images.* nullable|image|mimes:jpeg,png,jpg,gif`; `emoji nullable|numeric|integer|min:1|max:5`; `review nullable|string|between:2,250`.
  * Logic:
    1. Order `findOrFail`. **No ownership, delivery, or duplicate check.**
    2. Create `{validated…, provider_id: order.provider_id, user_id: auth}` (`images` key dropped).
    3. Observer `saved`: each uploaded image → `app_media` (morph `ProviderProductRate`, folder `provider_product_rates`).
    4. `provider_product_details.rate_avg = AVG(rate)` for that detail.
  * 200: `{"data":R.Rate(fresh),"status":"success","message":""}`.
* **[27] GET /rates/show/{rate_id}**
  * The user's own rate or 404.
  * `{"data":R.Rate,"status":"success","message":""}`.
* **[28] GET /my_rates**
  * The user's rates, newest first.
  * `{"data":[R.MyRate],"status":"success","message":""}`.

### 4.5 Wallet (auth)

* **[29] GET /wallet_transations**
  * Last 4 transactions (`id DESC`).
  * `{"status":"success","message":"","data":[R.WalletTx],"balance":<(float) wallet.balance, or 0.0 if no wallet>,"currency":"ر.س|SAR"}` **[probed]**.
* **[30] GET /all_transations**
  * All transactions (`id DESC`), unpaginated.
  * `{"status":"success","message":"","data":[R.WalletTx]}`.
* **[31] POST /charge**
  * Rules: `transaction_id required|string`; `amount required|numeric|min:1|max:<setting max_charge or 10000>`. Messages: `amount.min` → `api.messages.min_charge_value`, `amount.max` → `max_charge_value` with `:max`.
  * Logic (transaction): wallet `firstOrCreate`; insert `wallet_transactions {user_id, type:'charge', balance_before, balance_after: balance+amount, amount, wallet_id, transaction_id}`; `wallet.balance += amount`. **The gateway `transaction_id` is never verified.**
  * 200: `{"status":"success","message":"<charge_wallet_successfully>","data":R.WalletTx}`.
  * Exception → 422 `something_went_wrong`.
* **[32] POST /withdrawals**
  * Pre-checks inside `rules()` (custom 422s):
    * `(float)wallet.balance < amount` → 422 `{"status":"fail","message":"<no_balance_withdrawal>","data":null}`;
    * an existing `pending` withdrawal → 422 `you_have_another_withdrawals_request_still_pending`.
  * Rules: `amount required|numeric|min:1`; `iban required|regex:/^([A-Z]{2})[0-9]/|min:15|max:33`; `bank_name required|max:225`; `city nullable|max:225`; `branch nullable|max:225`; `account_number required|min:9|max:18`.
  * Logic:
    1. Insert `withdrawals {…validated, user_id, currency:'EGP', status:'pending'}`. **The balance is not deducted.**
    2. Database notification `App\Notifications\ManagementNotification` to every `admin`/`superadmin`, data: `{"sender_data":"<JSON string of user phone, full_name, phone_code + appended avatar, image, name>","notify_type":"withdrawal","notify_id":id,"title":{"ar":…,"en":…},"body":{…}}`. Title and body both come from `dashboard.wallet.pending`.
  * 200: `{"status":"success","message":"<wait_withdrawal>","data":null}`. Exception → 422.

### 4.6 Notifications (auth)

The `notifications()` relation always orders `created_at DESC`.

* **[35] GET /notifications**
  * Paginates 20, **then marks ALL of the user's notifications read**. The response still shows the pre-update `read_at`/`is_readed` values.
  * Paginated envelope (2.5.3) of R.Notification.
* **[34] GET /notifications/unread_notifications_count**
  * `{"data":{"count":n},"status":"success","message":""}`.
* **[36] GET /notifications/{id}** (uuid)
  * Owned or 404. Marks read if unread.
  * `{"data":R.Notification,"status":"success","message":""}`.
* **[37] DELETE /notifications/{id}**
  * Owned or 404. Delete.
  * `{"data":null,"status":"success","message":"<deleted_successfully>"}`.
* **[33] DELETE /delete_all_notifications**
  * Deletes all.
  * `{"status":"success","message":"<deleted_successfully>","data":null}`.

### 4.7 Orders (auth)

#### [40] GET /orders
* **Query:**
  * `from_date` (+ optional `to_date`, default today) filters `DATE(created_at)` inclusive.
  * `status`: `canceled` → `IN(client_cancel, provider_cancel, provider_reject)`; `returned` → `item_returned=1`; else exact match.
  * `provider_id`.
  * Order `created_at DESC`; `paginate()` (15 per page, `?page=`).
* **200 (pagination meta NOT emitted):**
```json
{"data":[R.SimpleOrder],"status":"success","message":"",
 "available_status":[{"key":"pending","value":"<api.orders.status.pending>","status":["pending"]},
  {"key":"preparing",…,"status":["preparing"]},{"key":"exit_from_the_store",…},{"key":"in_the_way",…},
  {"key":"delivered",…},{"key":"finished",…},
  {"key":"canceled","value":"<api.orders.status.canceled>","status":["client_cancel","provider_cancel","provider_reject"]},
  {"key":"returned","value":"<api.orders.status.returned>","status":["returned"]}]}
```
**[probed]**

#### [41] GET /orders/{id}
* Owned or 404.
* `{"data":R.Order,"status":"success","message":""}`.

#### [39] POST /orders — checkout
* **Pre-validation:** `address_data` is injected as the JSON of the owned address (`Address->toJson()`), or null.
* **Checks inside `rules()`**, in order (custom 422s, `{"status":"fail","message":…,"data":null}`):
  1. No cart → `api.carts.cart_is_empty`.
  2. Any cart item quantity > provider detail stock → `api.carts.check_the_quantity_of_the_products`.
  3. `code` given and coupon exists and `CheckCouponIsValide` fails → that coupon message (see [77]).
  4. `pay_type=='wallet'` and `wallet.balance < OrderOperation::calculationItemsPrice(cart, coupon).total` → `api.orders.there_is_not_enough_balance`. No address, so shipping is 0 here. A missing wallet → 500.
* **Rules:** `address_id required|exists:addresses,id,user_id,<authId>`; `pay_type required|in:wallet,card,cash`; `code nullable|exists:coupons,code`; `address_data nullable`; `note nullable|min:2|max:10000`.
* **Logic** (transaction; any exception → rollback → **500** `{"status":"fail","data":null,"message":"<something_went_wrong_please_try_again>"}`):
  1. `cart.provider.provider.is_open == 0` → 422 `api.messages.the_store_is_not_available_now`.
  2. `intval(cart.provider.wallet.balance) <= (int) setting('min_provider_wallet')` → 422 `dashboard.provider.order.messages.this_provider_not_available_now`. A provider without a wallet → exception → 500.
  3. `match_order_code = rand(100000,999999)`.
  4. `addProduct`: group cart items by `providerProductDetail.providerProduct.provider_id`. **One order per provider**, all sharing `match_order_code`. For each group:
     * `orders` insert: validated (`address_id, pay_type, address_data, note`; `code` dropped) + `user_id, match_order_code, provider_id, order_status_times` (stored as `[{"pending":"Y-m-d H:i"}]`).
     * For each item, `order_items` insert `{quantity, provider_product_id, provider_product_detail_id, main_price: price, have_offer: is_offer, price: offer ? price_after : price, total_price: price×qty}`.
     * Decrement `provider_product_details.quantity`, and decrement `product_details.quantity` of the first product_detail of that product (`where product_id`).
     * Shipping (`OrderOperation::shippingCalculation`):
       * `distance`: km(address ↔ order.provider.provider) × `shipping_price` (default 1).
       * `city`: `(city.shipping_price × providerCount × 75) / 100` when `city.is_shipping`. **If not shipping, `$distance` is undefined → exception → 500.**
       * Coupon `free_shipping` → 0. `total_product_for_discount_shipping` is NOT applied here.
     * `order_prices` insert `{app_percentage: setting('app_percentage') ?? 15 (false→0 if unset), total_item_price_before_discount: Σ, shipping_price, total_price: Σ+shipping}`.
     * `orders.distance` = distance.
     * Coupon (if `code`):
       * `coupons.num_of_used += 1` (**per provider order**);
       * `OrderOperation::CouponPrice` computed on the **whole cart**, not the group;
       * `order_coupons` insert `{order_id, user_id, coupon_id, coupon_data: coupon JSON, coupon_percentage, coupon_price}` (`order_price_id` stays NULL);
       * `order_prices.discount_value = couponPrice`.
     * VAT = vat% (default 1) × `total_item_price_before_discount` / 100.
     * `total_price` = (discount > Σ ? 0 : Σ − discount) + shipping + vat.
     * `app_price` = (setting app_percentage, default 1) × `total_price` / 100.
     * Update `order_prices`.
  5. Delete the user's cart (hard; items cascade).
  6. `$order` = the user's **latest** order (only the last provider's order is used from here on).
  7. If `pay_type=='wallet'`: insert `wallet_transactions {user_id, wallet_id, balance_before, balance_after: balance − order.total_price, amount, type:'withdrawal'}` (`order_id` dropped); `wallets.balance −= total_price` (**only the last order's total**); `order.is_payment='paid'`.
  8. Commit.
  9. `notifyProvider($order)`:
     * `ChangeOrderStatusNotification` via **database only** to the provider user. Data: `{"sender_data":{"id","full_name","avatar"},"title":{"ar","en"},"body":{"ar","en"},"notify_type":"client","notify_status":"pending","notify_id":orderId}`, from keys `dashboard.provider.order.notifications.{title|body}.pending`.
     * `ManagementNotification` (database) to all admins: `{"sender_data":"<json string>","notify_type":"order","notify_id","title","body"}`.
     * An exception here → 500, but the order is already committed.
* **200:** `{"data":R.Order(last order, refreshed),"status":"success","message":"<api.messages.send_successfully>"}`.

#### [42] POST /orders/{id}/is_payment
* **Rule:** `transactionId required|string|max:255`.
* **Logic:** owned order or 404.
  * `pay_type != 'card'` → 200 `{"data":R.Order,"status":"success","message":"<api.orders.confirm_the_payment_method>"}`.
  * Already paid → 200, message `the_order_has_been_prepaid`.
  * Otherwise set `is_payment='paid', transactionId` → 200, message `paid_successfully`. The transaction id is not verified.
  * Exception → 500 `something_went_wrong`.

#### [43] POST /orders/cancel_order/{order_id}
* **Rules** (`Provider\Order\ChangeStatusRequest`): `status required|in:preparing,exit_from_the_store,provider_reject,in_the_way,provider_cancel,client_cancel,delivered,finished`. If status ∈ {`provider_reject`, `provider_cancel ` (with a trailing space, so effectively never matched), `client_cancel`}: `rejected_reason required_without:reject_reason_id|string|max:225|min:2` and `reject_reason_id required_without:rejected_reason|numeric|exists:reject_reasons,id`.
* **Logic:**
  * `status=client_cancel`:
    1. Order owned **and `status=pending`**, else 404.
    2. Update `status='client_cancel'`, `reject_reason_id`, `provider_reject_reason = rejected_reason` (`status_times` dropped; `order_status_times` is not appended).
    3. Notify the provider (`database` + **FCM push**; title/body keys `…client_cancel`).
    4. Restore stock: `provider_product_details.quantity += item.quantity` (`product_details` is **not** restored).
    5. If `pay_type` ∈ {card, wallet}: refund `orderPrice.total_price` to the user's wallet (`wallet_transactions` type `charge` + increment). This happens **even if a card order was never paid.**
    6. 200: `{"status":"success","data":R.Order,"message":"<dashboard.provider.order.client_cancel>"}`.
  * Any other valid status → **200** `{"status":"fail","data":null,"message":""}` **[probed]**.
* **FCM payload** (`pushFcmNotes`): FCM HTTP v1 to project `ewanapp-119ff`, one request per device token of the target user, OAuth via the service account in `FIREBASE_CREDENTIALS` (base64 JSON).
  * Android: `{message:{token, notification:{title,body}, android:{notification:{sound:"res_audio.mp3",channel_id:"home_food"}}, data:{click_action:"FLUTTER_NOTIFICATION_CLICK"}}}`.
  * iOS: `{message:{token, notification:{title,body}, apns:{payload:{aps:{sound:"notification_sound.mp3",channel_id:"home_food"}}}}}`.
  * Title and body are in the **recipient's `users.locale`** (default `en`).
  * The extra `data` keys built in `toFcm` (`notify_type`, `notify_id`, …) are **not** sent.

#### [38] POST /return_orders
* **Pre-validation (`rules()`):** `foreach ($this->items …)` with `OrderItem::find(id)->quantity`. Missing `items` → **500** "foreach() argument must be of type array|object" **[probed]**. An unknown item id → 500.
* **Rules:** `order_id required|exists:orders,id`; `emoji nullable|numeric|integer|min:1|max:5`; `text nullable|string|max:250`; `images nullable|array|min:1`; `images.* nullable|image|mimes:jpeg,png,jpg,gif`; `items required|array|min:1`; `items.*.id required|numeric|exists:order_items,id,order_id,<order_id>`; `items.N.quantity required|numeric|max:<order_items.quantity>`.
* **Logic** (transaction; exceptions → 500 `something_went_wrong`):
  1. Order owner ≠ auth → 422 `you_dont_have_permission_to_this_order`.
  2. A return already exists → 422 `cant_send_return_request_more_than_one_time`.
  3. `setting('allowed_days_for_return')` set and `created_at + days < now` → 422 `you_skipped_the_allowed_days_for_return`.
  4. Create `return_orders {order_id, emoji, text}`.
  5. `ReturnOrderObserver::created`:
     * each image → `app_media` (folder `return_orders`);
     * each item → `return_order_items {return_order_id, item_id, returned_quantity: qty, returned_price: order_item.price × qty, status:'pending'}`.
  6. `orders.item_returned=1`.
  7. Commit.
  8. `total_returned_price = Σ returned_price`.
  9. Notify the provider (database + FCM, keys `…return_order`).
* **200:** `{"data":R.Order,"status":"success","message":"<send_successfully>"}`.

### 4.8 Help / static content (public)

* **[44] GET /countries**
  * All countries, `created_at DESC`.
  * `{"data":[R.Country],"status":"success","message":""}` **[probed]**.
* **[45] GET /country/{country_id}/cities**
  * Cities of the country, `created_at DESC` (unknown id → empty list).
  * `{"data":[R.City],"status":"success","message":""}`.
* **[46] GET /all_cities**
  * All cities, `created_at DESC`. Same shape.
* **[47] GET /about**, **[48] /policy**, **[49] /terms**
  * Ordered `ordering ASC`.
  * `{"data":[{"id","title":str|null,"desc":str|null,"image":url|null,"created_at":"Y-m-d"|null}],"status":"success","message":""}`.
* **[50] GET /contact**
  * All values are `(string) setting(...)`, so a missing setting gives `""`:
```json
{"data":{"lat":"","lng":"","description_location":"","phone":"<first of phones>","email":"","whatsapp":"","ios_link":"","android_link":"",
 "social":{"facebook":"","twitter":"","instagram":"","youtube":"","pinterest":"","snapchat":"","tik_tok":""}},"status":"success","message":""}
```
* **[51] GET /return_policy**
  * `{"data":{"return_policy":"<setting return_policy_ar if locale=='ar' else return_policy_en, or ''>"},"status":"success","message":""}`.
* **[52] POST /contact**
  * Rules: `full_name required|string|between:2,250`; `phone_code nullable|exists:countries,phone_code`; `phone required|numeric|digits_between:10,23`; `email nullable|email`; `title nullable|string|between:2,250`; `content required|string|between:2,10000`; `user_id nullable|exists:users,id` (injected from the token). `phone` is normalised.
  * Insert `contacts`. Model mutators **override** `full_name`/`email`/`phone`/`user_id` with the authenticated user's values when a token is present.
  * 200: `{"status":"success","data":null,"message":"<send_successfully>"}`.
* **[53] GET /main_category**
  * Active categories with no parent, `ordering ASC`.
  * `{"data":[R.Category],"status":"success","message":null}`. Note `message` is **null**, not `""`.
* **[54] GET /provider_categories/{provider_id}**
  * Provider user (`user_type=provider`) or 404. Active categories where `parent_id = user.providerCategory.category_id` (the first `provider_categories` row), `ordering ASC`.
  * `{"data":[R.Category],"status":"success","message":null}`.

### 4.9 Cart (public; guest via `guest_token`, user via optional Bearer)

The user cart is `carts{user_id=auth, guest_token NULL}`; the guest cart is `carts{guest_token=X, user_id NULL}`. Carts are hard-deleted and items cascade.

* **[55] GET /carts?guest_token=&address_id=&code=**
  * `code` → coupon (no validity check). Returns CartPayload with `message ""`.
  * **If no cart exists → 500** "Attempt to read property "id" on null": `$cart->id` is read before the null check **[probed]**.
* **[56] POST /carts**
  * Body: `provider_product_detail_id`, `quantity`, `guest_token`, `address_id`.
  * Pre-check in `rules()`: stock < requested (+ already in cart) → 422 `{"status":"fail","message":"<api.carts.needed_quantity_does_not_available>","data":null}`.
  * Rules: `provider_product_detail_id required|exists:provider_product_details,id`; `quantity required|numeric|min:1`; `user_id nullable` (injected); `guest_token nullable|required_if:user_id,null`.
  * Logic (transaction):
    * Guest with token: create a cart (`provider_id` = the detail's provider) if missing, else `updateOrCreate` the item, adding quantity. Items get `provider_id` = the cart's provider.
    * User: same, with items getting `provider_id` = the product's provider.
    * **Carts may mix providers** (the one-store check is commented out); the cart's `provider_id` stays the first one.
  * Response: CartPayload with message `added_successfully`. Exception → 500 `something_went_wrong`.
* **[57] DELETE /carts/{item_id}**
  * `CartProduct::findOrFail` (**not scoped to the caller's cart**).
  * If the caller's cart has ≤ 1 item, the caller's **whole cart** is deleted and the item is not touched. Then `cartResponse` → no cart → **500**.
  * Otherwise the item is deleted → CartPayload with message `deleted_successfully`.
* **[58] DELETE /carts**
  * No cart → `cartResponse('')` → 500 (unless a stray cart with both columns NULL exists).
  * Cart found → deleted → `cartResponse` → **500**. In practice this endpoint **always returns 500 after successfully deleting**.
* **[59] PUT /carts/update_count**
  * Body: `cart_product_id`, `count`, `guest_token`, `address_id`.
  * `rules()`: the item must belong to the user cart or the guest cart, else 404; detail `findOrFail`; stock < count → 422 `needed_quantity_does_not_available`.
  * Rules: `count required|numeric|min:1`; `cart_product_id required|exists:cart_products,id`; `user_id nullable`; `guest_token nullable|required_if:user_id,null|exists:carts,guest_token`.
  * Sets quantity → CartPayload with message `added_successfully`.
* **[60] POST /carts/reorder/{order_id}**
  * No auth middleware. Without a token, `$user->id` throws → 500 `something_went_wrong`.
  * Logic:
    1. Owned order or 404 (inside try, so → 500).
    2. Delete the user cart; create a cart with `provider_id` = the order provider.
    3. For each item: detail `findOrFail`; stock < qty → **422** `needed_quantity_does_not_available`. The transaction is left open and implicitly rolled back.
    4. Create items without `provider_id`.
    5. Commit.
  * Response: CartPayload with message `added_successfully` (address = the order's address).

### 4.10 Home, catalogue, search

* **[63] GET /home** **[probed]**
```json
{"data":[
  {"type":"sliders","text":null,"data":[R.Slider…]},
  {"type":"sub_category","text":null,"data":[R.SubCategory…]},
  {"type":"slider","text":null,"data":R.Slider|null},
  {"type":"products","text":"<api.messages.most_orders>","data":[R.SimpleProduct ×≤5]},
  {"type":"slider","text":null,"data":R.Slider|null}],
 "status":"success","message":""}
```
  * `sub_category`: up to 5 active root categories that have children, `ordering ASC`.
  * `products`: 5 **random** provider products that have a product (no active/verified filter).
  * Sliders, all active and ordered `ordering ASC`:
    * s1 = first, s2 = second, s3 = first not in {s1, s2};
    * the `sliders` list = all active **except s2 and s3** (so it includes s1);
    * entry 3 = s2, entry 5 = s3.
  * **R.Slider**: `{"id","name":str|null,"image":url,"category_id":int|null,"category_name":str|null,"provider":R.ProviderUser|null}`.
* **[61] GET /providers?city_id=**
  * `providers` rows, `created_at DESC`.
  * `{"data":[{"id","user_id","store_name"?,"image"}],"status":"success","message":null}`.
* **[62] GET /providers/{user}**
  * `User::findOrFail` (any user_type) → 404.
  * Response `{"data":{…},"status":"success","message":null}` with data:
    * `id` (user id);
    * `user_id`: always `0` (User has no `user` relation);
    * `store_name`: always `null`;
    * `image`: User image accessor (`/storage/images/user/{users.image}` or default avatar);
    * `categories`: `[R.ProvCat]`, from categories in `provider_categories` (user_id = {user}) → `{"id","name","image","count_of_children","sub_categories":[…]}`. `sub_categories` = **all** `category_provider` categories of {user} (not filtered by parent), each `{"id","name","image","count_of_children","sub_categories":[recursive {id,name,image,count_of_children,sub_categories}]}`. `[]` when none.
    * `products`: `[R.Product (Product variant)]` of `products.provider_id = {user}`.
* **[64] GET /categories/{id}**
  * Active children of id, `ordering ASC`.
  * `{"data":[R.Category],"status":"success","message":null}`.
* **[65] GET /get_categories?provider_id=**
  * With `provider_id`: categories listed in `provider_categories` for that user → `[R.ProviderCategory]`. An unknown provider → 500.
  * Without: active non-root categories that have children, `ordering ASC` → `[R.Category]`.
  * `message: null`.
* **[66] GET /rate_titles**
  * `created_at DESC`.
  * `{"data":[R.RateTitle],"status":"success","message":""}`.
* **[67] GET /reject_reasons?type=**
  * Optional filter, `created_at DESC`.
  * `{"data":[R.RejectReason],"status":"success","message":""}`.
* **[71] GET /category/{id}/products**
  * Query: `sorted` ∈ {`top_rate`, `price_low_to_high`, `price_high_to_low`, `new_arrival`, `most_popular`, `recommended`}; `from_price`, `to_price` (on `price`, not `price_after`); `provider_id`; `color_ids`, `size_ids` (array or JSON string); `features` (array or JSON string of `{feature_id,value_id}`, matched with `JSON_CONTAINS` as **strings**).
  * Category `firstOrFail` → 404. The category set = leaf descendants (`lastLevel`), or the category itself.
  * Filters: product `is_active=1` and `verification_status='verified'`; a matching `provider_product_details` row exists.
  * Sorting:
    * non-random sorts join details: `ORDER BY provider_product_details.<col> <dir>` (`top_rate` → `rate_avg DESC`; price sorts → `price_after`, **NULL for non-offers**; `new_arrival` → `created_at DESC`; default → `id DESC`), `GROUP BY provider_product_id`, `DISTINCT` (needs non-strict SQL mode);
    * `recommended` → `RAND()`;
    * `most_popular` → join `order_items`, `COUNT DESC`. This is an inner join, so products never ordered are excluded.
  * `paginate(16)`. Paginated envelope of R.SimpleProduct, `message: null`.
* **[72] GET /products/{id}** (`provider_products.id`)
  * Product `findOrFail` → 404. Category = the first category linked to the product; **none → 500**.
  * `products` = 6 latest provider products in that category (no active/verified filter; may include itself).
  * No verification filter: unverified products are viewable.
  * `{"data":R.Product,"status":"success","message":"","products":[R.SimpleProduct]}`.
* **[73] GET /provider/{user}/category/{category}/products**
  * Implicit binding → 404 for either.
  * `category.product()` (via `category_products`) where `products.provider_id = user`, `ORDER BY created_at DESC`.
  * `{"data":[ProviderHelpProduct],"status":"success","message":""}`, each item:
    * `id`, `name_ar`, `name_en`, `desc_ar`, `desc_en`, `code` (all `(string)`, from `translate()`; a missing translation → 500);
    * `media`: `[{"id","image"}]`;
    * `categories`: `[SimpleCategory]`, each `{id,is_active,provider_add_product,have_size,have_color,parent:SimpleCategory|null (recursive),ordering:int|null,label:name|null,slug|null,desc|null,tag:null,image,count_of_children,count_of_products}`;
    * `product_details`: `[{"id","price":raw,"offer_price":int,"currency","quantity":raw,"color":R.Color|null,"size":R.Size|null,"limit_num":raw|null,"media":[{"id","image"}] (option product_detail) | []}]`;
    * `has_pending_update`: bool, `pending_child_id`: int|null, `is_parent`: bool.
* **[68] GET /products/search?type=&name=&guest_token=**
  * `type=product`: provider products whose product matches `(is_active AND verified AND any-locale name LIKE %name%) OR any-locale desc LIKE %name%`. The OR **bypasses** the active/verified filter. `created_at DESC`, paginate 16 → paginated R.SimpleProduct, `message ""`.
  * `type=provider`: `providers.store_name LIKE`, `created_at DESC`, paginate 16 → paginated **R.ProviderUser**.
  * Both: if `3 ≤ len(name) < 180` and a `guest_token` is present and no `searches{name, guest_token}` row exists → insert one. `user_id` is never set.
  * Any other or missing `type` → controller returns `null` → **HTTP 200 with an empty body** (`Content-Type: text/html`).
* **[69] GET /get_search_history?guest_token=**
  * `{"data":[{"id","name"}] (rows for that token, insertion order),"popular":[{"name":"…"}] (top 5 names by count across ALL users),"status":"success","message":""}`.
* **[70] GET /clear_search_history?guest_token=&search_id=**
  * With `search_id`: delete that row (scoped by token).
  * Without: delete all rows for the token. With **no token** this deletes every row whose `guest_token IS NULL`.
  * Both return `{"data":[],"status":"success","message":""}`.
* **[78] GET /category/{category_id}/filter**
  * Category `findOrFail` → 404. Response:
```json
{"data":{"sizes":[R.Size]|[],"features":[{"feature":null,"value":null},…],"min_price":float,"max_price":float,"currency":"ر.س",
         "colors":[R.Color]|[],
         "sort":[{"key":"top_rate","value":"<api.sort.top_rate>"},{"key":"price_low_to_high",…},{"key":"price_high_to_low",…},
                 {"key":"new_arrival",…},{"key":"most_popular",…},{"key":"recommended",…}]},
 "status":"success","message":""}
```
  * `root` = the top ancestor.
  * `sizes` = the category's plus its ancestors' sizes, if `root.have_size`.
  * `features` = the category's plus its ancestors' features. `FeatureResource` is applied to `Feature` models instead of `{feature_id,value_id}` arrays, so **every element is `{"feature":null,"value":null}`**.
  * `min_price`/`max_price` = MIN/MAX `provider_product_details.price` over leaf-category products (no active filter; 0 when none).
  * `colors` = **all** colours if `root.have_color`.
  * `sort` is merged into `data` via `array_merge_recursive`.

### 4.11 Favourites

* **[74] GET /favourites?guest_token=** (v1)
  * User → their favourite details; else guest-token favourites; else `[]`.
  * `{"data":[R.Fav],"status":"success","message":""}` **[probed empty]**.
  * **R.Fav** (`FavouriteProductDetailResource`): `{"id","quantity","price","is_offer","percentage","price_after","currency","color":R.Color|null,"size":R.Size|null,"features":[R.Feature]|null,"media":[≤1],"is_fav":bool,"rate","product":{"id","provider":R.SimpleProvider|null,"name":str|null,"media":[R.Media]}}`.
* **[75] POST /products/{provider_product_detail_id}/fav** (v1)
  * `provider_product_detail_id` is taken from the route. Rules: `required|exists:provider_product_details,id`; `guest_token nullable|string`.
  * Toggle (hard delete or insert) for the user, or for the guest token. A guest with no token creates rows with `guest_token NULL, user_id NULL`.
  * `{"data":{"is_fav":true|false},"status":"success","message":"<edited_successfully>"}`.
* **[79] GET /api/v2/client/favourites**
  * Same as [74], plus `whereHas('product', verification_status='verified')`. A detail with a NULL `product_id` is excluded.
* **[80] POST /api/v2/client/products/{id}/fav**
  * Same as [75], but first `ProviderProductDetail::findOrFail` → 404; `->product` null → 500.
  * `verification_status != 'verified'` → 422 `{"status":"fail","data":null,"message":"<api.messages.product_not_available>"}`. That key exists **only in en**, so the ar locale falls back to English `Product not available`.

### 4.12 Coupons

* **[76] GET /coupons**
  * `is_active=1 AND max_used_num > 'num_of_used'`. The right-hand side is a **string literal**, so this is effectively `max_used_num > 0` (NULL excluded). Plus `DATE(start_at) <= today AND DATE(end_at) >= today`. `paginate(6)`.
  * Paginated R.Coupon **[probed]**.
* **[77] POST /check_coupon** (opt)
  * Body: `code`, `guest_token`, `address_id`.
  * `rules()`: if the coupon exists, run `CheckCouponIsValide`. Each failing check **overwrites** the message, so the **last failing check wins**, in this order:
    1. `is_active==0` → `api.coupons.not_active`
    2. `max_used_num <= num_of_used` (a NULL max counts as true!) → `coupon_is_expired`
    3. the user's orders using it ≥ `max_used_for_user` → `You_have_exceeded_number_of_times_you_used_coupon`
    4. not (`start_at < now < end_at`, strict) → `expired_date`
  * Any failure → 422 `{"status":"fail","message":…,"data":null}`.
  * Rules: `code required|exists:coupons,code`; `guest_token nullable`; `address_id nullable|exists:addresses,id`.
  * Response: CartPayload (CouponController variant: plain shipping, and **no 500 when the cart is missing**; it returns the empty payload).

---

## 5. Migration gotchas (reproduce exactly unless the team decides otherwise)

### Envelope and status codes
1. Three envelope families coexist (2.5). Pagination meta appears **only** for coupons, notifications, product list and product search, and is **absent** for orders even though orders are paginated.
2. `message` is `null` (not `""`) for `main_category`, `provider_categories`, `categories/{id}`, `get_categories`, `providers`, `providers/{user}` and the product list.
3. Validation 422 uses the stock Laravel shape with the English literal `"The given data was invalid."`. Custom 422s use `{"status":"fail","message","data":null}`. Both coexist on the same endpoint.
4. HTTP 200 carrying `"status":"fail"`: `cancel_order` with a non-cancel status. `check_code` returns **200 "success"** with a wrong code. `reset_password` returns success even when the code doesn't match.
5. Odd status codes:
   * login bad credentials **402**; inactive/banned/non-client **403**;
   * `update_lang`/`edit_password` exceptions **401**;
   * **405 → 403** and **429 → 403**, both with "الصفحة غير موجودة";
   * `verify` exception → `dd()` → **500 HTML dump**.
6. Error bodies from the global handler and the auth failure are **always Arabic** regardless of `Accept-Language`.

### Types
7. Tinyint booleans emitted raw as `0`/`1`: `store.is_open` (R.SimpleStore), `SimpleOrder.item_returned`, `OrderItem.is_rated`. Elsewhere they are real booleans.
8. `dev_message` is a JSON number in register/edit_number/login, but the string `"1111"` in resend_code. `forgot_password` returns `data.code` (number).
9. `R.Rate.images` (and any `getImagesAttribute` output) is an **object keyed "1","2",…** when non-empty and `[]` when empty.
10. `return_policy` inside the product resource is the JSON literal `false` when the setting is missing.
11. `discount_amount` becomes `null` when 0. Address `lat`/`lng` become `null` when 0.
12. Floats print without `.0`. Raw profile and provider `lat`/`lng` are FLOAT(8,4) numbers. Unicode and `/` are escaped in the raw bytes.

### Typos and fixed strings
13. Misspelled keys and paths that are part of the contract:
    * `applly_coupon_on` (always `""`)
    * `is_readed`
    * `create_at` / `create_time` (wallet)
    * `wallet_transations`, `all_transations`
    * `ProviderSubCategoryResouurce` (internal only)
    * `addtion_options` (DB column)
    * `trans('api.messages.EGP')` → `ر.س`/`SAR`
14. `create_time` format `H:i a` (e.g. `14:05 pm`). Notification `created_at` is `d/m/Y`. `created_time` is a Carbon `diffForHumans` string in ar/en; the .NET port needs a Carbon-equivalent humaniser for both languages.
15. Missing translation keys are returned **as the key text** (e.g. `api.messages.not_modified_try_again`). `api.messages.product_not_available` exists only in en.

### Behaviour bugs to decide on
16. `GET /carts` with no cart, `DELETE /carts`, and `DELETE /carts/{last item}` return **500**: `$cart->id` is read before the null check. The deletes still commit. Recommend a team decision: reproduce, or return the empty-cart payload (the Flutter app apparently tolerates it).
17. Cart `shipping_price` (CartController only) is multiplied by `providerCount × 0.75`, but `total_price` uses the raw shipping. CouponController's payload does not multiply.
18. Checkout:
    * splits orders per provider but uses **only the last created order** for the wallet debit, the response and the notification;
    * increments coupon `num_of_used` once per provider order and applies the whole-cart coupon discount to each provider order;
    * `shipping_on=city` with a non-shipping city → 500 (undefined `$distance`);
    * `app_percentage` stored as 0 when the setting is missing, while `app_price` uses 1%.
19. `client_cancel` doesn't append to `order_status_times` (the passed key `status_times` is silently dropped). It refunds card orders even when unpaid, and restores only `provider_product_details` stock.
20. Silent mass-assignment drop of non-columns (2.10) must be preserved. Do not fail on extra keys.
21. `login` has no `phone_code` or `user_type` in the credentials, so it picks the first user by phone. It sets `users.locale=NULL` when `locale` isn't sent, which then drives FCM language (fallback `en`).
22. `POST /profile` always overwrites profile `lat`/`lng`/`location_description`, with NULL when not sent.
23. `resend_code` stores `"1111"` but SMSes a random code when SMS is enabled. `edit_number` doesn't update `verified_code`. `register` sends no SMS.
24. `add_phone`/`verify_phone`/`contact` use `digits_between:10,23`, which rejects 9-digit Saudi numbers. `add_phone` always uses code 1111.
25. Product search's `orWhereTranslationLike` bypasses the active/verified filters. `products/{id}` and home "most orders" show unverified or inactive products. The filter endpoint's `features` is always a list of `{feature:null,value:null}`.
26. Price sorts order by `price_after`, which is NULL for non-offer rows. `most_popular` excludes never-ordered products. Default sort is `provider_product_details.id DESC`, grouped. MySQL `strict=false` (no `ONLY_FULL_GROUP_BY`) is required for these queries to keep working.
27. `max_used_num > 'num_of_used'` compares against a string literal (≡ `> 0`). `CheckCouponIsValide` treats a NULL `max_used_num` as exhausted. The coupon date window is inclusive by date in the list but strict by datetime in check.
28. `delete_my_account` and every model delete here are **hard deletes**: `deleted_at` columns exist but models lack SoftDeletes (except Product, ProductDetail, ProductMedia). FK cascades do the rest.
29. `GET /profile` mints a new token every call. Tokens never expire. `?token=` is accepted as an auth source. `client_middleware` is never applied, so providers can use client endpoints.
30. `providers/{user}` returns `user_id:0` and `store_name:null` for every user. `R.ProviderUser.categories` and `is_pay_his_arrears` are computed from the **viewer**, not the provider.
31. `clear_search_history` is a GET that deletes. Without `guest_token` it wipes all NULL-token rows. The search with no/unknown `type` returns an empty 200 body.
32. `DELETE /carts/{item_id}` is not scoped to the caller's cart (IDOR), and on a 1-item cart deletes the caller's cart instead of the item.
33. `POST /return_orders` without `items` → 500 (validation never runs).
34. `orders` index: `to_date` defaults to today; `status=returned` filters `item_returned=1`.
35. Locale is the raw `Accept-Language` string. Only exact `ar`/`en` get those translations; anything else gets English text and can 500 in notifications.
36. Image URLs: storage images use **APP_URL** while default placeholders use the **request host**. Product media with NULL `product_details_id` produce a `//` path.
37. Throttle 60 req/min per user id or IP. The success headers `X-RateLimit-Limit`/`X-RateLimit-Remaining` are present on every response.
38. Timezone `Asia/Riyadh` for `now()`, `date()`, `whereDate`, and `order_status_times` strings (`Y-m-d H:i`).
39. Side-channel writes that the admin/provider frontends read must keep identical shapes:
    * `notifications.type` class strings `App\Notifications\Order\Client\ChangeOrderStatusNotification` and `App\Notifications\ManagementNotification`;
    * `data` JSON layouts (4.5, 4.7);
    * `orders.address_data` = Address JSON;
    * `order_coupons.coupon_data` = Coupon JSON (with appended attributes).

---

## 6. Unresolved / needs confirmation

* **Production DB schema** may differ from the migrations. All observations are against the migration-built local DB. If prod has extra columns, e.g. `orders.status_times`, `orders.code`, `wallet_transactions.order_id`, `addresses.desc`, `order_coupons.order_price_detail_id`, the "silently dropped" writes in 2.10 would actually persist there.
* **`APP_DEBUG` in production** decides whether 500 bodies are `{"message":"Server Error"}` or full traces. Flutter shows a generic error either way.
* **Value of `use_sms_service` and other settings in prod** decides whether codes are 1111 and whether SMS HTTP calls (which can turn successes into 422s) happen.
* Most heavy-data paths were analysed from code only: checkout, cancel, return, rates, product list/filter, sliders. The local DB has no categories, products or orders. Only empty-state responses and validation paths were probed.
* Carbon `diffForHumans` exact Arabic phrasing (pluralisation forms) must be taken from the Carbon `ar` locale file when implementing.

---

## Appendix A — Files read in full (path | lines)

Supporting reads not listed in the table:
* migration `up()` bodies for all 84 migrations;
* `config/jwt.php`, `config/filesystems.php`, `config/database.php` (options), `config/app.php` (timezone/locale);
* the `attributes` sections of `resources/lang/{ar,en}/validation.php`, and the provider/order/wallet blocks of `resources/lang/{ar,en}/dashboard.php`;
* vendor internals used to confirm behaviour: `ResourceResponse`, `PaginatedResourceResponse`, `CollectsResources`, `ConditionallyLoadsAttributes::filter`, `JsonResource::resolve`, `GuardsAttributes::isGuardableColumn`, `Foundation\Exceptions\Handler` (validation and JSON shapes), `HandleExceptions::handleError`, `laravel/helpers` `array_except`, Symfony `dd()`;
* Flutter `lib/config/server_gate.dart` (headers only).

Confirmed **unrouted** for the client app, so not part of the contract: `app/Http/Controllers/Api/Help/**` and `app/Http/Controllers/Api/User/**` (their only routes live in the fully commented-out `routes/api.php`), `SocialLoginController` (route commented out), and `HomeController@provider` (route commented out).

| File | Lines |
|---|---|
| `routes/api.php` | 165 |
| `routes/api/client.php` | 155 |
| `routes/api/v2/client.php` | 22 |
| `app/Providers/RouteServiceProvider.php` | 97 |
| `app/Http/Kernel.php` | 82 |
| `app/Http/Middleware/setLocale.php` | 21 |
| `app/Http/Middleware/Authenticate.php` | 24 |
| `app/Http/Middleware/ClientMiddleware.php` | 27 |
| `app/Http/Middleware/TrimStrings.php` | 19 |
| `app/Exceptions/Handler.php` | 110 |
| `app/Http/Controllers/Controller.php` | 13 |
| `app/Http/helpers.php` | 659 |
| `app/Traits/Cart.php` | 250 |
| `app/Traits/OrderOperation.php` | 378 |
| `app/Rules/PhoneNumberByCountry.php` | 60 |
| `config/auth.php` | 117 |
| `config/translatable.php` | 145 |
| `app/Http/Controllers/Api/Client/Address/AddressController.php` | 124 |
| `app/Http/Controllers/Api/Client/Auth/AuthController.php` | 320 |
| `app/Http/Controllers/Api/Client/Auth/SocialLoginController.php` | 52 |
| `app/Http/Controllers/Api/Client/Cart/CartController.php` | 187 |
| `app/Http/Controllers/Api/Client/Coupon/CouponController.php` | 88 |
| `app/Http/Controllers/Api/Client/Favourite/FavouriteController.php` | 55 |
| `app/Http/Controllers/Api/Client/Filter/FilterController.php` | 30 |
| `app/Http/Controllers/Api/Client/Help/CategoryController.php` | 27 |
| `app/Http/Controllers/Api/Client/Help/CityController.php` | 23 |
| `app/Http/Controllers/Api/Client/Help/CountryController.php` | 18 |
| `app/Http/Controllers/Api/Client/Help/SettingController.php` | 69 |
| `app/Http/Controllers/Api/Client/Home/HomeController.php` | 156 |
| `app/Http/Controllers/Api/Client/Notification/NotificationController.php` | 46 |
| `app/Http/Controllers/Api/Client/Order/OrderController.php` | 277 |
| `app/Http/Controllers/Api/Client/Order/ReturnOrderController.php` | 73 |
| `app/Http/Controllers/Api/Client/Product/ProductController.php` | 206 |
| `app/Http/Controllers/Api/Client/Rate/RateController.php` | 91 |
| `app/Http/Controllers/Api/Client/User/UserController.php` | 152 |
| `app/Http/Controllers/Api/Client/Wallet/WalletController.php` | 93 |
| `app/Http/Controllers/Api/V2/Client/Favourite/FavouriteController.php` | 66 |
| `app/Http/Requests/Api/ApiMasterRequest.php` | 29 |
| `app/Http/Requests/Api/Client/Address/AddressRequest.php` | 61 |
| `app/Http/Requests/Api/Client/Address/IsDefaultRequest.php` | 30 |
| `app/Http/Requests/Api/Client/Auth/CheckCodeRequest.php` | 52 |
| `app/Http/Requests/Api/Client/Auth/EditNumberRequest.php` | 57 |
| `app/Http/Requests/Api/Client/Auth/ForgetPasswordRequest.php` | 46 |
| `app/Http/Requests/Api/Client/Auth/LogoutRequest.php` | 31 |
| `app/Http/Requests/Api/Client/Auth/RegisterRequest.php` | 70 |
| `app/Http/Requests/Api/Client/Auth/ResendCodeRequest.php` | 45 |
| `app/Http/Requests/Api/Client/Auth/ResetPasswordRequest.php` | 54 |
| `app/Http/Requests/Api/Client/Auth/SocialLoginRequest.php` | 53 |
| `app/Http/Requests/Api/Client/Auth/VerifyRequest.php` | 64 |
| `app/Http/Requests/Api/Client/Auth/loginRequest.php` | 79 |
| `app/Http/Requests/Api/Client/Cart/CartRequest.php` | 77 |
| `app/Http/Requests/Api/Client/Cart/UpdateProductCountRequest.php` | 58 |
| `app/Http/Requests/Api/Client/Coupon/CheckCouponRequest.php` | 51 |
| `app/Http/Requests/Api/Client/Favourite/FavRequest.php` | 40 |
| `app/Http/Requests/Api/Client/Help/ContactRequest.php` | 49 |
| `app/Http/Requests/Api/Client/Order/IsPaymentRequest.php` | 30 |
| `app/Http/Requests/Api/Client/Order/OrderRequest.php` | 85 |
| `app/Http/Requests/Api/Client/Order/ReturnOrderRequest.php` | 43 |
| `app/Http/Requests/Api/Client/Rate/ProviderProductRateRequest.php` | 47 |
| `app/Http/Requests/Api/Client/User/AddPhoneRequest.php` | 41 |
| `app/Http/Requests/Api/Client/User/EditProfileRequest.php` | 65 |
| `app/Http/Requests/Api/Client/User/UpdateLangRequest.php` | 30 |
| `app/Http/Requests/Api/Client/User/UpdatePasswordRequest.php` | 40 |
| `app/Http/Requests/Api/Client/User/VerifyCodeRequest.php` | 42 |
| `app/Http/Requests/Api/Client/UserSearchRequest.php` | 31 |
| `app/Http/Requests/Api/Client/Wallet/ChargeRequest.php` | 42 |
| `app/Http/Requests/Api/Client/Wallet/WithdrawalRequest.php` | 55 |
| `app/Http/Requests/Api/Provider/Order/ChangeStatusRequest.php` | 41 |
| `app/Http/Resources/Api/Client/Address/AddressResource.php` | 34 |
| `app/Http/Resources/Api/Client/Cart/CartItemResource.php` | 30 |
| `app/Http/Resources/Api/Client/Cart/CartResource.php` | 24 |
| `app/Http/Resources/Api/Client/Coupon/CouponResource.php` | 28 |
| `app/Http/Resources/Api/Client/Favourite/FavProductResource.php` | 26 |
| `app/Http/Resources/Api/Client/Favourite/FavouriteProductDetailResource.php` | 40 |
| `app/Http/Resources/Api/Client/Filter/CategoryFilterResource.php` | 60 |
| `app/Http/Resources/Api/Client/Help/AboutResource.php` | 25 |
| `app/Http/Resources/Api/Client/Help/CategoryResource.php` | 29 |
| `app/Http/Resources/Api/Client/Help/CityResource.php` | 22 |
| `app/Http/Resources/Api/Client/Help/ColorResource.php` | 24 |
| `app/Http/Resources/Api/Client/Help/CountryResource.php` | 25 |
| `app/Http/Resources/Api/Client/Help/FeatureResource.php` | 24 |
| `app/Http/Resources/Api/Client/Help/FeatureValueResource.php` | 22 |
| `app/Http/Resources/Api/Client/Help/PrivacyResource.php` | 25 |
| `app/Http/Resources/Api/Client/Help/ProviderCategoryResource.php` | 39 |
| `app/Http/Resources/Api/Client/Help/ProviderSubCategoryResource.php` | 31 |
| `app/Http/Resources/Api/Client/Help/SizeResource.php` | 23 |
| `app/Http/Resources/Api/Client/Help/SubCategoryResource.php` | 24 |
| `app/Http/Resources/Api/Client/Help/TermsResource.php` | 25 |
| `app/Http/Resources/Api/Client/Home/SearchResource.php` | 22 |
| `app/Http/Resources/Api/Client/Home/SliderResource.php` | 29 |
| `app/Http/Resources/Api/Client/Notification/NotificationResource.php` | 32 |
| `app/Http/Resources/Api/Client/Order/OrderItemResource.php` | 34 |
| `app/Http/Resources/Api/Client/Order/OrderPriceResource.php` | 33 |
| `app/Http/Resources/Api/Client/Order/OrderResource.php` | 115 |
| `app/Http/Resources/Api/Client/Order/ReturnOrderItemResource.php` | 27 |
| `app/Http/Resources/Api/Client/Order/ReturnOrderResource.php` | 28 |
| `app/Http/Resources/Api/Client/Order/SimpleOrderResource.php` | 39 |
| `app/Http/Resources/Api/Client/Product/ProductDetailResource.php` | 37 |
| `app/Http/Resources/Api/Client/Product/ProductMediaResource.php` | 33 |
| `app/Http/Resources/Api/Client/Product/ProductResource.php` | 48 |
| `app/Http/Resources/Api/Client/Product/ProviderProductDetailResource.php` | 41 |
| `app/Http/Resources/Api/Client/Product/SimpleProductDetailResource.php` | 37 |
| `app/Http/Resources/Api/Client/Product/SimpleProductResource.php` | 30 |
| `app/Http/Resources/Api/Client/Provider/DetailedProviderResource.php` | 32 |
| `app/Http/Resources/Api/Client/Provider/ProviderCategoryResource.php` | 34 |
| `app/Http/Resources/Api/Client/Provider/ProviderResource.php` | 24 |
| `app/Http/Resources/Api/Client/Provider/ProviderSubCategoryResouurce.php` | 31 |
| `app/Http/Resources/Api/Client/Rate/MyRateResource.php` | 41 |
| `app/Http/Resources/Api/Client/Rate/ProviderProductRateResource.php` | 36 |
| `app/Http/Resources/Api/Client/Rate/RateTitleResource.php` | 23 |
| `app/Http/Resources/Api/Client/User/SimpleProviderResource.php` | 26 |
| `app/Http/Resources/Api/Client/User/SimpleStoreResource.php` | 26 |
| `app/Http/Resources/Api/Client/User/SimpleUserResource.php` | 32 |
| `app/Http/Resources/Api/Client/User/UserResource.php` | 33 |
| `app/Http/Resources/Api/Client/Wallet/WalletTransactionResource.php` | 30 |
| `app/Http/Resources/Api/Help/RejectReasonResource.php` | 27 |
| `app/Http/Resources/Api/General/SimpleUserResource.php` | 26 |
| `app/Http/Resources/Api/Provider/User/ProviderResource.php` | 54 |
| `app/Http/Resources/Api/Provider/Help/ProductResource.php` | 33 |
| `app/Http/Resources/Api/Provider/Help/CategoryResource.php` | 30 |
| `app/Http/Resources/Api/Provider/Help/ProductMediaResource.php` | 33 |
| `app/Http/Resources/Api/Provider/Help/ProductDetailResource.php` | 29 |
| `app/Http/Resources/Api/Provider/Help/CountryResource.php` | 25 |
| `app/Http/Resources/Api/Provider/Help/CityResource.php` | 22 |
| `app/Http/Resources/Api/Provider/Help/DistrictResource.php` | 22 |
| `app/Http/Resources/Api/Provider/Help/ColorResource.php` | 24 |
| `app/Http/Resources/Api/Provider/Help/SizeResource.php` | 23 |
| `app/Http/Resources/Api/Provider/Help/ProductDetailMediaResource.php` | 22 |
| `app/Http/Resources/Api/Dashboard/Category/SimpleCategoryResource.php` | 46 |
| `app/Models/User.php` | 269 |
| `app/Models/Profile.php` | 33 |
| `app/Models/Provider.php` | 64 |
| `app/Models/Address.php` | 26 |
| `app/Models/AppMedia.php` | 15 |
| `app/Models/Cart.php` | 30 |
| `app/Models/CartProduct.php` | 31 |
| `app/Models/Category.php` | 74 |
| `app/Models/City.php` | 71 |
| `app/Models/Color.php` | 35 |
| `app/Models/Contact.php` | 112 |
| `app/Models/Country.php` | 81 |
| `app/Models/Coupon.php` | 36 |
| `app/Models/Device.php` | 15 |
| `app/Models/FavouriteProduct.php` | 16 |
| `app/Models/Feature.php` | 26 |
| `app/Models/FeatureValue.php` | 21 |
| `app/Models/Order.php` | 45 |
| `app/Models/OrderCoupon.php` | 27 |
| `app/Models/OrderItem.php` | 19 |
| `app/Models/OrderPrice.php` | 15 |
| `app/Models/Product.php` | 181 |
| `app/Models/ProductDetail.php` | 92 |
| `app/Models/ProductMedia.php` | 17 |
| `app/Models/ProviderCategory.php` | 21 |
| `app/Models/ProviderProduct.php` | 41 |
| `app/Models/ProviderProductDetail.php` | 49 |
| `app/Models/ProviderProductRate.php` | 71 |
| `app/Models/RateTitle.php` | 17 |
| `app/Models/RejectReason.php` | 20 |
| `app/Models/ReturnOrder.php` | 57 |
| `app/Models/ReturnOrderItem.php` | 26 |
| `app/Models/Search.php` | 15 |
| `app/Models/Setting.php` | 10 |
| `app/Models/Size.php` | 25 |
| `app/Models/Slider.php` | 59 |
| `app/Models/Term.php` | 46 |
| `app/Models/About.php` | 45 |
| `app/Models/Privacy.php` | 45 |
| `app/Models/UpdatePhone.php` | 11 |
| `app/Models/wallet.php` | 11 |
| `app/Models/walletTransaction.php` | 37 |
| `app/Models/withdrawal.php` | 16 |
| `app/Models/District.php` | 56 |
| `app/Models/SocialLogin.php` | 12 |
| `app/Models/CategoryProduct.php` | 27 |
| `app/Observers/UserObserver.php` | 88 |
| `app/Observers/ProviderObserver.php` | 43 |
| `app/Observers/ProviderProductRateObserver.php` | 26 |
| `app/Observers/ReturnOrderObserver.php` | 36 |
| `app/Notifications/ManagementNotification.php` | 61 |
| `app/Notifications/Order/Client/ChangeOrderStatusNotification.php` | 76 |
| `resources/lang/ar/api.php` | 121 |
| `resources/lang/en/api.php` | 123 |
| `resources/lang/ar/pagination.php` | 17 |
| `resources/lang/en/pagination.php` | 19 |
| **Total** | **10662** |

## Appendix B — Message keys used by client endpoints (ar / en)

| Key | ar | en |
|---|---|---|
| api.auth.success_sign_up | تم التسجيل بنجاح | you are registered successfully |
| api.auth.not_registered_try_again | لم يتم التسجيل ! حاول مرة أخرى | register failed , please try again |
| api.auth.change_number_successfully | تم تغيير رقم الهاتف بنجاح | change phone successfully |
| api.auth.wrong_code_please_try_again | كود التفعيل خطأ حاول مرة أخرى | incorrect code , please try again |
| api.auth.sent_code_successfully | " تم إرسال الكود بنجاح" (leading space) | code sent successfully |
| api.auth.failed | بيانات الإعتماد هذه غير متطابقة مع البيانات المسجلة لدينا. | These credentials do not match our registered data. |
| api.auth.account_is_not_activated | الحساب غير مفعل | The account is not activated |
| api.auth.account_banned_by_admin | الحساب محظور من الإدارى بسبب:ban_reason | The account is banned by admin :ban_reason |
| api.auth.user_not_found | رقم الهاتف غير صحيح أو الحساب غير مفعل | The phone number is incorrect or the account is not activated |
| api.auth.code_is_true | الكود المدخل صحيح | *(missing in en → key text `api.auth.code_is_true`)* |
| api.auth.first_verify_account | تأكد من تفعيل الحساب أولاً | first verify your account data |
| api.auth.phone_not_true_or_account_deactive | تأكد من بيانات حسابك | verify your account data |
| api.auth.success_change_password | تم تغيير كلمة المرور بنجاح | password changed successfully |
| api.auth.signed_out_successfully | تم تسجيل الخروج بنجاح | signed out successfully |
| api.auth.code_true_update_your_phone_success | الكود صحيح تم تعديل رقم الهاتف بنجاح | correct code your phone updated successfully |
| api.auth.code_not_true | الكود غير صحيح | The code is incorrect |
| api.auth.verified_code_send_successfully | تم إرسال كود التفعيل بنجاح | verified code send successfully (last duplicate key wins) |
| api.auth.the_old_password_is_incorrect | كلمة المرور القديمة خطأ | the old password is incorrect |
| api.messages.something_went_wrong_please_try_again | لم يتم حفظ البيانات رجاء المحاولة مره أخرى | The data was not saved, please try again |
| api.messages.edited_successfully | تم التعديل بنجاح | " Updated Successfully" (leading space) |
| api.messages.added_successfully | تم الاضافه بنجاح | added successfully |
| api.messages.deleted_successfully | تم الحذف بنجاح | deleted successfully |
| api.messages.send_successfully | تم الإرسال بنجاح | Send successfully |
| api.messages.phone_used_before | رقم الهاتف مستخدم من قبل | Phone number used before |
| api.messages.EGP (currency) | ر.س | SAR |
| api.messages.most_orders | الأكثر طلبا | Most Orders |
| api.messages.charge_wallet_successfully | تم الشحن بنجاح | Charge wallet successfully |
| api.messages.wait_withdrawal | إنتظر تأكيد عملية السحب | Wait for the withdrawal confirmation |
| api.messages.no_balance_withdrawal | لا يوجد رصيد كافي للسحب | There is not enough balance to withdraw |
| api.messages.you_have_another_withdrawals_request_still_pending | " لديك طلب سحب آخر قيد الإنتظار ,برجاء إنتظار رد المسئول عليه" | You have another pending withdrawal request, please wait for admin response |
| api.messages.cant_send_return_request_more_than_one_time | لا يمكنك إرسال طلب إسترجاع أكثر من مرة␠ | cant send return request twice |
| api.messages.you_skipped_the_allowed_days_for_return | لقد تخطيت المدة المسموح بها لإرجاع هذا الطلب | you skipped the allowed days for return |
| api.messages.you_dont_have_permission_to_this_order | عفواً لا يوجد لديك صلاحية على هذا الطلب | you dont have permission to this order |
| api.messages.the_store_is_not_available_now | عفواً المحل غير متاح حالياً | store not available now |
| api.messages.please_try_new_password | من فضلك قم بإضافة كلمة مرور جديدة | please try new password |
| api.messages.min_charge_value | أقل قيمة للشحن هي 1 | Minimum charge value is 1 |
| api.messages.max_charge_value | أقصى قيمة للشحن هي :max | Maximun charge value is :max |
| api.messages.product_not_available | *(missing → en)* | Product not available |
| api.messages.not_modified_try_again | *(missing → literal key)* | *(missing → literal key)* |
| api.carts.cart_is_empty | السلة فارغة | cart is empty |
| api.carts.needed_quantity_does_not_available | الكمية المطلوبة غير متاحة␠ | Needed quantity not available |
| api.carts.check_the_quantity_of_the_products | تأكد من توافر كميات المنتجات | check the quantity of the products |
| api.orders.paid_successfully / the_order_has_been_prepaid / there_is_not_enough_balance / confirm_the_payment_method | تم الدفع بنجاح / تم دفع الطلب مسبقاً / لا يوجد رصيد كافي / تأكد من حاله الدفع | Paid successfully / The order has been paid / There is not enough balance / confirm the payment |
| api.orders.not_paid / paid | لم يتم الدفع / تم الدفع | not paid / paid |
| api.orders.status.* | pending طلب جديد · canceled طلب ملغي او مرفوض · preparing طلب مقبول · exit_from_the_store طلب خرج من المتجر · in_the_way طلب في الطريق · delivered طلب تم تسليمه · finished طلب منتهي · provider_reject طلب تم رفضه من المحل · client_cancel طلب ألغي من قبل العميل · provider_cancel طلب ألغي من قبل المحل · returned طلب مرتجع · accepted مقبول · rejected مرفوض | new order · canceled or rejected order · accepted order · order exit from the store · in the way · delivered order · finished order · rejected order by shop · canceled order by client · canceled order by shop · returned order · accepted · rejected |
| api.orders.status.desc.* | pending لقد تلقينا طلبك · preparing تم قبول الطلب · exit_from_the_store طلب خرج من المتجر · in_the_way "الطلب في الطريق " · delivered تم تسليم الطلب · finished تم إنهاء الطلب · provider_reject تم رفض الطلب من قبل المحل · client_cancel تم إلغاء الطلب من قبل العميل · provider_cancel تم إلغاء الطلب من قبل المحل | we have received your order · order accepted · order exit from the store · order in the way · order delivered · order finished · order rejected by shop · order canceled by client · order canceled by shop |
| api.coupons.not_active / coupon_is_expired / You_have_exceeded_number_of_times_you_used_coupon / expired_date | " بطاقة الخصم غير مفعلة " / بطاقة الخصم منتهية الصلاحية / لقد تجاوزت عدد مرات استخدامك للبطاقة / تأكد من تاريخ إنتهاء صلاحية البطاقة | The coupon is not active / coupon has expired / You have exceeded the number of times you used / Ensure coupon start or end date |
| api.sort.* | top_rate الأعلى تقييماً · price_low_to_high من الأقل للأعلى سعر · price_high_to_low من الأعلى للأقل سعر · new_arrival الأحدث · most_popular الشائع · recommended مقترح | "Top Rate " · Price Low to High · Price high to low · New arrival · Most popular · " Recommended" |
| dashboard.provider.order.client_cancel | تم إلغاء الطلب من قبل العميل | order canceled by client |
| dashboard.provider.order.messages.this_provider_not_available_now | هذا المتجر غير متاح الآن | sorry this provider not available now |
| dashboard.provider.order.notifications.title.{pending,client_cancel,return_order} | لديك طلب جديد :order_id · تم إلغاء طلبك رقم :order_id من قبل العميل · هناك طلب إسترجاع على الطلب :order_id | you have a new order :order_id · the order has been canceled :order_id from client · you have a new return order :order_id |
| dashboard.provider.order.notifications.body.{pending,client_cancel,return_order} | لديك طلب جديد :order_id من قبل العميل :client_name · تم إلغاء طلبك رقم :order_id من قبل العميل :client_name · هناك طلب إسترجاع على الطلب :order_id | you have anew order :order_id from :client_name · the order :order_id has been canceled by the client :client_name · you have a new return order :order_id |
| dashboard.wallet.pending | لديك طلب سحب جديد | you have anew withdrawal request |

Leading and trailing spaces inside lang values are part of the wire output and must be preserved.
