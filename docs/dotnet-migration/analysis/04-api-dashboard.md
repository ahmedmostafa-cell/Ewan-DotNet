# 04 — Admin Dashboard API (Vue Admin portal) — wire-contract analysis

> Scope: every HTTP endpoint the **Vue Admin** portal can call on the Laravel 8 backend: `routes/api/dashboard.php` (v1, prefix `/api/dashboard`) and `routes/api/v2/dashboard.php` (v2, prefix `/api/v2/dashboard`).
> Goal: let the .NET rewrite reproduce the contract byte-for-byte so `D:\Ewan-Vue-Admin` needs **zero** changes.
>
> **Evidence base**
> 1. Every line of the route files, controllers, form requests, resources (incl. nested cross-namespace resources), middleware, models, observers, helpers, services and translation files listed in the appendix was read.
> 2. `php artisan route:list --path=dashboard` was used to confirm the *registered* route table (192 API routes).
> 3. **Runtime probe**: ~220 requests were pushed through the real Laravel HTTP kernel (`Kernel::handle`) against the local MySQL copy, inside a DB transaction that was **always rolled back** (verified: table counts unchanged afterwards; no files written to `storage/app/public`). All JSON samples below marked *(probe)* are verbatim responses (only long arrays trimmed with `…`). Host in samples is `http://localhost`; in production it is the request host / `APP_URL`.
> 4. The Vue admin client (`D:\Ewan-Vue-Admin\Ewan-Vue-Admin\src\plugins\api.ts`, `axios.ts`) was inspected only to confirm request headers/encoding conventions.
>
> No project file was modified.

---

## 0. TL;DR for the .NET team

* 192 API routes (176 v1 + 16 v2). 3 of them (`withdrawals` store/update/destroy) are registered but crash with 500 because the controller methods do not exist.
* **No authorization at all** beyond "has a valid JWT". Any user type (client, provider, admin, superadmin) whose token validates can call every dashboard endpoint. The permission tables only drive the *sidebar/menu* returned to the SPA. (`AdminMiddleware` exists but is not attached to any route.)
* JWT (tymon/jwt-auth, HS256, **no `exp` claim** — tokens never expire, `ttl => null`), blacklist on logout. Shared `users` table and shared JWT secret with the mobile/provider apps.
* Five different success/error envelope shapes coexist (`message` vs `messages`, resource-wrapped vs hand-built). They must be reproduced per-endpoint; see §3.2.4.
* Laravel validation errors use the default `{"message":"The given data was invalid.","errors":{…}}` 422 envelope; translated (AR default) with **Arabic attribute names even under `en`**.
* `Accept-Language` is copied raw into the app locale; a multi-value header such as `en-US,en;q=0.9` → **HTTP 500**. Missing header → `ar`. Vue always sends exactly `ar` or `en` (header name `Accept-language`).
* Vue sends multipart `FormData` with `_method=PUT` for updates → the .NET side **must support form-field method override** (`_method`) on POST.
* Laravel's `$guarded` + column-existence check silently drops unknown attributes on create/update — many requests post fields that are simply ignored. The .NET mapper must ignore unknown fields rather than reject them.
* 405 and 429 come back as **HTTP 403** `{"status":"fail","message":"الصفحة غير موجودة","data":null}` (custom exception handler).

---

---

## 1. Endpoint summary table

Source of truth: `php artisan route:list --path=dashboard` (registered routes, sorted by version then URL). "Auth / permission": `auth:api` = any valid JWT, **no role/permission check exists on any route** (§3.3). All routes also pass through the `api` group (throttle 60/min + bindings) and `setLocale`.

| # | Ver | Method | Full URL | Route name | Auth / permission | Controller@method |
|---|---|---|---|---|---|---|
| 1 | v1 | GET | `/api/dashboard/about` | about.index | auth:api | `Dashboard\About\AboutController@index` |
| 2 | v1 | POST | `/api/dashboard/about` | about.store | auth:api | `Dashboard\About\AboutController@store` |
| 3 | v1 | DELETE | `/api/dashboard/about/{about}` | about.destroy | auth:api | `Dashboard\About\AboutController@destroy` |
| 4 | v1 | GET | `/api/dashboard/about/{about}` | about.show | auth:api | `Dashboard\About\AboutController@show` |
| 5 | v1 | PUT|PATCH | `/api/dashboard/about/{about}` | about.update | auth:api | `Dashboard\About\AboutController@update` |
| 6 | v1 | GET | `/api/dashboard/admin_side_bar` | — | auth:api | `Dashboard\Manager\ManagerController@sideBar` |
| 7 | v1 | GET | `/api/dashboard/all_reject_reason` | — | auth:api | `Dashboard\RejectReason\RejectReasonController@all_reason` |
| 8 | v1 | GET | `/api/dashboard/category` | category.index | auth:api | `Dashboard\Category\CategoryController@index` |
| 9 | v1 | POST | `/api/dashboard/category` | category.store | auth:api | `Dashboard\Category\CategoryController@store` |
| 10 | v1 | DELETE | `/api/dashboard/category/{category}` | category.destroy | auth:api | `Dashboard\Category\CategoryController@destroy` |
| 11 | v1 | GET | `/api/dashboard/category/{category}` | category.show | auth:api | `Dashboard\Category\CategoryController@show` |
| 12 | v1 | PUT|PATCH | `/api/dashboard/category/{category}` | category.update | auth:api | `Dashboard\Category\CategoryController@update` |
| 13 | v1 | GET | `/api/dashboard/category/{id}/get_root` | — | auth:api | `Dashboard\Category\CategoryController@getRoot` |
| 14 | v1 | GET | `/api/dashboard/category/{id}/products` | — | auth:api | `Dashboard\Product\ProductController@products` |
| 15 | v1 | GET | `/api/dashboard/category_tree` | — | auth:api | `Dashboard\Category\CategoryController@categoryTree` |
| 16 | v1 | POST | `/api/dashboard/change_password` | — | auth:api | `Dashboard\Profile\ProfileController@changePassword` |
| 17 | v1 | POST | `/api/dashboard/change_status/{Withdrawal_request_id}` | — | auth:api | `Dashboard\Wallet\WithdrawalController@changeStatus` |
| 18 | v1 | POST | `/api/dashboard/charge/{user_id}` | — | auth:api | `Dashboard\Wallet\WalletController@charge` |
| 19 | v1 | GET | `/api/dashboard/cities` | cities.index | auth:api | `Dashboard\City\CityController@index` |
| 20 | v1 | POST | `/api/dashboard/cities` | cities.store | auth:api | `Dashboard\City\CityController@store` |
| 21 | v1 | DELETE | `/api/dashboard/cities/{city}` | cities.destroy | auth:api | `Dashboard\City\CityController@destroy` |
| 22 | v1 | GET | `/api/dashboard/cities/{city}` | cities.show | auth:api | `Dashboard\City\CityController@show` |
| 23 | v1 | PUT|PATCH | `/api/dashboard/cities/{city}` | cities.update | auth:api | `Dashboard\City\CityController@update` |
| 24 | v1 | GET | `/api/dashboard/cities_without_pagination` | — | auth:api | `Dashboard\City\CityController@getCitiesWithoutPagination` |
| 25 | v1 | GET | `/api/dashboard/city/{city}/districts` | — | auth:api | `Dashboard\City\CityController@getDistricts` |
| 26 | v1 | GET | `/api/dashboard/client` | client.index | auth:api | `Dashboard\Client\ClientController@index` |
| 27 | v1 | POST | `/api/dashboard/client` | client.store | auth:api | `Dashboard\Client\ClientController@store` |
| 28 | v1 | DELETE | `/api/dashboard/client/{client}` | client.destroy | auth:api | `Dashboard\Client\ClientController@destroy` |
| 29 | v1 | GET | `/api/dashboard/client/{client}` | client.show | auth:api | `Dashboard\Client\ClientController@show` |
| 30 | v1 | PUT|PATCH | `/api/dashboard/client/{client}` | client.update | auth:api | `Dashboard\Client\ClientController@update` |
| 31 | v1 | GET | `/api/dashboard/client_orders/{id}` | — | auth:api | `Dashboard\Client\ClientController@ClientOrders` |
| 32 | v1 | GET | `/api/dashboard/clients_without_pagination` | — | auth:api | `Dashboard\Client\ClientController@getClientsWithoutPagination` |
| 33 | v1 | GET | `/api/dashboard/color` | color.index | auth:api | `Dashboard\Color\ColorController@index` |
| 34 | v1 | POST | `/api/dashboard/color` | color.store | auth:api | `Dashboard\Color\ColorController@store` |
| 35 | v1 | DELETE | `/api/dashboard/color/{color}` | color.destroy | auth:api | `Dashboard\Color\ColorController@destroy` |
| 36 | v1 | GET | `/api/dashboard/color/{color}` | color.show | auth:api | `Dashboard\Color\ColorController@show` |
| 37 | v1 | PUT|PATCH | `/api/dashboard/color/{color}` | color.update | auth:api | `Dashboard\Color\ColorController@update` |
| 38 | v1 | GET | `/api/dashboard/colors_without_pagination` | — | auth:api | `Dashboard\Color\ColorController@getColorsWithoutPagination` |
| 39 | v1 | GET | `/api/dashboard/countries` | countries.index | auth:api | `Dashboard\Country\CountryController@index` |
| 40 | v1 | POST | `/api/dashboard/countries` | countries.store | auth:api | `Dashboard\Country\CountryController@store` |
| 41 | v1 | DELETE | `/api/dashboard/countries/{country}` | countries.destroy | auth:api | `Dashboard\Country\CountryController@destroy` |
| 42 | v1 | GET | `/api/dashboard/countries/{country}` | countries.show | auth:api | `Dashboard\Country\CountryController@show` |
| 43 | v1 | PUT|PATCH | `/api/dashboard/countries/{country}` | countries.update | auth:api | `Dashboard\Country\CountryController@update` |
| 44 | v1 | GET | `/api/dashboard/countries_without_pagination` | — | auth:api | `Dashboard\Country\CountryController@getCountriesWithoutPagination` |
| 45 | v1 | GET | `/api/dashboard/country/{country}/cities` | — | auth:api | `Dashboard\Country\CountryController@getCities` |
| 46 | v1 | GET | `/api/dashboard/coupon` | coupon.index | auth:api | `Dashboard\Coupon\CouponController@index` |
| 47 | v1 | POST | `/api/dashboard/coupon` | coupon.store | auth:api | `Dashboard\Coupon\CouponController@store` |
| 48 | v1 | DELETE | `/api/dashboard/coupon/{coupon}` | coupon.destroy | auth:api | `Dashboard\Coupon\CouponController@destroy` |
| 49 | v1 | GET | `/api/dashboard/coupon/{coupon}` | coupon.show | auth:api | `Dashboard\Coupon\CouponController@show` |
| 50 | v1 | PUT|PATCH | `/api/dashboard/coupon/{coupon}` | coupon.update | auth:api | `Dashboard\Coupon\CouponController@update` |
| 51 | v1 | POST | `/api/dashboard/delete_provider_category` | — | auth:api | `Dashboard\Provider\ProviderController@delete_provider_category` |
| 52 | v1 | GET | `/api/dashboard/districts` | districts.index | auth:api | `Dashboard\District\DistrictController@index` |
| 53 | v1 | POST | `/api/dashboard/districts` | districts.store | auth:api | `Dashboard\District\DistrictController@store` |
| 54 | v1 | DELETE | `/api/dashboard/districts/{district}` | districts.destroy | auth:api | `Dashboard\District\DistrictController@destroy` |
| 55 | v1 | GET | `/api/dashboard/districts/{district}` | districts.show | auth:api | `Dashboard\District\DistrictController@show` |
| 56 | v1 | PUT|PATCH | `/api/dashboard/districts/{district}` | districts.update | auth:api | `Dashboard\District\DistrictController@update` |
| 57 | v1 | GET | `/api/dashboard/districts_without_pagination` | — | auth:api | `Dashboard\District\DistrictController@getDistrictsWithoutPagination` |
| 58 | v1 | GET | `/api/dashboard/feature` | feature.index | auth:api | `Dashboard\Feature\FeatureController@index` |
| 59 | v1 | POST | `/api/dashboard/feature` | feature.store | auth:api | `Dashboard\Feature\FeatureController@store` |
| 60 | v1 | DELETE | `/api/dashboard/feature/{feature}` | feature.destroy | auth:api | `Dashboard\Feature\FeatureController@destroy` |
| 61 | v1 | GET | `/api/dashboard/feature/{feature}` | feature.show | auth:api | `Dashboard\Feature\FeatureController@show` |
| 62 | v1 | PUT|PATCH | `/api/dashboard/feature/{feature}` | feature.update | auth:api | `Dashboard\Feature\FeatureController@update` |
| 63 | v1 | POST | `/api/dashboard/feature/{feature}/values` | — | auth:api | `Dashboard\Feature\FeatureController@addValueToFeature` |
| 64 | v1 | DELETE | `/api/dashboard/feature/{feature}/values/{value}` | — | auth:api | `Dashboard\Feature\FeatureController@deleteValue` |
| 65 | v1 | GET | `/api/dashboard/get_all_category` | — | auth:api | `Dashboard\Category\CategoryController@getAllCategory` |
| 66 | v1 | GET | `/api/dashboard/get_all_main_category` | — | auth:api | `Dashboard\Category\CategoryController@getAllMainCategory` |
| 67 | v1 | GET | `/api/dashboard/get_categories_features` | — | auth:api | `Dashboard\Category\CategoryController@getCategoriesFeatures` |
| 68 | v1 | GET | `/api/dashboard/get_my_control_permissions` | — | auth:api | `Dashboard\Manager\ManagerController@getMyControlPermissions` |
| 69 | v1 | GET | `/api/dashboard/get_my_permissions` | — | auth:api | `Dashboard\Manager\ManagerController@getMyPermissions` |
| 70 | v1 | POST | `/api/dashboard/login` | — | — (public) | `Dashboard\Auth\AuthController@login` |
| 71 | v1 | POST | `/api/dashboard/logout` | — | auth:api | `Dashboard\Auth\AuthController@logout` |
| 72 | v1 | GET | `/api/dashboard/managers` | managers.index | auth:api | `Dashboard\Manager\ManagerController@index` |
| 73 | v1 | POST | `/api/dashboard/managers` | managers.store | auth:api | `Dashboard\Manager\ManagerController@store` |
| 74 | v1 | DELETE | `/api/dashboard/managers/{manager}` | managers.destroy | auth:api | `Dashboard\Manager\ManagerController@destroy` |
| 75 | v1 | GET | `/api/dashboard/managers/{manager}` | managers.show | auth:api | `Dashboard\Manager\ManagerController@show` |
| 76 | v1 | PUT|PATCH | `/api/dashboard/managers/{manager}` | managers.update | auth:api | `Dashboard\Manager\ManagerController@update` |
| 77 | v1 | GET | `/api/dashboard/managers/{manager}/active` | — | auth:api | `Dashboard\Manager\ManagerController@active` |
| 78 | v1 | GET | `/api/dashboard/managers_without_pagination` | — | auth:api | `Dashboard\Manager\ManagerController@getManagersWithoutPagination` |
| 79 | v1 | GET | `/api/dashboard/notifications` | notifications.index | auth:api | `Dashboard\Notification\NotificationController@index` |
| 80 | v1 | POST | `/api/dashboard/notifications` | notifications.store | auth:api | `Dashboard\Notification\NotificationController@store` |
| 81 | v1 | DELETE | `/api/dashboard/notifications/{notification}` | notifications.destroy | auth:api | `Dashboard\Notification\NotificationController@destroy` |
| 82 | v1 | GET | `/api/dashboard/notifications/{notification}` | notifications.show | auth:api | `Dashboard\Notification\NotificationController@show` |
| 83 | v1 | GET | `/api/dashboard/orders` | orders.index | auth:api | `Dashboard\Order\OrderController@index` |
| 84 | v1 | DELETE | `/api/dashboard/orders/{order}` | orders.destroy | auth:api | `Dashboard\Order\OrderController@destroy` |
| 85 | v1 | GET | `/api/dashboard/orders/{order}` | orders.show | auth:api | `Dashboard\Order\OrderController@show` |
| 86 | v1 | GET | `/api/dashboard/permission` | permission.index | auth:api | `Dashboard\Permission\PermissionController@index` |
| 87 | v1 | POST | `/api/dashboard/permission` | permission.store | auth:api | `Dashboard\Permission\PermissionController@store` |
| 88 | v1 | DELETE | `/api/dashboard/permission/{permission}` | permission.destroy | auth:api | `Dashboard\Permission\PermissionController@destroy` |
| 89 | v1 | GET | `/api/dashboard/permission/{permission}` | permission.show | auth:api | `Dashboard\Permission\PermissionController@show` |
| 90 | v1 | PUT|PATCH | `/api/dashboard/permission/{permission}` | permission.update | auth:api | `Dashboard\Permission\PermissionController@update` |
| 91 | v1 | GET | `/api/dashboard/permission_category` | permission_category.index | auth:api | `Dashboard\Permission\PermissionCategoryController@index` |
| 92 | v1 | POST | `/api/dashboard/permission_category` | permission_category.store | auth:api | `Dashboard\Permission\PermissionCategoryController@store` |
| 93 | v1 | DELETE | `/api/dashboard/permission_category/{permission_category}` | permission_category.destroy | auth:api | `Dashboard\Permission\PermissionCategoryController@destroy` |
| 94 | v1 | GET | `/api/dashboard/permission_category/{permission_category}` | permission_category.show | auth:api | `Dashboard\Permission\PermissionCategoryController@show` |
| 95 | v1 | PUT|PATCH | `/api/dashboard/permission_category/{permission_category}` | permission_category.update | auth:api | `Dashboard\Permission\PermissionCategoryController@update` |
| 96 | v1 | GET | `/api/dashboard/permission_category_not_paginated` | — | auth:api | `Dashboard\Permission\PermissionCategoryController@indexNotPaginated` |
| 97 | v1 | GET | `/api/dashboard/permission_label` | permission_label.index | auth:api | `Dashboard\Permission\PermissionLabelController@index` |
| 98 | v1 | POST | `/api/dashboard/permission_label` | permission_label.store | auth:api | `Dashboard\Permission\PermissionLabelController@store` |
| 99 | v1 | DELETE | `/api/dashboard/permission_label/{permission_label}` | permission_label.destroy | auth:api | `Dashboard\Permission\PermissionLabelController@destroy` |
| 100 | v1 | GET | `/api/dashboard/permission_label/{permission_label}` | permission_label.show | auth:api | `Dashboard\Permission\PermissionLabelController@show` |
| 101 | v1 | PUT|PATCH | `/api/dashboard/permission_label/{permission_label}` | permission_label.update | auth:api | `Dashboard\Permission\PermissionLabelController@update` |
| 102 | v1 | GET | `/api/dashboard/permission_label_not_paginated` | — | auth:api | `Dashboard\Permission\PermissionLabelController@indexNotPaginated` |
| 103 | v1 | GET | `/api/dashboard/permission_not_paginated` | — | auth:api | `Dashboard\Permission\PermissionController@indexNotPaginated` |
| 104 | v1 | GET | `/api/dashboard/privacy` | privacy.index | auth:api | `Dashboard\Privacy\PrivacyController@index` |
| 105 | v1 | POST | `/api/dashboard/privacy` | privacy.store | auth:api | `Dashboard\Privacy\PrivacyController@store` |
| 106 | v1 | DELETE | `/api/dashboard/privacy/{privacy}` | privacy.destroy | auth:api | `Dashboard\Privacy\PrivacyController@destroy` |
| 107 | v1 | GET | `/api/dashboard/privacy/{privacy}` | privacy.show | auth:api | `Dashboard\Privacy\PrivacyController@show` |
| 108 | v1 | PUT|PATCH | `/api/dashboard/privacy/{privacy}` | privacy.update | auth:api | `Dashboard\Privacy\PrivacyController@update` |
| 109 | v1 | GET | `/api/dashboard/products` | products.index | auth:api | `Dashboard\Product\ProductController@index` |
| 110 | v1 | POST | `/api/dashboard/products` | products.store | auth:api | `Dashboard\Product\ProductController@store` |
| 111 | v1 | DELETE | `/api/dashboard/products/images/{image}` | — | auth:api | `Dashboard\Product\ProductController@deleteProductDetailsImage` |
| 112 | v1 | DELETE | `/api/dashboard/products/{product}` | products.destroy | auth:api | `Dashboard\Product\ProductController@destroy` |
| 113 | v1 | GET | `/api/dashboard/products/{product}` | products.show | auth:api | `Dashboard\Product\ProductController@show` |
| 114 | v1 | PUT|PATCH | `/api/dashboard/products/{product}` | products.update | auth:api | `Dashboard\Product\ProductController@update` |
| 115 | v1 | DELETE | `/api/dashboard/products/{product}/details/{detail}` | — | auth:api | `Dashboard\Product\ProductController@deleteProductDetail` |
| 116 | v1 | PATCH | `/api/dashboard/products/{product}/details/{detail}` | — | auth:api | `Dashboard\Product\ProductController@updateQuantity` |
| 117 | v1 | GET | `/api/dashboard/products_without_paginate` | — | auth:api | `Dashboard\Product\ProductController@productsWithoutPaginate` |
| 118 | v1 | GET | `/api/dashboard/profile` | — | auth:api | `Dashboard\Profile\ProfileController@show` |
| 119 | v1 | GET | `/api/dashboard/provider` | provider.index | auth:api | `Dashboard\Provider\ProviderController@index` |
| 120 | v1 | POST | `/api/dashboard/provider` | provider.store | auth:api | `Dashboard\Provider\ProviderController@store` |
| 121 | v1 | DELETE | `/api/dashboard/provider/{provider}` | provider.destroy | auth:api | `Dashboard\Provider\ProviderController@destroy` |
| 122 | v1 | GET | `/api/dashboard/provider/{provider}` | provider.show | auth:api | `Dashboard\Provider\ProviderController@show` |
| 123 | v1 | PUT|PATCH | `/api/dashboard/provider/{provider}` | provider.update | auth:api | `Dashboard\Provider\ProviderController@update` |
| 124 | v1 | GET | `/api/dashboard/provider_orders/{id}` | — | auth:api | `Dashboard\Provider\ProviderController@providerOrders` |
| 125 | v1 | GET | `/api/dashboard/provider_products/{id}` | — | auth:api | `Dashboard\Provider\ProviderController@products` |
| 126 | v1 | GET | `/api/dashboard/providers_without_pagination` | — | auth:api | `Dashboard\Provider\ProviderController@getProvidersWithoutPagination` |
| 127 | v1 | GET | `/api/dashboard/rate_titles` | rate_titles.index | auth:api | `Dashboard\RateTitle\RateTitleController@index` |
| 128 | v1 | POST | `/api/dashboard/rate_titles` | rate_titles.store | auth:api | `Dashboard\RateTitle\RateTitleController@store` |
| 129 | v1 | DELETE | `/api/dashboard/rate_titles/{rate_title}` | rate_titles.destroy | auth:api | `Dashboard\RateTitle\RateTitleController@destroy` |
| 130 | v1 | GET | `/api/dashboard/rate_titles/{rate_title}` | rate_titles.show | auth:api | `Dashboard\RateTitle\RateTitleController@show` |
| 131 | v1 | PUT|PATCH | `/api/dashboard/rate_titles/{rate_title}` | rate_titles.update | auth:api | `Dashboard\RateTitle\RateTitleController@update` |
| 132 | v1 | GET | `/api/dashboard/rates` | rates.index | auth:api | `Dashboard\Rate\RateController@index` |
| 133 | v1 | DELETE | `/api/dashboard/rates/{rate}` | rates.destroy | auth:api | `Dashboard\Rate\RateController@destroy` |
| 134 | v1 | GET | `/api/dashboard/rates/{rate}` | rates.show | auth:api | `Dashboard\Rate\RateController@show` |
| 135 | v1 | GET | `/api/dashboard/reject_reason` | reject_reason.index | auth:api | `Dashboard\RejectReason\RejectReasonController@index` |
| 136 | v1 | POST | `/api/dashboard/reject_reason` | reject_reason.store | auth:api | `Dashboard\RejectReason\RejectReasonController@store` |
| 137 | v1 | DELETE | `/api/dashboard/reject_reason/{reject_reason}` | reject_reason.destroy | auth:api | `Dashboard\RejectReason\RejectReasonController@destroy` |
| 138 | v1 | GET | `/api/dashboard/reject_reason/{reject_reason}` | reject_reason.show | auth:api | `Dashboard\RejectReason\RejectReasonController@show` |
| 139 | v1 | PUT|PATCH | `/api/dashboard/reject_reason/{reject_reason}` | reject_reason.update | auth:api | `Dashboard\RejectReason\RejectReasonController@update` |
| 140 | v1 | GET | `/api/dashboard/return_orders` | return_orders.index | auth:api | `Dashboard\Order\ReturnOrderController@index` |
| 141 | v1 | GET | `/api/dashboard/return_orders/{return_order}` | return_orders.show | auth:api | `Dashboard\Order\ReturnOrderController@show` |
| 142 | v1 | GET | `/api/dashboard/role` | role.index | auth:api | `Dashboard\Role\RoleController@index` |
| 143 | v1 | POST | `/api/dashboard/role` | role.store | auth:api | `Dashboard\Role\RoleController@store` |
| 144 | v1 | DELETE | `/api/dashboard/role/{role}` | role.destroy | auth:api | `Dashboard\Role\RoleController@destroy` |
| 145 | v1 | GET | `/api/dashboard/role/{role}` | role.show | auth:api | `Dashboard\Role\RoleController@show` |
| 146 | v1 | PUT|PATCH | `/api/dashboard/role/{role}` | role.update | auth:api | `Dashboard\Role\RoleController@update` |
| 147 | v1 | GET | `/api/dashboard/role_not_paginated` | — | auth:api | `Dashboard\Role\RoleController@indexNotPaginated` |
| 148 | v1 | GET | `/api/dashboard/settings` | settings.index | auth:api | `Dashboard\Setting\SettingController@index` |
| 149 | v1 | POST | `/api/dashboard/settings` | settings.store | auth:api | `Dashboard\Setting\SettingController@store` |
| 150 | v1 | GET | `/api/dashboard/size` | size.index | auth:api | `Dashboard\Size\SizeController@index` |
| 151 | v1 | POST | `/api/dashboard/size` | size.store | auth:api | `Dashboard\Size\SizeController@store` |
| 152 | v1 | DELETE | `/api/dashboard/size/{size}` | size.destroy | auth:api | `Dashboard\Size\SizeController@destroy` |
| 153 | v1 | GET | `/api/dashboard/size/{size}` | size.show | auth:api | `Dashboard\Size\SizeController@show` |
| 154 | v1 | PUT|PATCH | `/api/dashboard/size/{size}` | size.update | auth:api | `Dashboard\Size\SizeController@update` |
| 155 | v1 | GET | `/api/dashboard/sizes_without_pagination` | — | auth:api | `Dashboard\Size\SizeController@getSizesWithoutPagination` |
| 156 | v1 | GET | `/api/dashboard/slider` | slider.index | auth:api | `Dashboard\Slider\SliderController@index` |
| 157 | v1 | POST | `/api/dashboard/slider` | slider.store | auth:api | `Dashboard\Slider\SliderController@store` |
| 158 | v1 | DELETE | `/api/dashboard/slider/{slider}` | slider.destroy | auth:api | `Dashboard\Slider\SliderController@destroy` |
| 159 | v1 | GET | `/api/dashboard/slider/{slider}` | slider.show | auth:api | `Dashboard\Slider\SliderController@show` |
| 160 | v1 | PUT|PATCH | `/api/dashboard/slider/{slider}` | slider.update | auth:api | `Dashboard\Slider\SliderController@update` |
| 161 | v1 | GET | `/api/dashboard/statistics` | — | auth:api | `Dashboard\Home\HomeController@index` |
| 162 | v1 | GET | `/api/dashboard/terms` | terms.index | auth:api | `Dashboard\Term\TermController@index` |
| 163 | v1 | POST | `/api/dashboard/terms` | terms.store | auth:api | `Dashboard\Term\TermController@store` |
| 164 | v1 | DELETE | `/api/dashboard/terms/{term}` | terms.destroy | auth:api | `Dashboard\Term\TermController@destroy` |
| 165 | v1 | GET | `/api/dashboard/terms/{term}` | terms.show | auth:api | `Dashboard\Term\TermController@show` |
| 166 | v1 | PUT|PATCH | `/api/dashboard/terms/{term}` | terms.update | auth:api | `Dashboard\Term\TermController@update` |
| 167 | v1 | GET | `/api/dashboard/transactions/{user_id}` | — | auth:api | `Dashboard\Wallet\WalletController@transactions` |
| 168 | v1 | GET | `/api/dashboard/unread-notification-count` | — | auth:api | `Dashboard\Notification\NotificationController@unreadNotificationCount` |
| 169 | v1 | POST | `/api/dashboard/update_profile` | — | auth:api | `Dashboard\Profile\ProfileController@update` |
| 170 | v1 | GET | `/api/dashboard/users` | — | auth:api | `Dashboard\User\UserController@index` |
| 171 | v1 | GET | `/api/dashboard/withdrawals` | withdrawals.index | auth:api | `Dashboard\Wallet\WithdrawalController@index` |
| 172 | v1 | POST | `/api/dashboard/withdrawals` | withdrawals.store | auth:api | `Dashboard\Wallet\WithdrawalController@store` **(method missing → 500)** |
| 173 | v1 | DELETE | `/api/dashboard/withdrawals/{withdrawal}` | withdrawals.destroy | auth:api | `Dashboard\Wallet\WithdrawalController@destroy` **(method missing → 500)** |
| 174 | v1 | GET | `/api/dashboard/withdrawals/{withdrawal}` | withdrawals.show | auth:api | `Dashboard\Wallet\WithdrawalController@show` |
| 175 | v1 | PUT|PATCH | `/api/dashboard/withdrawals/{withdrawal}` | withdrawals.update | auth:api | `Dashboard\Wallet\WithdrawalController@update` **(method missing → 500)** |
| 176 | v1 | POST | `/api/dashboard/{notification}/read_notification` | — | auth:api | `Dashboard\Notification\NotificationController@readNotification` |
| 177 | v2 | GET | `/api/v2/dashboard/category/{id}/products` | — | auth:api | `V2\Dashboard\Product\ProductController@products` |
| 178 | v2 | GET | `/api/v2/dashboard/products` | products.index | auth:api | `V2\Dashboard\Product\ProductController@index` |
| 179 | v2 | POST | `/api/v2/dashboard/products` | products.store | auth:api | `V2\Dashboard\Product\ProductController@store` |
| 180 | v2 | DELETE | `/api/v2/dashboard/products/images/{image}` | — | auth:api | `V2\Dashboard\Product\ProductController@deleteProductDetailsImage` |
| 181 | v2 | DELETE | `/api/v2/dashboard/products/{product}` | products.destroy | auth:api | `V2\Dashboard\Product\ProductController@destroy` |
| 182 | v2 | GET | `/api/v2/dashboard/products/{product}` | products.show | auth:api | `V2\Dashboard\Product\ProductController@show` |
| 183 | v2 | PUT|PATCH | `/api/v2/dashboard/products/{product}` | products.update | auth:api | `V2\Dashboard\Product\ProductController@update` |
| 184 | v2 | DELETE | `/api/v2/dashboard/products/{product}/details/{detail}` | — | auth:api | `V2\Dashboard\Product\ProductController@deleteProductDetail` |
| 185 | v2 | PATCH | `/api/v2/dashboard/products/{product}/details/{detail}` | — | auth:api | `V2\Dashboard\Product\ProductController@updateQuantity` |
| 186 | v2 | GET | `/api/v2/dashboard/products_without_paginate` | — | auth:api | `V2\Dashboard\Product\ProductController@productsWithoutPaginate` |
| 187 | v2 | POST | `/api/v2/dashboard/slider` | — | auth:api | `V2\Dashboard\Slider\SliderController@store` |
| 188 | v2 | PUT | `/api/v2/dashboard/slider/{id}` | — | auth:api | `V2\Dashboard\Slider\SliderController@update` |
| 189 | v2 | GET | `/api/v2/dashboard/verification/products/{id}` | — | auth:api | `V2\Dashboard\Product\ProductVerificationController@show` |
| 190 | v2 | POST | `/api/v2/dashboard/verification/products/{id}/reject` | — | auth:api | `V2\Dashboard\Product\ProductVerificationController@reject` |
| 191 | v2 | POST | `/api/v2/dashboard/verification/products/{id}/verify` | — | auth:api | `V2\Dashboard\Product\ProductVerificationController@verify` |
| 192 | v2 | GET | `/api/v2/dashboard/verification/stats` | — | auth:api | `V2\Dashboard\Product\ProductVerificationController@stats` |

Total: 192


---

## 2. Per-endpoint specification

### 2.0 Resource shape catalogue (referenced by the endpoints)

Notation: `int`, `float`, `bool`, `str`, `?` = nullable, `url` = absolute URL string, `ymd` = `"Y-m-d"`. "cur" = value of the translation for the *current request locale* (null if that translation row is missing). Key order is significant only for byte-equality; keep it as listed.

> **Crash rule for "full" translatable resources** (`CountryResource`, `CityResource`, `DistrictResource`, `CategoryResource`, `ColorResource`, `SizeResource`, `FeatureResource`, `FeatureValueResource`, `AboutResource`, `PrivacyResource`, `TermResource`, `SliderResource`, `RateTitleResource`, `RejectReasonResource`, `ProductResource`, `Client/Help/*CategoryResource`): they call `$this->translate('ar')->x` and `$this->translate('en')->x` without null-safe operator → if **either** locale's translation row is missing the response is **500**. Permission/Role resources use `?->` and return `null` instead.

**R-SimpleCountry** (`Dashboard/Country/SimpleCountryResource`)
`{ "id":int, "name":str?(cur), "nationality":str?(cur), "currency":str?(cur), "slug":str?(cur), "continent":str?, "phone_code":str?, "phone_number_limit":int?, "short_name":str?, "image":url, "created_at":ymd }` — `image` = first AppMedia → `public_storage_url('images/country/<file>')`, else `asset('dashboardAssets/images/cover/cover_sm.png')`.

**R-Country** (`CountryResource`) — `{ "id","continent","phone_code","phone_number_limit","short_name","image","area","created_at", "ar":{"name","slug","currency","nationality"}, "en":{…} }`. `area` = `[]` or list of `{"lat":float,"lng":float}`; stored as MySQL POLYGON, the closing point (= first point) is returned as an extra last element *(probe: 4 points sent → 5 returned)*.

**R-SimpleCity** — `{ "id":int, "name":str?(cur), "short_name":str?, "slug":null, "postal_code":str?, "is_shapping":bool, "shipping_price":float, "created_at":ymd }` — key **`is_shapping`** (typo) = `cities.is_shipping`. `slug` is **always null** (City's translatable attributes are only `name`; `$this->slug` reads a non-existent column).

**R-City** — `{ "id", "area", "country":R-SimpleCountry?, "is_shapping", "short_name", "postal_code", "shipping_price":float, "created_at", "ar":{"name","slug"}, "en":{"name","slug"} }` (here `slug` comes from the translation row and is real).

**R-SimpleDistrict** — `{ "id", "city":R-SimpleCity?, "name":str?(cur), "slug":null (always), "short_name", "postal_code", "created_at" }`.
**R-District** — `{ "id", "area", "city":R-SimpleCity?, "short_name", "postal_code", "created_at", "ar":{"name","slug"}, "en":{…} }`.

**R-SimpleCategory** (recursive) — `{ "id":int, "is_active":bool, "provider_add_product":bool, "have_size":bool, "have_color":bool, "parent":R-SimpleCategory?, "ordering":int?, "label":str?(cur name), "slug":str?(cur), "desc":str?(cur), "tag":null (always — not a translated attribute on the model), "image":url, "count_of_children":int, "count_of_products":int }`. `image` default `asset('dashboardAssets/images/banner/banner-2.jpg')`; `count_of_products` = non-deleted products linked to **this** category id in `category_products`.

**R-Category** (`CategoryResource`) — `{ "id","is_active","provider_add_product","have_size","have_color","parent":R-SimpleCategory?,"ordering","image","count_of_children","count_of_products", "ar":{"label","desc","slug","tag"}, "en":{…} }`; here `count_of_products` counts products in all *leaf descendants* (`lastLevel()`), or this category if it has no children; `tag` is the real translation column.

**R-CategoryTree** — `{ "id","have_size","have_color","label","slug","children":[R-CategoryTree] }` — `children` key **omitted** when the node has no children.

**R-SimpleColor** — `{ "id":int, "name":str (cur; `""` if missing), "hex":str?, "image":str (`""` when no media, else url `images/colors/…`), "ordering":int (null→0) }`.
**R-Color** — `{ "id","hex","image","ordering", "ar":{"name"}, "en":{"name"} }`.

**R-SimpleSize** — `{ "id", "name":str?(cur), "tag":str?(cur), "desc":str?(cur), "categories":[R-SimpleCategory], "ordering":int }`.
**R-Size** — `{ "id", "categories":[R-SimpleCategory], "ordering", "ar":{"name","tag","desc"}, "en":{…} }`.

**R-FeatureValue** — `{ "id", "value":str?(cur), "ar":{"value"}, "en":{"value"} }`.
**R-SimpleFeature** — `{ "id", "name":str?(cur), "is_active":bool, "ordering":int, "categories":[R-SimpleCategory] }`.
**R-Feature** — `{ "id","name","is_active","ordering","categories","values":[R-FeatureValue], "ar":{"name"}, "en":{"name"} }`.

**R-SimpleUser** (`Dashboard/Client/SimpleClientResource` ≡ `Dashboard/Provider/SimpleProviderResource`, identical keys) — `{ "id":int, "full_name":str, "email":str?, "phone_code":str?, "phone":str?, "avatar":url, "number_of_orders":int, "user_type":str, "is_active":bool, "country":R-SimpleCountry? }`. `avatar` = AppMedia(option `avatar`) → `images/user/<file>` else `asset('dashboardAssets/images/backgrounds/avatar.jpg')`. `number_of_orders` = count of orders as client when `user_type=='client'`, otherwise count as provider. `country` = `profile.country` (null when no profile or no country).
**R-Client** (`ClientResource`) — `{ "id","full_name","email","phone_code","phone","avatar","is_active","country","lat":float?,"lng":float?,"location_description":str? }` (lat/lng/location from `profiles`).

**R-Admin** (`Dashboard/Admin/AdminResource`) — `{ "id":int, "full_name":str, "avatar":url, "phone_code":str (null→`""`), "phone":str (null→`""`), "email":str?, "user_type":str, "gender":str?, "is_active":bool, "is_ban":bool, "ban_reason":str?, "role":R-Role?, "token":str (only when a token was attached), "created_at":ymd? }`.
**R-AuthAdmin** (`Dashboard/Auth/AdminResource`) — `{ "id", "full_name", "email":str?, "phone_code":str?, "phone":str?, "avatar", "user_type", "token" (when attached) }` — note `phone_code` is `null` here but `""` in R-Admin.

**R-StoreData** (`Dashboard/Provider/StoreDataResource`, wraps `providers` row) — `{ "id":int (providers.id), "store_name":str?, "image":url (AppMedia `images/providers/…` else avatar.jpg asset), "email":str?, "phone_code":str?, "phone":str?, "country":R-SimpleCountry?, "city":R-SimpleCity?, "district":R-SimpleDistrict?, "location_instruction":str?, "lat":float?, "lng":float?, "location_description":str?, "categories":[…], "is_open":bool }`. `categories` is computed from `provider_categories WHERE user_id = <authenticated admin id>` (bug) → normally `[]`; shape if non-empty: `Client/Help/ProviderCategoryResource` `{id,name,image,sub_categories:[…],name_ar,name_en}`.
**R-Provider** (`ProviderResource`) — `{ "id","full_name","email","phone_code","phone","avatar","is_active","country", "store_data":R-StoreData?, "products":[R-ProviderProductItem], "categories":[{"id","name","image","name_ar","name_en"}] }`. `categories` = categories whose id is in `category_provider.category_id WHERE provider_id = X`, where **X = `?provider_id` query param if present, else the authenticated admin's id** (so the Vue admin calls `provider/{id}?provider_id={id}` — confirmed in Vue source and probe).

**R-ProviderProductItem** (`Provider/Product/SimpleProductResource` applied to `Product` models) — `{ "id", "name":str?(cur), "code":str?, "media":[{"id","image":url}], "product_details":[{"id","price":float?,"offer_price":int (cast!),"currency":"ر.س"|"SAR","quantity":float,"color":{"id","name","hex","image"}?,"size":{"id","name","tag"}?,"limit_num":int?,"media":[{"id","image"}]}] }` (*probe*: `"price":100,"offer_price":80,"currency":"ر.س","quantity":8`).

**R-ProductMedia** — `{ "id":int, "image": public_storage_url("images/products/{product_id}/{media}") }`; **R-ProductDetailMedia** — `{ "id", "image": …/{product_id}/{product_details_id}/{media} }`.

**R-FeatureRef** (`Dashboard/Product/FeatureResource`, input is the `{feature_id,value_id}` JSON element) — `{ "feature":{"id","name"}?, "value":{"id","value"}?, "values":[R-FeatureValue of that feature] }`.

**R-ProductDetail** (`Dashboard/Product/ProductDetailResource`) — `{ "id", "color":R-SimpleColor?, "size":R-SimpleSize?, "features":[R-FeatureRef]? (null when column null), "provider":null (always — `product_details` has no provider_id), "quantity":int, "limit_num":int (null→0), "rate_avg":0 (always — no such column), "media":[R-ProductDetailMedia] (only `option='product_detail'`; `[]` if none) }`.

**R-SimpleProduct** (`Dashboard/Product/SimpleProductResource`) — `{ "id","name"(cur),"desc"(cur),"code":str?,"provider":R-SimpleUser?,"size_guide":url?,"is_active":bool,"ordering":int,"media":[R-ProductMedia] (option `product`),"categories":[R-SimpleCategory],"product_details":[R-ProductDetail],"is_verified":bool,"verification_date":ymd?,"verification_status":str?,"verification_comment":str?,"has_pending_update":bool,"is_child":bool,"is_parent":bool,"parent":{"id","name","code","verification_status"} (key present only for child products),"pending_child_id":int?,"created_at":ymd }`.
**R-Product** (`ProductResource`) — `{ "id","code","size_guide","rate_avg":float (avg of provider_product_details.rate_avg, 0),"number_of_orders":int (order_items on its provider_product_details),"is_active","ordering","provider","categories","product_details","media","created_at","is_parent","is_child","verification_status","verification_date","verification_comment","has_pending_update","parent" (child only),"pending_child_id", "ar":{"name","desc"}, "en":{…} }`.

**R-DashOrder** (`Dashboard/Order/OrderResource`) — `{ "id":int, "match_order_code":str?, "is_payment":str, "is_payment_trans":str, "pay_type":str, "pay_type_trans":str, "status":str, "status_trans":str, "desc_status_trans":str, "icon":url?, "note":str?, "address":R-Address?, "client":R-SimpleUser?, "provider":R-SimpleUser?, "distance":float, "price_details":R-DashOrderPrice?, "items":[R-DashOrderItem], "user_cancel_reason":str?, "provider_reject_reason":str?, "order_status":[5 × R-StatusStep for pending, preparing, in_the_way, delivered, finished] }`.
* `icon`: pending→`/dashboardAssets/order_icons/pending.png`, preparing→`vuesax-linear-refresh-circle.png`, in_the_way→`shipping.png`, delivered→`vuesax-linear-bag-2.png`, finished→`completed.png`, client_cancel/provider_cancel/provider_reject→`cancel.png`, anything else → `null`.
* **R-StatusStep** `{ "key", "value":trans(api.orders.status.key), "desc":trans(api.orders.status.desc.key), "status":"in_progress"|"done"|"waiting", "icon":url }` — `in_progress` if key == order.status; else `done` if `strpos(order_status_times, key)` is truthy (the column is a JSON list string, e.g. `["pending","preparing"]`); else `waiting`.
* **R-DashOrderPrice** `{ "id","discount_value":float,"vat_percentage","vat_price","total_item_price_before_discount","total_item_price_after_discount" (= after if before > after, else 0),"app_percentage","app_price","shipping_price","total_price","currency":trans(api.messages.EGP) }` (all floats, null→0).
* **R-DashOrderItem** `{ "id","product_detail":R-ClientProductDetail?,"main_price":float,"quantity":float,"note":str?,"have_offer":bool,"price":float,"total_price":float }`.
* **R-ClientProductDetail** (`Client/Product/SimpleProductDetailResource`, on `provider_product_details`) `{ "id","quantity":float,"name":str?,"price":float,"is_offer":bool,"percentage":float,"price_after":float,"currency","color":{"id","name","hex","image"}?,"size":{"id","name","tag"}?,"media":[{"id","image"}] (first image of the product detail),"is_fav":bool (favourites of the *admin* → false),"rate":float }`.
* **R-Address** (`Client/Address/AddressResource`) `{ "id","name","full_name","phone_code","phone","country":{"id","name","nationality","phone_code","flag"},"city":{"id","name"},"lat":float?,"lng":float?,"location_description","desc","postal_code","is_default":bool }`.

**R-ClientOrder** (`Client/Order/OrderResource`, used by `client_orders`) — `{ "id","is_payment","is_payment_trans","pay_type","status","status_trans","desc_status_trans","icon","item_returned":bool,"note","address","distance","price_details":{"id","coupon_price","vat_percentage","vat_price","total_item_price_before_discount","total_item_price_after_discount","app_percentage","app_price","shipping_price","total_price","total_price_after_returned" (raw; 0 when null),"currency"},"items":[{…R-DashOrderItem keys…,"currency","is_rated":0|1,"rate":int|0}],"user_cancel_reason","provider_reject_reason","return_order_items":[R-ReturnOrderItem],"order_status":[9 steps: pending, preparing, exit_from_the_store, in_the_way, delivered, finished, client_cancel, provider_cancel, provider_reject] }` (no `pay_type_trans`, no `client`/`provider`). Side effect: writes `info('karim')` to the log for every order serialized.
**R-ProviderOrder** (`Provider/Order/OrderResource`, used by `provider_orders`, nested in return orders) — like R-ClientOrder but with `"pay_type_trans"` after `pay_type`, `"client":R-SimpleUser?` after `address`; `price_details.app_price/shipping_price/total_price` are `round(x,2)`; items have `currency` but no `is_rated`/`rate`.
**R-ReturnOrderItem** `{ "id","item":<order item resource of the same namespace>?,"returned_quantity":int,"returned_price":float,"status":str,"status_trans":str,"reject_reason":str ("" when null) }`.

**R-ReturnOrder** (`Provider/Order/ReturnOrderResource`) — `{ "id","order":R-ProviderOrder?,"user":R-ClientSimpleUser?,"emoji":str,"text":str,"total_returned_price":float,"return_order_items":[R-ReturnOrderItem],"images":<{"1":{"id","image","url"},…} or []>,"created_at":ymd }`. `R-ClientSimpleUser` = `{ "id","full_name","email","phone_code","phone","avatar","country":{"id","name","nationality","phone_code","flag"}?,"token"(when),"is_allow_notification":bool }` — **500 if the user has no `profiles` row**.

**R-Rate** (`Dashboard/Rate/ProviderProductRateResource`) — `{ "id", "provider":{"id","user_id","full_name","phone_code","phone","avatar"}?, "user":R-ClientSimpleUser?, "order":{"id","status","status_trans","desc_status_trans","icon","total_price":round2,"currency","media":[{"id","image"}],"item_returned":raw,"created_at"}?, "provider_product":{"id","name","media","product_details":[Provider ProviderProductDetailResource]}?, "product_id":int?, "rate_title":{"id","title"}?, "rate":int, "review":str?, "emoji":str?, "images":<object keyed 1..n of {"id","image","url"} or []> }`. **500 when any item of the rated order belongs to a product without media** (`ProductMediaResource` on `null`) *(probe)*.

**R-SimpleCoupon** — `{ "id","image":url (default banner-2.jpg),"code":str?,"start_at":ymd?,"end_at":ymd?,"start_time":"H:i"?,"end_time":"H:i"?,"is_active":bool,"discount_type":str?,"discount_amount":float? (0 → null),"max_discount":int? (0/null → null),"max_used_num":int?,"max_used_for_user":int?,"addtion_options":str?,"applly_coupon_on":null (always — typo attribute),"created_at":ymd? }`.
**R-Coupon** — `{ "id","image","code":str,"start_at","end_at","start_time","end_time","is_active","discount_type":str,"discount_amount":float,"max_discount":int (null→0),"max_used_num":int,"max_used_for_user":int,"addtion_options":str (null→""),"apply_coupon_on":str,"apply_on_product":[] (always empty — code reads typo `applly_coupon_on`),"applly_on_category":[] (always),"created_at" }`.

**R-SimpleSlider** — `{ "id","ordering":int,"name"(cur),"desc"(cur),"slug"(cur),"is_active":bool,"image":url (media with option = current locale, else asset `dashboardAssets/global/images/cover/consult-cover2.jpg`),"category_id":R-SimpleCategory? (an object, despite the name),"type":str,"provider":R-SimpleUser?,"created_at":ymd? }`.
**R-Slider** — `{ "id","ordering","is_active","images":<{"ar":url,"en":url} or []>,"image","product_ids":[int]? (raw JSON),"products":[R-SimpleProduct],"category_id":R-SimpleCategory?,"type","provider","created_at","ar":{"name","desc"},"en":{…} }`.

**R-SimpleAbout** / **R-SimplePrivacy** — `{ "id","title"(cur),"desc"(cur),"slug"(cur),"ordering":int,"image":str (`""` when no image for current locale, else url),"created_at" }`. **R-SimpleTerm** — same but `"image"` is `null` (not `""`) when missing.
**R-About** — `{ "id","ordering","images":<{"ar":url,"en":url} or []>,"created_at","ar":{"title","desc","slug"},"en":{…} }` (no `image`). **R-Privacy** — `{ "id","ordering","images","image":str (""),"created_at",ar,en }`. **R-Term** — `{ "id","ordering","images","image":url? (null),"created_at",ar,en }`.

**R-RejectReason** — `{ "id","name":str (cur, ""),"type":str?,"category":R-SimpleCategory?,"desc":str?,"created_at", "ar":{"name":str,"desc":str?}, "en":{…} }`.
**R-RateTitle** — `{ "id","created_at", "ar":{"title"}, "en":{"title"} }`.
**R-Setting** — `{ "id":int, "key":str, "value":str }`.
**R-WalletTransaction** — `{ "id","balance_before":float,"balance_after":float,"amount":float,"type":str,"bank_data":str? (raw JSON text, e.g. "[]"),"order":null,"transaction_id":str?,"create_at":ymd }` — key **`create_at`** (typo).
**R-Withdrawal** — `{ "id","bank_name":str?,"branch":str?,"account_number":str?,"iban":str?,"city":str?,"status":str,"amount":float (column is varchar),"currency":str (null→""),"rejected_reason":str?,"client":R-SimpleUser?,"created_at":ymd? }`.
**R-Notification** — `{ "id":uuid,"created_time":diffForHumans,"created_at":"d/m/Y","read_at":ISO8601?,"is_readed":bool, …data keys }`. For data whose `title` and `body` are arrays: `title`/`body` are replaced by the current-locale string and `sender_data` is JSON-decoded into an object. Management notification data keys (in order): `sender_data` `{ "phone","full_name","phone_code","avatar","image","name" }` (appended accessors included; avatar/image are always the default avatar because `id` was not selected), `notify_type:"management"`, `title`, `body`. For other notification types the data keys are merged verbatim.

**Permission family**
* **R-Permission** (`Dashboard/Permission/PermissionResource`) — `{ "id","front_route_name","back_route_name","icon","is_control_permission":0|1 (raw int),"show_in_side_bar":0|1,"permission_category":str? (cur name), "ar":{"title"?}, "en":{"title"?} }`.
* **R-MenuPermission** (`Dashboard/Admin/PermissionResource`) — `{ "id","icon","title"(cur),"url" (= front_route_name),"back_route_name" }`.
* **R-Role** (`RoleResource`) — `{ "id","name"(cur),"permission":[R-Permission] }`. **R-TranslatedRole** — `{ "id","permission":[R-Permission],"ar":{"name"},"en":{"name"} }`.
* **R-PermissionLabel** — `{ "id","key","icon","created_at":ymd?,"ar":{"name"},"en":{"name"} }`.
* **R-PermissionCategory** — `{ "id","key","icon","permission_label":R-PermissionLabel?,"created_at","ar":{"name"},"en":{"name"} }`.
* **R-PermissionCategoryWithPermissions** — `{ "id","key","icon","permission_label":str? (label name cur),"created_at","permissions":[R-Permission],"ar","en" }`.
* **R-PermissionsByCategory** — `{ "id","key","icon","created_at","permissions":[R-Permission],"ar","en" }`.

### Conventions used below

* Envelope/error codes (`S-R`, `S-C`, `S-P`, `S-J`, `E-V`, `E-B`, `E-401`, `E-404M`, `E-404R`, `E-403H`, `E-422C`, `E-500`) are defined in §3.2.2 and §3.2.4; resource shapes `R-*` in §2.0.
* **Auth** — unless stated "public", every endpoint is `auth:api`: valid, non-blacklisted JWT of **any** user type; no permission check (see §3.3).
* "Standard destroy" = `findOrFail($id)` → `delete()` → `200 {"status":"success","data":null,"messages":"<deleted_successfully>"}`; if `delete()` returns false → `422 {"status":"fail","data":null,"messages":"<something_went_wrong…>"}`; missing → E-404M. Unless noted, deletes are **hard** deletes (only `Product`, `ProductDetail`, `ProductMedia`, `Role` use SoftDeletes; `users` has a `deleted_at` column but `User` does not use SoftDeletes → hard delete, FK cascades per DB).
* "Validation" = E-V envelope (422). Rule lists are verbatim from the FormRequest; `$status` = `required` on create, `nullable` on update **only if the route parameter name matches** (called out where it does not).
* Messages: `success_add`, `success_update`, `deleted_successfully`, `something_went_wrong…` refer to `dashboard.messages.*` (§3.4).

---

### 2.1 Auth

#### `POST /api/dashboard/login` — admin login (public)
* Middleware: `api` (throttle) + `setLocale`; **no auth**.
* Request (`LoginRequest`): `email` — `required`, `Rule::exists('users')->where(user_type IN ('superadmin','admin'))` (column `email`); `password` — `required`. JSON or form.
* Logic: `auth('api')->attempt(['email','password'])` (bcrypt check). If fails → 403. If `!is_active` → logout + 403 with user data. If `is_ban` → logout + 403. Else attach token.
* Success 200 *(probe)*:
```json
{"status":"success","data":{"id":1,"full_name":"admin","email":"admin@info.com","phone_code":null,"phone":"123456781","avatar":"http://localhost/dashboardAssets/images/backgrounds/avatar.jpg","user_type":"superadmin","token":"eyJ0eXAiOiJKV1QiLCJhbGciOiJIUzI1NiJ9…"},"messages":"تم تسجيل الدخول بنجاح"}
```
  (`data` = R-AuthAdmin; envelope key is **`messages`**.)
* Errors:
  * unknown / non-admin email → E-V `{"message":"The given data was invalid.","errors":{"email":["القيمة المحددة  البريد الإلكتروني غير موجودة."]}}` (en: `"The selected email is invalid."`) *(probe)*.
  * wrong password → **403** `{"status":"fail","data":null,"messages":"تأكد من بياناتك "}` *(probe)*.
  * inactive → 403 `{"status":"fail","data":<R-AuthAdmin without token>,"messages":"الحساب  غير مفعل "}`; banned → 403 same with `"الحساب محظور "`.
* Side effects: none besides JWT issue (no `last_login_at` update).

#### `POST /api/dashboard/logout`
* Logic: `auth('api')->logout()` → blacklists token jti.
* 200 `{"status":"success","data":null,"messages":"تم تسجيل الخروج"}` *(probe)*. Then the same token → E-401.

---

### 2.2 Profile (current admin)

#### `GET /api/dashboard/profile`
* Returns the authenticated user as **R-Admin** (no token): 200 S-R `message:""` *(probe)*:
```json
{"data":{"id":1,"full_name":"admin","avatar":"http://localhost/dashboardAssets/images/backgrounds/avatar.jpg","phone_code":"","phone":"123456781","email":"admin@info.com","user_type":"superadmin","gender":"male","is_active":true,"is_ban":false,"ban_reason":null,"role":null,"created_at":"2026-06-26"},"status":"success","message":""}
```

#### `POST /api/dashboard/update_profile`
* Request (`ProfileRequest`, multipart or JSON): `avatar` nullable|image|mimes:jpg,jpeg,png; `full_name` required|string|between:2,255; `password` nullable|min:6|confirmed (→ `password_confirmation`); `phone_code` nullable|string; `phone` required|numeric|PhoneNumberByCountry(phone_code, country_id)|`unique:users,phone,NULL,id,phone_code,<auth id>` (sic — where `phone_code = <admin id>`, effectively never collides); `email` required|`regex:/(.*)@[a-z]*\.com/i`|`unique:users,email,<auth id>`; `gender` required|in:male,female. Pre-processing: strip one leading `0` from `phone`.
* Logic: in a transaction `auth user->update(validated)` (`avatar` key dropped by guarded-column rule; `password` bcrypted if non-empty; `phone_code` stored). `UserObserver::saved`: if request has file `avatar` → deletes old avatar AppMedia+file, uploads to `images/user/`, creates AppMedia(option `avatar`).
* 200 S-R with R-Admin (no token) and `"message":"app/driver.auth.personal_info_added_successfully"` (raw key) *(probe)*.
* Exception → 422 `{"status":"fail","data":null,"message":"app/driver.auth.not_registered_try_again"}`.

#### `POST /api/dashboard/change_password`
* Request (`ChangePasswordRequest`): `password` required|`current_password:api`; `new_password` required|min:6|confirmed; `new_password_confirmation` required|same:new_password. Custom message `password.current_password` → `trans('dashboard.incorrect_password')` = literal `"dashboard.incorrect_password"` *(probe)*.
* Logic: `auth()->user()->update(['password' => new_password])` (bcrypt). Token stays valid.
* 200 `{"data":null,"message":"Profile data","status":"success"}` (key order data, message, status; `__('Profile data')` has no translation → literal).

---

### 2.3 Home statistics

#### `GET /api/dashboard/statistics`
* No input. 18 aggregate queries (`users`, `products`, `orders`, `order_prices`) built with `Model::toBase()->selectRaw(...)`. `toBase()` still applies global scopes, so soft-deleted **products** are excluded; `User`/`Order`/`OrderPrice` have no SoftDeletes trait, so rows with a non-null `deleted_at` column are still counted.
* Items in fixed order (title key → route):
  1 `clients` → `/users/show-all` (COUNT user_type=client) · 2 `active_clients` → `/users/show-all?status=active` · 3 `providers` → `/providers/show-all` · 4 `active_providers` → `/providers/show-all?status=active` · 5 `products` → `/products/show-all` (COUNT products is_active=1) · 6 `new_orders` → `/orders/show-all?status=pending` · 7 `accepted_orders` → `…?status=preparing` · 8 `in_the_way_orders` → `…?status=in_the_way` · 9 `delivered_orders` → `…?status=delivered` · 10 `finished_orders` → `…?status=finished` · 11 `client_cancel_orders` → `…?status=client_cancel` · 12 `provider_cancel_orders` → `…?status=provider_cancel` · 13 `provider_reject_orders` → `…?status=provider_reject` · 14 `returned_orders` → `/orders/show-all?status=returned_orders` (COUNT item_returned=1) · 15 `daily` · 16 `weekly` · 17 `monthly` · 18 `yearly` → `route: null`.
  * Earnings = `SUM(order_prices.app_price)` over order_prices whose order has `status='finished'` and: daily `orders.created_at = NOW()` (exact second equality — practically always null); weekly `created_at BETWEEN start/end of *previous* ISO week`; monthly previous calendar month; yearly `created_at >= now()-365 days`. Value is a JSON number or `null` when no rows.
* 200 *(probe)*: `{"data":[{"id":434,"title":"العملاء","count":1,"route":"/users/show-all","is_active":1}, … ,{"id":893,"title":"إيرادات سنوية","count":12.5,"route":null,"is_active":1}],"status":"success","message":""}` — `id` is `rand(0,999)` (random each call, may collide), `is_active` is int `1`, counts are ints.

---

### 2.4 Countries

#### `GET /api/dashboard/countries` — paginated (15)
* Query: `keyword` → `whereTranslationLike('name', %kw%) OR …('currency', %kw%) OR …('slug', %kw%)` (any locale); `page`. Order `created_at desc`.
* 200 S-P of R-SimpleCountry *(probe)*:
```json
{"data":[{"id":2,"name":"السعودية","nationality":"سعودي","currency":"ريال","slug":null,"continent":"asia","phone_code":"966","phone_number_limit":9,"short_name":null,"image":"http://localhost/dashboardAssets/images/cover/cover_sm.png","created_at":"2026-12-04"}],"links":{"first":"http://localhost/api/dashboard/countries?page=1","last":"http://localhost/api/dashboard/countries?page=1","prev":null,"next":null},"meta":{"current_page":1,"from":1,"last_page":1,"links":[{"url":null,"label":"&laquo; السابق","active":false},{"url":"http://localhost/api/dashboard/countries?page=1","label":"1","active":true},{"url":null,"label":"التالي &raquo;","active":false}],"path":"http://localhost/api/dashboard/countries","per_page":15,"to":1,"total":1},"status":"success","message":""}
```

#### `GET /api/dashboard/countries_without_pagination` — S-C of R-SimpleCountry, `latest()`.

#### `GET /api/dashboard/country/{country}/cities` — implicit binding (`Country` by id; missing → E-404M). S-C of R-SimpleCity (`$country->cities`, no ordering clause).

#### `POST /api/dashboard/countries`
* Request (`CountryRequest`): `phone_code` [required, numeric, digits_between:1,3, unique:countries (ignoring this country, `whereNull('deleted_at')`)]; `short_name` nullable|string; `phone_number_limit` nullable|numeric; `continent` required|in:africa,europe,asia,south_america,north_america,australia; **`image` required|file**; `area` nullable|array|min:4; `area.*` nullable|array; `area.*.lat`, `area.*.lng` nullable|numeric; per locale (`ar`,`en`): `name`, `nationality`, `currency` required|string|between:2,45; `slug` nullable|string|between:2,45.
* Logic: `Country::create(validated minus image)`; `area` mutator → POLYGON closed ring. `CountryObserver::saved`: if file `image` → replace AppMedia under `images/country/`.
* 201 S-R with R-Country, `message: success_add` (no try/catch → DB errors are 500).
* Validation sample *(probe, ar)*: `{"message":"The given data was invalid.","errors":{"phone_code":["كود الدولة  مطلوب."],"continent":["القارة مطلوب."],"image":[" الصورة مطلوب."],"ar.name":[" الاسم باللغة العربية مطلوب."],"ar.nationality":[" الجنسية باللغة العربية مطلوب."],"ar.currency":[" العملة باللغه العربية مطلوب."],"en.name":[" الاسم باللغة الآنجليزية مطلوب."],"en.nationality":[" الجنسية باللغة الآنجليزية مطلوب."],"en.currency":[" العملة باللغة الآنجليزية مطلوب."]}}`; en: `"The كود الدولة  field is required."`, `"The حقل الصوره field is required."`, `"The field الاسم باللغة العربية field is required."` …

#### `GET /api/dashboard/countries/{id}` — 200 S-R R-Country `message:""`; missing → E-404M *(probe)*.

#### `PUT|PATCH /api/dashboard/countries/{id}`
* `CountryRequest` with `$status = nullable` (route param `country` matches). Note: `rules()` does `Country::findOrFail($this->country)` first → missing id → E-404M before validation *(probe)*.
* Logic: if `phone_code` given and differs from `$country->phonecode` (**typo attribute → always null, so the condition is true whenever phone_code is sent**) → `UPDATE users SET phone_code=<new> WHERE phone_code=<old>` and same on `providers` (mass rewrite of all users/providers dialling codes). Then `update(validated minus image)`; observer handles `image`.
* 200 S-R R-Country, `message: success_update` *(probe)*.

#### `DELETE /api/dashboard/countries/{id}` — standard destroy; `CountryObserver::deleted` removes its image media/file. (Country model is not SoftDeletes in code although the table has `deleted_at` → hard delete.)

---

### 2.5 Cities

#### `GET /api/dashboard/cities` — **paginate(10)**; `keyword` → translation `name` OR `slug` LIKE; S-P of R-SimpleCity *(probe: `"per_page":10`)*.
#### `GET /api/dashboard/cities_without_pagination` — S-C of R-SimpleCity, `latest()`.
#### `GET /api/dashboard/city/{city}/districts` — binding `City`; S-C of R-SimpleDistrict.
#### `POST /api/dashboard/cities`
* `CityRequest`: `country_id` required|exists:countries,id; `short_name` nullable|string; `is_shipping` nullable|in:0,1; `shipping_price` [numeric, required_if(`setting('shipping_on') == 'city'` && is_shipping)] (note: **no `nullable`** → if present must be numeric); `postal_code` nullable|numeric|min:4; `area` nullable|array|min:4; `area.*` nullable|array; `area.*.lat/lng` nullable|numeric; per locale `name` required|string|between:2,45; `slug` nullable|string|between:2,45.
* Logic: `City::create(validated)` → returns `fresh()` → **HTTP 200** (not 201).
* 200 *(probe)*: `{"data":{"id":1,"area":[{"lat":1,"lng":1},{"lat":1,"lng":2},{"lat":2,"lng":2},{"lat":2,"lng":1},{"lat":1,"lng":1}],"country":{…R-SimpleCountry…},"is_shapping":true,"short_name":null,"postal_code":null,"shipping_price":15,"created_at":"2026-12-04","ar":{"name":"الرياض","slug":null},"en":{"name":"Riyadh","slug":null}},"status":"success","message":"تمت الإضافة بنجاح"}`
#### `GET /api/dashboard/cities/{id}` — S-R R-City; E-404M.
#### `PUT|PATCH /api/dashboard/cities/{id}` — same rules with `nullable`; `update(validated)`; 200 S-R R-City (not refreshed — DB defaults of untouched columns not reloaded), `success_update`.
#### `DELETE /api/dashboard/cities/{id}` — standard destroy (City has SoftDeletes import but no trait use → hard delete).

---

### 2.6 Districts

#### `GET /api/dashboard/districts` — paginate(**10**); `keyword` (name/slug translation LIKE), `city_id`; S-P of R-SimpleDistrict.
#### `GET /api/dashboard/districts_without_pagination` — S-C R-SimpleDistrict, `latest()`.
#### `POST /api/dashboard/districts`
* `DistrictRequest`: `city_id` required|exists:cities,id; `short_name` nullable|string; `postal_code` nullable|numeric|min:4; `area` nullable|array|min:4 (+ `area.*`, `.lat`, `.lng`); per locale `name` required|string|between:2,45; `slug` nullable|string|between:2,45.
* `District::create` → `fresh()` → **200** S-R R-District `success_add` *(probe)*.
#### `GET /api/dashboard/districts/{id}` — S-R R-District.
#### `PUT|PATCH /api/dashboard/districts/{id}` — **the request checks `$this->districts` but the route parameter is `{district}` → `$status` is always `required`**: an update must resend `city_id`, `ar.name`, `en.name` or gets E-V *(probe)*. 200 S-R R-District `success_update`.
#### `DELETE /api/dashboard/districts/{id}` — standard destroy.

---

### 2.7 Categories

#### `GET /api/dashboard/category` — paginate(15)
* Query: `category_id` absent/null → only roots (`doesntHave('parent')`); present → `parent_id = category_id`. `keyword` → `whereTranslationLike('name', %kw%)` **OR** `orWhereTranslationLike('desc', %kw%)` — not grouped, so the OR escapes the root/parent filter (any category whose desc matches is returned). `latest()`.
* 200 S-P of R-SimpleCategory with **`"message":null`** (not `""`) *(probe)*.
#### `GET /api/dashboard/get_all_main_category` — roots, `latest()`, S-C R-SimpleCategory, `"message":null`.
#### `GET /api/dashboard/get_all_category` — `Category::all()` (no order) S-C of **R-Category** (full, with ar/en), `"message":""`.
#### `GET /api/dashboard/category_tree` — roots with `is_active=1`, recursive R-CategoryTree (children not filtered by is_active), S-C *(probe)*: `{"data":[{"id":2,"have_size":true,"have_color":true,"label":"ملابس","slug":null,"children":[{"id":3,"have_size":false,"have_color":false,"label":"قمصان","slug":null}]}],"status":"success","message":""}`.
#### `GET /api/dashboard/category/{id}/get_root` — `root(Category::find($id))` = top-most ancestor (or itself if root). S-R R-SimpleCategory `message ""`. Missing id → **500** (no findOrFail) *(probe)*.
#### `GET /api/dashboard/get_categories_features`
* Query: `category_ids[]` (required in practice; absent → **500** `whereIn(null)`) *(probe)*.
* Logic: for each category collect features and sizes from itself **and all ancestors** (`getCategoryFeatures/getCategorySizes`). Bug: for the 2nd+ category the `merge()` result is discarded, so effectively **only the first category's** features/sizes (and its ancestors) are used. Sizes de-duplicated by id; colors = all colors (`Color::get()`, no order).
* 200 (hand-built, key order status/data/message) *(probe)*: `{"status":"success","data":{"colors":[R-SimpleColor…],"sizes":[R-SimpleSize…] (or []),"features":[R-Feature…]},"message":""}`. If the first category has no features → `"features":[]`.
#### `POST /api/dashboard/category`
* `CategoryRequest` (business checks run *before* validation, inside `rules()`):
  1. if route `category` and `parent_id` both set and equal → E-B `you_cant_do_that` (`تأكد من البيانات`) *(probe)*.
  2. if (`parent_id` != null OR (update AND existing category has parent)) AND (`have_color` != null OR `have_size` != null) → E-B `you_cant_add_color_or_size_with_sub_category` *(probe)* (note: sending `have_color=0` also triggers it).
  * Rules: `is_active`, `provider_add_product`, `have_color`, `have_size` nullable|in:0,1; `parent_id` nullable|exists:categories,id; `ordering` nullable|numeric; `image` nullable|image|mimes:jpg,jpeg,png; per locale `name` required|string|between:2,45, `slug` nullable|string|between:2,45, `desc` nullable|string|between:2,10000, `tag` nullable|string|between:2,225.
* Logic: `Category::create(validated + added_by_id=auth id)`; observer uploads `image` → `images/categories/`.
* **201** S-R R-Category `success_add`. Response reflects in-memory attributes: un-sent columns with DB defaults show as `false`/`null` (probe: `"is_active":false` on create although DB default is 1).
#### `GET /api/dashboard/category/{id}` — S-R R-Category `message ""`.
#### `PUT|PATCH /api/dashboard/category/{id}` — same request (nullable names); `update(validated)`; 200 S-R R-Category `success_update` (no refresh). Missing id → 500 inside `rules()` when `have_color/have_size` sent (`Category::find()->parent_id` on null), else E-404M.
#### `DELETE /api/dashboard/category/{id}` — standard destroy (children rows keep `parent_id` per DB FK); observer deletes image.
#### `GET /api/dashboard/category/{id}/products` → see §2.15 (ProductController@products).

---

### 2.8 Colors

#### `GET /api/dashboard/color` — paginate(15), `keyword` → translation name LIKE; S-P R-SimpleColor *(probe)*.
#### `GET /api/dashboard/colors_without_pagination` — S-C R-SimpleColor, `latest()`.
#### `POST /api/dashboard/color`
* `ColorRequest`: `hex` nullable|string|unique:colors,hex,{id}; `ordering` nullable|unique:colors,ordering,{id}; `image` (create: `required_without:hex`; update: nullable)|file; per locale `name` required|string|between:2,45|`unique:color_translations,name,{id},color_id`.
* `Color::create(validated + added_by_id)`; `ColorObserver` uploads `image` → `images/colors/`.
* **201** *(probe)*: `{"data":{"id":1,"hex":"#ff0000","image":"","ordering":0,"ar":{"name":"احمر"},"en":{"name":"Red"}},"status":"success","message":"تمت الإضافة بنجاح"}`.
#### `GET /api/dashboard/color/{id}` · `PUT|PATCH /api/dashboard/color/{id}` (200, `success_update`) · `DELETE /api/dashboard/color/{id}` (standard; observer deletes image) — R-Color.

---

### 2.9 Sizes

#### `GET /api/dashboard/size` — paginate(15); `category_id` → `whereHas(categorySizes.category_id = x)`; `keyword` → translation name LIKE. S-P R-SimpleSize.
#### `GET /api/dashboard/sizes_without_pagination` — S-C R-SimpleSize.
#### `POST /api/dashboard/size`
* `SizeRequest`: `category_ids` required|array|min:1; `category_ids.*` nullable|exists:categories,id|distinct; `ordering` nullable|unique:sizes,ordering,{id}; per locale `name` required|string|between:1,45; `desc` nullable|string|min:3|max:10000; `tag` required|string|between:1,45.
* Transaction: `Size::create(validated − category_ids + added_by_id)`, attach categories (`category_sizes`). **201** S-R R-Size `success_add`; exception → E-422C.
#### `GET /api/dashboard/size/{id}` · `PUT|PATCH …/size/{id}` (sync categories only if `category_ids` non-empty; 200; E-422C on exception; missing → E-404M) · `DELETE …/size/{id}` (standard).

---

### 2.10 Features

#### `GET /api/dashboard/feature` — paginate(15); `keyword` → `whereTranslationLike('name', kw)` **without `%` wildcards** (exact LIKE). S-P R-SimpleFeature.
#### `POST /api/dashboard/feature`
* `FeatureRequest`: `category_ids` required|array; `category_ids.*` nullable|exists:categories,id|distinct; `is_active` required|in:0,1; `ordering` nullable|unique:features,ordering,{id}; `values` required|array|min:1; per locale `name` required|string|between:2,45|`unique:feature_translations,name,{id},feature_id`; `values.*.{ar,en}.value` required|string.
* Transaction: create feature (+added_by_id), `values()->createMany($request->values)` (each `{ar:{value},en:{value}}`), attach categories. 200 hand-built: `{"status":"success","data":R-Feature,"message":"تمت الإضافة بنجاح"}` *(probe)*. Exception → E-422C (logged).
#### `POST /api/dashboard/feature/{feature}/values`
* No FormRequest. Body `values` = array of `{ar:{value},en:{value}}` (unvalidated). `Feature::findOrFail` (E-404M). Transaction createMany. 200 `{"status":"success","data":R-Feature,"message":"<success_add>"}` (values list not reloaded? — `values` relation is lazy-loaded after insert, so new values appear *(probe)*). Missing/invalid `values` → exception → E-422C.
#### `GET /api/dashboard/feature/{id}` — S-R R-Feature.
#### `PUT|PATCH /api/dashboard/feature/{id}`
* Same request (nullable). Transaction: update; for each `values[i]`: `updateOrCreate(['id' => value_id ?? null], value minus value_id)` (send `value_id` to edit existing values); sync categories if `category_ids` given. **`values` must be an array** (foreach on null → exception → E-422C). 200 `{"status":"success","data":R-Feature,"message":success_update}`.
#### `DELETE /api/dashboard/feature/{id}` — standard. `DELETE /api/dashboard/feature/{feature}/values/{value}` — `FeatureValue where feature_id=feature, findOrFail(value)` → standard destroy shape.

---

### 2.11 Users / Clients

#### `GET /api/dashboard/users` — all clients + providers (no pagination)
* `User::select(id, full_name, email, phone_code, phone, user_type, is_active)->whereIn(user_type, [client, provider])->latest()->get()` → S-C of R-SimpleUser *(probe)*.

#### `GET /api/dashboard/client` — paginate(15)
* `user_type='client'` **and must have a `profiles` row** (`whereHas('profile')`); query: `country_id` (profiles.country_id), `keyword` (grouped: full_name OR email OR phone LIKE), `start_date`+`end_date` (both required → `created_at BETWEEN 'start' AND 'end'` raw strings), `status=active|not_active` (is_active 1/0). `latest()`. S-P of R-SimpleUser.

#### `GET /api/dashboard/clients_without_pagination` — all clients (profile not required), `latest()`, S-C R-SimpleUser.

#### `GET /api/dashboard/client_orders/{id}` — paginate(15)
* `User::findOrFail($id)` (any user type; E-404M). Orders `WHERE user_id=id`; query: `pay_type`, `from_date` (+ optional `to_date`, default today; `whereDate` on orders.created_at), `status`, `user_id`, `provider_id`. `latest()`.
* 200 S-P of **R-ClientOrder** + extra key after `meta`: `"profit": <SUM(order_prices.app_price) over ALL orders of the user, unfiltered; 0 when none>`.

#### `POST /api/dashboard/client`
* `ClientRequest` (route param `client`): `full_name` required|string|between:3,250; `password` required|min:6|`regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/` (custom message `dashboard.user.password_regex`); `email` **required**|email|max:255|`regex:/^\S+@\S+\.\S+$/`|`unique:users,email,NULL,id,deleted_at,NULL`; `phone_code` nullable|string; `phone` [required, numeric, PhoneNumberByCountry(phone_code,country_id), `unique:users,phone,NULL,id,phone_code,<phone_code>`]; `avatar` nullable|image|mimes:jpg,jpeg,png; `country_id` required|exists:countries,id; `lat`,`lng` nullable|numeric; `location_description` nullable|string|between:3,250; `profile_date` nullable; `is_active` required|in:0,1. Pre-processing: `phone` → `filter_mobile_number` (Arabic digits → ASCII, strip leading 0); `profile_date` := `{lat,lng,location_description,country_id}` (null when absent).
* Logic (transaction): `User::create(validated − avatar,profile_date + user_type=client)` (non-columns dropped; password bcrypt; `register_complete_step` stays DB default 1; `phone_verified_at` null), `profile()->create(profile_date + added_by_id=admin)`, `wallet()->create()` (balance 0). `UserObserver::saved` uploads `avatar` file → AppMedia option `avatar` (`images/user/`).
* 200 (not 201 — `fresh()`) S-R **R-Client** `success_add` *(probe)*. Exception → E-422C.
* Validation sample *(probe)*: `{"message":"The given data was invalid.","errors":{"password":["يجب أن يكون طول النص  كلمة المرور على الأقل 6 حروفٍ/حرفاً."," يجب أن تحتوي كلمة المرور على 8 أحرف على الأقل، بما في ذلك حرف كبير وحرف صغير ورقم ورمز خاص."],"email":["يجب أن يكون  البريد الإلكتروني عنوان بريد إلكتروني صحيح البُنية.","صيغة  البريد الإلكتروني .غير صحيحة."],"phone":["The  الهاتف must be exactly 9 digits for Saudi Arabia."],"is_active":[" حالة التفعيل مطلوب."]}}`

#### `GET /api/dashboard/client/{id}` — `user_type='client'` findOrFail → S-R R-Client.

#### `PUT|PATCH /api/dashboard/client/{id}`
* Same request with `$status=nullable`; `email` nullable|email|regex|`unique:users,email,{id}`; `phone` nullable|numeric|PhoneNumberByCountry|`unique:users,phone,{id},id,phone_code,<phone_code>`. Password still has `min:6|regex` when present.
* Logic (transaction): `update(validated − avatar,profile_date)`; `profile()->updateOrCreate(['user_id'=>id], profile_date)` — **profile_date always contains all 4 keys, so lat/lng/location_description/country_id are overwritten with `null` when not re-sent** *(probe: country became null)*.
* 200 S-R R-Client (`fresh()`), `success_update`. Exception → E-422C.

#### `DELETE /api/dashboard/client/{id}` — client-scoped findOrFail; hard delete (DB cascades: profiles, wallets, provider_categories, category_provider; orders.user_id → NULL). Avatar file is **not** removed (observer method named `delete`, not `deleted`). Standard destroy response *(probe)*.

---

### 2.12 Providers

#### `GET /api/dashboard/provider` — paginate(15)
* `user_type='provider'` **with a `providers` row**; filters: `country_id`, `city_id` (on `providers`), `keyword` (grouped name/email/phone), `start_date`+`end_date`, `status=active|not_active`. `latest()`. S-P R-SimpleUser.

#### `GET /api/dashboard/providers_without_pagination` — all providers `latest()` S-C R-SimpleUser.

#### `GET /api/dashboard/provider/{id}[?provider_id={id}]`
* `user_type='provider'` findOrFail → S-R **R-Provider**. The Vue admin passes `?provider_id=` (otherwise `categories` is computed for the logged-in admin and is `[]`) *(probe both variants)*.

#### `GET /api/dashboard/provider_products/{id}` — paginate(15)
* `User where user_type=provider and id` firstOrFail (E-404M). Products linked through `provider_products` (`belongsToMany(Product)`), `latest()`.
* `keyword` is **broken**: `whereTranslationLike('name','like','%kw%')` passes `'like'` as the value and `'%kw%'` as the *locale* → any keyword returns an empty page.
* S-P of R-ProviderProductItem *(probe)*.

#### `GET /api/dashboard/provider_orders/{id}` — paginate(15)
* `User::findOrFail($id)`; orders `WHERE provider_id=id` + filters (`pay_type`, `from_date`/`to_date`, `status`, `user_id`, `provider_id`). S-P of **R-ProviderOrder** + `"profit"` (SUM app_price of all the provider's orders).

#### `POST /api/dashboard/provider`
* `ProviderRequest` (route param `provider`). Pre-processing: `phone` via `filter_mobile_number`; **`phone_code` is overwritten** with the `phone_code` of `country_id`'s country (null if none); `profile_date := {country_id}`; **`provider_phone_code` overwritten** with the phone_code of `provider_country_id`'s country (or, on update, the existing provider's phone_code).
* `$phone_limit` = `countries.phone_number_limit` of the country whose phone_code = the *raw request* `phone_code` (before overwrite), default 9 when absent — **500 if that country does not exist** *(probe)*.
* Rules (create): `full_name` required|string|between:3,250; `password` required|min:6|regex(strong); `email` required|email|max:255|regex|unique:users,email,NULL,id,deleted_at,NULL; `phone_code` nullable|string; `phone` required|numeric|digits:<limit>|unique:users,phone,NULL,id,phone_code,<phone_code>; `avatar` nullable|image|mimes:jpg,jpeg,png; `country_id` required|exists:countries,id; `profile_date` nullable; `is_active` required|in:0,1; `store_name` required|string|between:3,250; `image` nullable|image|mimes:jpg,jpeg,png; `category_ids` required|array; `category_ids.*` required|exists:categories,id; `provider_country_id` required|exists:countries,id; `city_id` required|exists:cities,id; `district_id` required|exists:districts,id; `location_instruction` required|string|min:2|max:225; `lat`,`lng` required|numeric; `location_description` required|string|min:2|max:225; `is_open` required|in:0,1; `provider_email` required|email|max:255|regex|unique:providers,email,NULL,id,deleted_at,NULL; `provider_phone_code` nullable|string; `provider_phone` required|numeric|digits:<limit>|unique:providers,phone,NULL,id,phone_code,<provider_phone_code>. Update variants: emails/phones nullable with ignore ids; all `$status` fields nullable; `category_ids` still **required**.
* Logic (transaction):
  1. `User::create(validated − avatar,profile_date,category_id,provider_data + user_type=provider, register_complete_step=2)`.
  2. `profile()->create({country_id} + added_by_id)`; `wallet()->create()`.
  3. `provider()->create({store_name, country_id:=provider_country_id, city_id, district_id, location_instruction, lat, lng, location_description, is_open, email:=provider_email, phone_code:=provider_phone_code, phone:=**request.phone** (the user phone — `provider_phone` is validated but never stored)} + added_by_id)`; `ProviderObserver` uploads file `image` → `images/providers/`.
  4. `categories()->sync(category_ids)` → table `category_provider(category_id, provider_id=users.id)`.
  5. For each category id with a parent: `providerCategory()->updateOrCreate(['category_id'=>parent_id], …)` → `provider_categories(user_id, category_id=parent, provider_id=providers.id)`.
  6. `UserObserver` uploads `avatar`.
* 200 S-R R-Provider (`fresh()`), `success_add` *(probe)*.
* **Exception path calls `dd($e)` → HTML var-dump, HTTP 500, transaction left uncommitted** (unreachable by JSON clients in a sane way; .NET: return 500 or E-422C — decision needed).

#### `PUT|PATCH /api/dashboard/provider/{id}` (Vue: `POST` + `_method=PUT`)
* Logic (transaction): user update; `profile()->updateOrCreate(['user_id'], {country_id} + added_by_id)` (**country wiped to null if `country_id` not re-sent** — *probe*); provider row `updateOrCreate(['user_id'], …)` keeping old values for null inputs (`phone` again taken from `request.phone`); categories sync + parent provider_categories as on create. 200 S-R R-Provider `success_update`. Exception → E-422C.

#### `DELETE /api/dashboard/provider/{id}` — provider-scoped findOrFail; hard delete (cascades providers, provider_categories, category_provider, wallets, profiles; orders.provider_id → NULL). Standard destroy.

#### `POST /api/dashboard/delete_provider_category`
* Body `user_id`, `category_id` (no validation).
* Logic: `$user->providerCategory` (hasOne → that user's *first* `provider_categories` row) then `->where('category_id', X)->first()` — calling `where` on a model instance starts a **new unscoped query on `provider_categories`**, so it deletes the first row with that `category_id` **belonging to any provider**. Missing user or user without any provider_category → **500**.
* 200 `{"status":"success","data":null,"messages":"<deleted_successfully>"}`; no row → 422 `{"status":"fail","data":null,"messages":"<something_went_wrong…>"}`.

---

### 2.13 Managers (admins) and the menu/permission endpoints

#### `GET /api/dashboard/managers` — paginate(**25**)
* `user_type='admin'`; `keyword` → `where full_name LIKE OR phone LIKE OR email LIKE` **ungrouped** (so non-admin users matching phone/email leak into the list); `active` → `where is_active = active` only when truthy (`active=0` is ignored). `latest()`. S-P of R-Admin (no token).

#### `GET /api/dashboard/managers_without_pagination` — S-C R-Admin.
#### `GET /api/dashboard/managers/{id}` — `user_type='admin'` findOrFail → S-R R-Admin.

#### `POST /api/dashboard/managers`
* `ManagerRequest`: `avatar` nullable|image|mimes:jpg,jpeg,png; `full_name` required|string|between:2,255; `password` required (nullable on update)|min:6|confirmed; `phone_code` nullable|string|exists:countries,phone_code; `phone` required|numeric|digits:<limit of the phone_code's country, default 9>|`unique:users,phone,NULL,id,phone_code,<route manager id>` (sic); `email` required|email|unique:users,email,<manager id>; `is_active` required|in:0,1; `gender` required|in:male,female; `role_id` required|exists:roles,id; `lat`,`lng` nullable|numeric; `location` nullable|string|between:3,250; `profile_date` nullable. Pre: `phone` strip leading 0; `profile_date := {lat,lng,location}`.
* Logic (transaction): `User::create(validated + {is_active:true,is_ban:false,user_type:'admin'})` — validated keys win over the defaults (PHP `+`), so `is_active` is the posted value; `profile()->create(profile_date)` (`location` dropped — no column); `JWTAuth::fromUser()` mints a token for the new admin and it is **returned in the response**.
* 200 S-R R-Admin **with `token`**, `"message":"app/driver.auth.personal_info_added_successfully"` *(probe)*. Exception → 422 `{"status":"fail","data":null,"message":"app/driver.auth.not_registered_try_again"}`.

#### `PUT|PATCH /api/dashboard/managers/{id}`
* Same request (`password` nullable). `User::findOrFail` **inside try** → missing id gives 422 `app/driver.auth.not_registered_try_again` (not 404). If `user_type != 'admin'` (includes superadmin) → 422 `{"status":"fail","data":null,"message":"dashboard.messages.this_user_not_store"}`. Update user + `profile()->updateOrCreate`; mints a new token; 200 S-R R-Admin with token, raw-key message *(probe)*.

#### `GET /api/dashboard/managers/{id}/active?is_active=0|1&deactivate_reason=…` (state change on a GET)
* `ActiveManagerRequest`: `is_active` required|boolean; `deactivate_reason` required when `is_active == false` (loose compare, also when absent)|string.
* Logic in `try/catch(Throwable)`: admin findOrFail; `update(validated)` (`deactivate_reason` dropped — no column; so only `is_active` changes).
* 200 S-R R-Admin `message:""`. Missing admin → **200** `{"status":"fail","data":null,"message":"No query results for model [App\\Models\\User] 999999"}` *(probe)*.

#### `DELETE /api/dashboard/managers/{id}` — admin findOrFail → hard delete → 200 `{"status":"success","data":null,"messages":"dashboard/api.delete.city"}`; fail → 422 `"messages":"dashboard/api.delete.fail"`.

#### `GET /api/dashboard/admin_side_bar` — **raw JSON array, no envelope**
* Logic: role permissions → their category ids → labels of those categories (DB order) → for each label the categories (in that label and containing ≥1 role permission) → `Sidebare` = category + role permissions in it with `show_in_side_bar=1`.
* 200 *(probe, sub-admin)*: `[{"label":"الإدارة","icon":"mdi","categories":[{"id":1,"title":"المنتجات","key":"products","icon":null,"permissions":[{"id":2,"icon":"i","title":null,"url":"/x","back_route_name":"x"}]}]}]`; user without role (superadmin) → `[]`.

#### `GET /api/dashboard/get_my_permissions` — role permissions → S-C of R-MenuPermission; no role → 422 `{"status":"fail","data":null,"message":""}` *(probe)*.
#### `GET /api/dashboard/get_my_control_permissions` — same, filtered `is_control_permission = 1` (`data` may be `[]`).

---

### 2.14 Roles and permissions CRUD

> Envelope note: in these controllers `additional(['message'=>'','status'=>'success'])` is written in **message-then-status** order for: role index, role_not_paginated, permission_label index/not_paginated, permission_category index/not_paginated, permission_not_paginated → `{…,"message":"","status":"success"}`. Shows and permission index use status-then-message.

#### Permission labels
* `GET /permission_label` — paginate(25) S-P R-PermissionLabel. `GET /permission_label_not_paginated` — S-C. `GET /permission_label/{id}` — S-R (E-404M).
* `POST /permission_label` — `PermissionLabelRequest`: `icon` nullable|string; `key` nullable|string; `ar.name`,`en.name` required|string|between:3,250 → create → 200 `{"status":"success","data":null,"message":"dashboard/admin.PermissionLabel.created"}`.
* `PUT|PATCH /permission_label/{id}` → `…PermissionLabel.updated`; `DELETE /permission_label/{id}` → `…PermissionLabel.destroy` (no fail branch; FK behaviour of child categories per DB).

#### Permission categories
* `GET /permission_category` — paginate(25) S-P R-PermissionCategory; `GET /permission_category_not_paginated` — S-C **R-PermissionCategoryWithPermissions**; `GET /permission_category/{id}` — S-R R-PermissionCategory.
* `POST|PUT /permission_category[/{id}]` — `PermissionCategoryRequest`: `icon` nullable|string; `key` nullable|string; `permission_label_id` required|exists:permission_labels,id; `ar.name`,`en.name` required|string|between:3,250 → messages `dashboard/admin.PermissionCategory.created|updated`; delete → `…destroy`.

#### Permissions
* `GET /permission` — `PermissionCategory::has('permissions')->paginate()` (15) → S-P of **R-PermissionsByCategory** (status, message order).
* `GET /permission_not_paginated` — all permissions `latest()` S-C R-Permission.
* `GET /permission/{permission}` — implicit binding → S-R R-Permission.
* `POST /permission` — bulk create. `PermissionRequest`: `permission_category_id` required|exists:permission_categories,id; `back_route_names` required|array; `back_route_names.*` string; `front_route_names` required|array; `front_route_names.*` string; `titles` required|array; `icons` required|array; `show_in_side_bar` required|array. For `i` in `front_route_names`: create `{front_route_name, back_route_name:=back_route_names[i], icon:=icons[i], is_control_permission:=is_control_permissions[i] (NOT validated — missing → 500), ar:=titles[i].ar, en:=titles[i].en, permission_category_id, show_in_side_bar:=show_in_side_bar[i]}`. `titles[i]` must be `{"ar":{"title":"…"},"en":{"title":"…"}}`; a flat string is silently ignored (permission created without translations) *(probe)*. Any index missing → 500. 200 `{"status":"success","data":null,"message":"dashboard/admin.Permission.created"}`.
* `PUT|PATCH /permission/{permission}` — `SinglePermissionRequest`: `back_route_name` required|string; `front_route_name` required|string; `icon` nullable; `show_in_side_bar` required|in:0,1; `is_control_permission` required|in:0,1; `ar.title`,`en.title` required|string|between:3,250 → 200 `…Permission.updated`.
* `DELETE /permission/{permission}` → 200 `{"status":"success","data":null,"message":"dashboard/admin.Permission.delete"}` (if `delete()` returned false the controller returns nothing → 200 with empty body).

#### Roles
* `GET /role` — paginate(25) S-P R-Role; `GET /role_not_paginated` — S-C R-Role; `GET /role/{id}` — S-R **R-TranslatedRole**.
* `POST /role` — `RoleRequest`: `permission_ids` required|array; `permission_ids.*` exists:permissions,id; `ar.name`,`en.name` required|string|between:3,250 → create + attach (`permission_role` with timestamps) → 200 `{"status":"success","data":null,"message":"dashboard/admin.role.created"}`.
* `PUT|PATCH /role/{id}` → update + **sync** permissions → `…role.updated`.
* `DELETE /role/{id}` → **always** 422 `{"status":"success","data":null,"message":"dashboard/admin.role.has_users"}` (`if ($role->users)` is an always-truthy collection) — roles can never be deleted via the API *(probe, also for a role with no users)*.

---

### 2.15 Products (v1 `/api/dashboard/…` and v2 `/api/v2/dashboard/…`)

Both versions share resources (R-SimpleProduct / R-Product). Differences are listed per endpoint.

#### `GET …/products` (v1 & v2) — paginate(**16**)
* Query params: `keyword` (v1: translation name OR desc LIKE; v2: additionally `OR code = keyword`; the ORs are ungrouped and leak past the other filters), `provider_id`, `code` (exact), `verification_status`, `needs_verification` (`1` or `'true'` → `verification_status='pending'` OR (`parent_id IS NULL` AND EXISTS child with `verification_status='pending'`)), `category_id` (active category only; filters by its **leaf descendants** — for a leaf category the leaf set is empty → `whereIn([])` → **empty result**; inactive/unknown category → filter ignored), `sort` (column, default `id`), `order` (default `desc`; anything other than asc/desc → 500; unknown column → 500).
* 200 S-P of R-SimpleProduct *(probe)*. Includes soft-deleted? No (SoftDeletes scope). Includes child (pending update) products — they are separate rows with `parent_id`.

#### `GET …/products_without_paginate` (v1 & v2) — `name` (translation LIKE), `code` (exact) → all → S-C R-SimpleProduct.

#### `GET …/category/{id}/products` (v1 & v2) — products in the leaf descendants of category `{id}` (empty for a leaf category, see above); unknown id → **500** *(probe)*. `latest()` → S-C R-SimpleProduct.

#### `GET …/products/{id}` (v1 & v2) — S-R R-Product; soft-deleted → E-404M *(probe)*.

#### `POST /api/dashboard/products` (v1)
* `ProductRequest` (v1). Business checks executed inside `rules()` **before** field validation, in this order (each → E-B 422 `{"status":"fail","data":null,"message":…}`):
  1. for each `product_details[*].features[*]`: `FeatureValue where feature_id=… find(value_id)` missing → `error.value_id_not_true`;
  2. a detail has `media` **and** request has `products_image` → `error.add_picture_details_or_product`;
  3. on create, a detail without `media` while `products_image` absent → `error.image_required`;
  4. for each detail × each `category_ids`: root category `have_color` false and detail has `color_id` → `error.you_cant_add_color_in_this_category`; same for size → `…size…`;
  5. all `category_ids` must share the same root → `error.root_not_true`.
  (`product_details` present without `category_ids` → **500** foreach on null *(probe)*; unknown category id → `Category::findOrFail` → E-404M.)
* Rules: `is_active` nullable|in:0,1; `size_guide` nullable|image|mimes:jpg,jpeg,png; `ordering` nullable|numeric; `code` nullable|string|min:3|max:1000|unique:products,code,{id}; `category_ids` required|array|min:1; `category_ids.*` nullable|exists:categories,id; `product_details` nullable|array; `product_details.*.product_detail_id` nullable|`exists:product_details,id,product_id,{id}`; `product_details.*.color_id` nullable|exists:colors,id; `.size_id` nullable|exists:sizes,id; **`.limit_num` nullable|exists:sizes,id** (bug — must be an existing size id); `provider_id` required (no exists check); `.features` nullable|array|min:1; `.features.*.feature_id` nullable|exists:features,id; `.features.*.value_id` nullable|exists:feature_values,id; `.media` nullable|array; `.media.*.image_id` nullable|exists:product_media,id; `.media.*.image` nullable|file; `products_image.*` nullable|array; `products_image.*.image_id` nullable|exists:product_media,id; `products_image.*.image` nullable|file; per locale `name` required|string|between:2,255, `desc` nullable|string|between:2,500.
* Logic (transaction): `Product::create(validated − product_details)` (non-columns like `category_ids`, `products_image`, `size_guide` dropped; `verification_status` = DB default **`pending`**); attach categories; per detail: `color_data` = Color JSON (incl. translations), `size_data` = Size JSON, create `product_details` row from the **raw** detail array (minus media/features) + `features` JSON; upload each `media[*].image` to `images/products/{pid}/{did}/` (ProductMedia option `product_detail`); upload `products_image[*].image` to `images/products/{pid}/` (option `product`). `ProductObserver::saved` uploads `size_guide` file (option `size_guide`). **No `provider_products`/`provider_product_details` rows are created in v1.**
* 200 `{"status":"success","data":R-Product,"message":"<success_add>"}` (in-memory model → `is_active:false`, `verification_status:null` when not sent) *(probe)*. Exception → E-422C.

#### `POST /api/v2/dashboard/products` (v2)
* `V2\…\ProductRequest`: same as v1 except `code` unique ignores the product, its children, its parent and the parent's children (incl. trashed); `.limit_num`, `.quantity`, `.price`, `.offer_price` nullable|numeric|gt:0.
* Logic (transaction): as v1 plus `verification_status='verified'`; `ProviderProduct::create({product_id, provider_id:=request.provider_id, is_active:true})`; per detail also `ProviderProductDetail::create({quantity ?? 0, limit_num, price ?? 0, price_after:=offer_price, is_offer:=offer?1:0, percentage:=(price−offer)/price*100 or null, provider_id, product_id, product_detail_id, provider_product_id})`.
* 200 `{"status":"success","data":R-Product,"message":success_add}` *(probe)*.

#### `PUT|PATCH /api/dashboard/products/{id}` (v1)
* Same request (nullable). Transaction: update; sync categories when sent; per detail `ProductDetail::updateOrCreate(['id'=>product_detail_id], raw detail − media + {product_id, color_data, size_data, features})`; media: with `image_id` → delete old file and replace `media` filename; without → new ProductMedia **without `option`** (so it will not appear in `R-ProductDetail.media`, which filters `option='product_detail'`); products_image similar (new ones get option `product`).
* 200 `{"status":"success","data":R-Product(refreshed),"message":success_update}`; exception → E-422C.

#### `PUT|PATCH /api/v2/dashboard/products/{id}` (v2)
* If the product is a **child** (`parent_id` set) → *child path*: apply the same updates to the child, upsert `ProviderProduct`/`ProviderProductDetail`, set child `verified`, then `ProductVerificationService::applyChildChangesToParent()` (copies child columns, translations, first detail, first provider detail, categories, media rows to the parent, then **soft-deletes the child**) → 200 `{"status":"success","data":R-Product(parent),"message":success_update}`.
* Else if verified **and** has children → 422 `{"status":"fail","data":null,"messages":"<cannot_edit_verified_product_with_children>"}` *(probe)*.
* Else: as v1 plus `ProviderProduct::firstOrCreate(product_id, provider_id)` and `ProviderProductDetail::updateOrCreate` per detail (values fall back to existing ProductDetail values; `percentage` recomputed). 200 R-Product.

#### `DELETE …/products/images/{image}` (v1 & v2) — `ProductMedia` findOrFail; soft delete + file delete (`images/products/{pid}/{file}` for option `product`, else `…/{pid}/{detailId}/{file}`) → standard destroy shape.
#### `DELETE …/products/{product}/details/{detail}` (v1 & v2) — product findOrFail, detail scoped to product; soft-deletes its media (+files) and the detail → standard destroy shape.
#### `PATCH …/products/{product}/details/{detail}` (v1 & v2) — `UpdateQuantityRequest`: `quantity` required|numeric|min:1 → **increments** `product_details.quantity` by `quantity` (does not set it; does not touch provider_product_details) → 200 `{"status":"success","data":null,"message":"dashboard.update.success"}` (raw key) *(probe)*.
#### `DELETE …/products/{id}` (v1 & v2) — transaction: soft-delete all media rows, delete directory `images/products/{id}`, soft-delete product (`ProductObserver::deleted` then tries to clean media). Standard destroy shape. v1 catch block references undefined class `\B` → any exception becomes 500.

---

### 2.16 Product verification (v2 only)

#### `GET /api/v2/dashboard/verification/stats`
* 200 `{"status":"success","data":{"total_pending":int,"new_products_pending":int,"updates_pending":int,"total_verified_today":int,"total_rejected_today":int},"message":""}` — pending = `verification_status='pending'` (parents vs `parent_id IS NOT NULL`); "today" = `whereDate(verification_date, today())` in app timezone `Asia/Riyadh` *(probe)*.

#### `GET /api/v2/dashboard/verification/products/{id}`
* `Product::with(provider, parent.productDetails, parent.categories, parent.media, children.productDetails, children.categories, children.translations, categories, productDetails, media, translations)->findOrFail($id)`.
* Response is **raw Eloquent serialization** (not a Resource): `{"status":"success","data":{"product":<product>,"is_child":bool,"verification_status":str,"changes":<object or []>,"pending_child":<raw child product or null>,"has_pending_children":bool},"message":""}`.
  * `<product>` keys: every `products` column (`id, provider_id, is_active (bool cast), ordering, number_of_request_for_provider, number_of_request_for_client, added_by_id, rate_avg_for_provider, rate_avg_for_client, code, deleted_at, created_at, updated_at (ISO-8601 UTC with microseconds), parent_id, verification_status, verification_date (ISO or null), verification_comment, verified_by`) + translated `name`, `desc` (current locale) + snake_case relations: `provider` (full `users` row minus `password`/`remember_token`/social tokens, plus appended `avatar`, `image`, `name`; tinyints as 0/1), `parent` (null or product with `product_details`, `categories`, `media`), `children` (each with `product_details`, `categories`, `translations`), `categories` (raw rows + translated `name`/`slug`/`desc` + `pivot:{product_id,category_id}` + `translations`), `product_details` (raw rows; `color_data`/`size_data` are JSON **strings**, `features` decoded array), `media` (raw product_media rows), `translations`.
  * `changes` (only when the product is a parent with a pending child): `{ "<group>": {"label":"<English label>","fields":[{"field":"ar.name","old_value":…,"new_value":…}, …]} }` for groups `basic_info` (Basic Information: ar.name, en.name, ar.desc, en.desc, code, is_active), `pricing` (Pricing Information: price, offer_price, percentage), `inventory` (Inventory Management: quantity, limit_num), `categorization` (Category Assignment: category_ids), `media` (Media Content: images, size_guide) — from `config/trackable_product_fields.php`. Empty → `[]`. **If category assignment differs, `getFieldValue()` runs `categories()->pluck('name')` against a table without a `name` column → SQL error → 500** (latent bug).
* *(probe)*: `{"status":"success","data":{"product":{"id":2,"provider_id":6,"is_active":true,…,"created_at":"2026-12-04T06:10:29.000000Z",…,"name":"بنطال","desc":"وصف","provider":{…},"parent":null,"children":[{…}],"categories":[{…,"pivot":{"product_id":2,"category_id":3},"translations":[…]}],"product_details":[{"id":1,…,"color_data":"{\"id\": 1, …}","features":[{"value_id":1,"feature_id":1}],…}],"media":[],"translations":[…]},"is_child":false,"verification_status":"verified","changes":{"basic_info":{"label":"Basic Information","fields":[{"field":"ar.name","old_value":"بنطال","new_value":"بنطال٢"},…]}},"pending_child":{…},"has_pending_children":true},"message":""}`

#### `POST /api/v2/dashboard/verification/products/{id}/verify`
* `$request->validate(['notes' => 'nullable|string|max:1000'])` (E-V). `Product::findOrFail` (E-404M). No check of current status.
* Transaction: set `verification_status='verified'`, `verified_by=auth id`, `verification_comment=notes`, `verification_date=now()`. If child → `applyChildChangesToParent()` (child soft-deleted; returns false → exception).
* After commit: `ProductVerificationApprovedNotification` to `product.provider` (if any): DB notification `data = {sender_data:{id,full_name,avatar}, title:{en:"Product Verification Approved", ar:"تم قبول التحقق من المنتج"}, body: notes ? {en:notes, ar:notes} : {en/ar default text}, notify_type:"product_verification", notify_status:"approved", notify_id, product_name, is_child_product, verification_message}` + synchronous FCM push (title/body in the provider's `users.locale`, default `en`).
* 200 `{"status":"success","data":null,"message":"Product has been verified successfully"}` or `"Product update has been verified and applied successfully"` (child) *(probe)* — English hard-coded. Failure → 422 `{"status":"fail","data":null,"message":"Failed to verify product: <exception message>"}`.

#### `POST /api/v2/dashboard/verification/products/{id}/reject`
* `rejection_reason` required|string|max:1000 (E-V *(probe)*: `{"errors":{"rejection_reason":["rejection reason مطلوب."]}}`).
* Set `rejected`, `verified_by`, `verification_comment=reason`, `verification_date`. Child is **not** deleted. Notification `ProductVerificationRejectedNotification` (`notify_status:"rejected"`, title `Product Verification Rejected` / `تم رفض التحقق من المنتج`). 200 message `"Product has been rejected"` / `"Product update has been rejected"`. Failure → 422 `"Failed to reject product: …"`.

---

### 2.17 Orders, return orders, rates

#### `GET /api/dashboard/orders` — paginate(15)
* Query: `pay_type`, `match_order_code`, `from_date`+`to_date` (only applied when **both** present; `whereDate`), `status`, `user_id`, `provider_id`. `latest()`. Logs the query string. S-P of **R-DashOrder** *(probe)*.
#### `GET /api/dashboard/orders/{id}` — S-R R-DashOrder; E-404M.
#### `DELETE /api/dashboard/orders/{id}` — hard delete (Order has no SoftDeletes) → standard destroy.
#### `GET /api/dashboard/return_orders` — paginate(15); `whereHas(order)` with `user_id`, `from_date`+`to_date`, `provider_id` (on orders). `latest()`. S-P of **R-ReturnOrder** *(probe)*.
#### `GET /api/dashboard/return_orders/{id}` — S-R R-ReturnOrder. (`ReturnOrderController@delete` exists but is not routed.)
#### `GET /api/dashboard/rates` — paginate(15); `from_date` (+`to_date` default today). S-P of R-Rate (500 when a rated order has an item whose product has no media — *probe*).
#### `GET /api/dashboard/rates/{id}` — S-R R-Rate. `DELETE /api/dashboard/rates/{id}` — standard (media rows not removed).

---

### 2.18 Rate titles, reject reasons, coupons

#### Rate titles
* `GET /rate_titles` — paginate(15) S-P R-RateTitle. `GET /rate_titles/{id}` — S-R.
* `POST /rate_titles` — `RateTitleRequest`: `ar.title`, `en.title` required|string|between:2,45 → **201** S-R R-RateTitle `success_add` *(probe)*; exception → E-422C.
* `PUT|PATCH /rate_titles/{id}` — findOrFail **inside try** → missing → E-422C (422) *(probe)*; 200 S-R `success_update`.
* `DELETE /rate_titles/{id}` — standard.

#### Reject reasons
* `GET /reject_reason` — `keyword` (translation name LIKE), `orderBy id desc`, paginate(15) → S-P of **R-RejectReason** (full resource) *(probe)*.
* `GET /all_reject_reason` — all, unordered, S-C R-RejectReason.
* `POST /reject_reason` — `RejectReasonRequest`: `type` nullable|in:client,provider; `category_id` nullable|exists:categories,id; `ar.name`,`en.name` required (nullable on update)|string|between:2,250; `ar.desc`,`en.desc` nullable|string|between:2,10000 → **200** (hand-built) `{"data":R-RejectReason,"status":"success","message":"<success_add>"}` *(probe)*.
* `GET /reject_reason/{id}` → `{"data":…,"status":"success","message":""}`. `PUT|PATCH` → same shape with `success_update` (refreshed). `DELETE` → `{"data":null,"status":"success","message":"<deleted_successfully>"}` (**singular `message`, data-first order**).

#### Coupons
* `GET /coupon` — paginate(15); `start_at` / `end_at` (`whereDate =`), `code` LIKE; `latest()` → S-P R-SimpleCoupon *(probe)*.
* `POST /coupon` — `CouponRequest` (**`apply_coupon_on` is forced to `'all'` before validation**, so product/category targeting is impossible): `image` nullable|file; `code` required|string|unique:coupons,code,{id}; `start_at` required|date|`after:<now()>` (message embeds the timestamp, e.g. `"…لاحقاً للتاريخ 2026-12-04 09:12:33."`) — on update nullable|date; `end_at` required|date|after:start_at; `is_active` nullable|in:0,1; `discount_type` required|in:value,percentage; `discount_amount` required|numeric; `max_discount`, `max_used_num`, `num_of_used` nullable|numeric; `max_used_for_user` nullable|numeric|`max:<max_used_num>`; `apply_coupon_on` required|in:all,special_products,special_categories; `apply_ids` required_unless:apply_coupon_on,all|array; `addtion_options` nullable|in:free_shipping.
  → `Coupon::create(validated)` (`image` dropped; `CouponObserver` uploads it to `images/coupons/`) → **201** S-R R-Coupon `success_add` *(probe)*. No try/catch.
* `GET /coupon/{id}` — S-R R-Coupon. `PUT|PATCH /coupon/{id}` — findOrFail outside try (E-404M), update in try (E-422C) → 200 S-R `success_update`. `DELETE` — standard; observer deletes image.

---

### 2.19 Sliders

#### `GET /api/dashboard/slider` — `keyword` (translation name/slug/desc LIKE), `orderBy id desc`, paginate(15) → S-P R-SimpleSlider *(probe)*.
#### `GET /api/dashboard/slider/{id}` — S-R R-Slider *(probe)*.
#### `POST /api/dashboard/slider` (v1)
* `SliderRequest`: `ordering` required (nullable on update)|unique:sliders,ordering,{slider}; `is_active` nullable|in:0,1; `category_id` required_if:type,category|exists:categories,id; `product_ids` required when `type=category`, else nullable (no type/array check); `provider_id` required when `type=provider`, else nullable|exists:users,id; `type` required|in:provider,category; per locale `name` required|string, `desc` nullable|string, `slug` nullable|string, **`image` required|file** (`ar.image`, `en.image`; nullable on update).
* Logic: `Slider::create(validated − image)` (`product_ids` stored as JSON as posted); `SliderObserver` uploads `ar.image`/`en.image` → `images/sliders/`, AppMedia option = locale. **201** S-R R-Slider `success_add`; exception → E-422C.
* Validation sample *(probe)*: `{"message":"The given data was invalid.","errors":{"product_ids":["product ids مطلوب."],"ar.image":[" الصورة باللغة العربية مطلوب."],"en.image":[" الصورة باللغة الآنجليزية مطلوب."]}}`.
#### `PUT|PATCH /api/dashboard/slider/{id}` (v1) — nullable rules; if `type=='provider'` force `product_ids=null`, else force `provider_id=null`; update → 200 S-R R-Slider (`fresh()`) `success_update`.
#### `DELETE /api/dashboard/slider/{id}` — standard; observer deletes images.
#### `POST /api/v2/dashboard/slider` (v2 store) — same request; then `Product::whereIn('id', product_ids)->where('verification_status','!=','verified')->exists()` → 422 `{"status":"fail","data":null,"messages":"There are products that are not verified"}`. **`type=provider` (no `product_ids`) → `whereIn(null)` TypeError → 500.** Else create → 201 S-R R-Slider.
#### `PUT /api/v2/dashboard/slider/{id}` (v2 update) — route parameter is `{id}`, so `SliderRequest` treats it as a **create** (`ordering` required and unique *without* ignoring itself, `ar.image`/`en.image` required) *(probe)*; then the same unverified-products check (500 for provider type), force-null logic, update → 200 S-R R-Slider (`fresh()`).

---

### 2.20 Static content: about, privacy, terms

All three: `GET /x` latest paginate(15) S-P of R-Simple*; `GET /x/{id}` S-R full resource; `DELETE /x/{id}` standard (observer deletes images).
* Requests: `AboutRequest` — `ordering` nullable|numeric|unique:abouts,ordering,{about}; per locale `title` required|string, **`desc` required|string**, `slug` nullable|string, `image` nullable|file. `PrivacyRequest` — same but `desc` nullable; `TermRequest` — same as privacy.
* `POST` → `create(validated − image)` (per-locale `image` dropped from translations; observer uploads `ar.image`/`en.image` to `images/abouts|privacies|terms/`, option = locale) → **201** S-R full resource `success_add` *(probe)*; exception → E-422C.
* `PUT|PATCH`: about & terms do `findOrFail` **inside try** (missing → 422 E-422C *(probe)*); privacy outside try (E-404M). About returns `refresh()`; privacy/terms return the in-memory model. 200 `success_update`.

---

### 2.21 Settings

#### `GET /api/dashboard/settings` — `latest()->paginate(25)` → S-P of R-Setting (all key/value rows) *(probe)*.
#### `POST /api/dashboard/settings`
* `SettingRequest`: `app_percentage` required|integer|min:0; `allowed_days_for_return` required|integer|min:0; `facebook`,`twitter`,`youtube`,`instagram`,`pinterest`,`tik_tok`,`snapchat` nullable|url; `whatsapp` `nullable||string|max:250`; `phone` `nullable||string|max:250`; `description_location` nullable|string|max:250; `lat`,`lng` nullable|numeric; `max_charge` nullable|numeric|min:0; **`min_provider_wallet` required|numeric|max:0** (must be ≤ 0); `return_policy_ar`,`return_policy_en` nullable|string|between:3,100000.
* Logic (transaction): snapshot `Setting::latest()->get()` **before** writing; for each validated key → `updateOrCreate(['key'=>trim(key)], ['value'=>value])`.
* 200 `{"data":[R-Setting…],"status":"success","message":"app/driver.auth.personal_info_added_successfully"}` — `data` = the **pre-existing** rows re-fetched (newly created keys are not included; on an empty table `data:[]`) *(probe)*. Exception → 422 `{"status":"fail","data":null,"message":"app/driver.auth.not_registered_try_again"}`.

---

### 2.22 Wallet and withdrawals

#### `GET /api/dashboard/transactions/{user_id}`
* `User::whereHas('wallet')->findOrFail` (E-404M). Transactions `latest()->paginate(15)` but embedded in a hand-built body → **pagination metadata is lost** (only the current page's items; `?page=` still works).
* 200 `{"status":"success","data":{"balance":float,"transactions":[R-WalletTransaction]},"message":""}` *(probe)*: `{"status":"success","data":{"balance":70,"transactions":[{"id":1,"balance_before":50,"balance_after":75,"amount":25,"type":"charge","bank_data":null,"order":null,"transaction_id":null,"create_at":"2026-12-04"},{"id":2,"balance_before":75,"balance_after":70,"amount":5,"type":"withdrawal","bank_data":"[]","order":null,"transaction_id":null,"create_at":"2026-12-04"}]},"message":""}`

#### `POST /api/dashboard/charge/{user_id}` — admin credit/debit
* `WalletChargeRequest`: `type` required|in:withdrawal,charge; `amount` required|numeric|min:1|max:`setting('max_charge')` (default 10000 when the setting is missing/falsy).
* `User::whereHas('wallet')->findOrFail`. If `withdrawal` and amount > balance → 422 `{"data":null,"status":"fail","message":"<user_wallet_less_than_requested_amount>"}` *(probe)*.
* Transaction: insert `wallet_transactions {user_id, wallet_id, balance_before, balance_after, amount, type, bank_data: withdrawal ? json_encode(validated − amount,type,city) (= "[]") : null, added_by: admin id}`; `wallets.balance` += / −= amount. No notification.
* 200 `{"data":null,"status":"success","message":"<dashboard.wallet.charge|withdrawal>"}` *(probe)*. Exception → 422 `{"status":"fail","data":null,"messages":"dashboard.error.fail"}`.

#### `GET /api/dashboard/withdrawals` — `status` filter, `latest()->paginate(10)` → S-P R-Withdrawal *(probe)*.
#### `GET /api/dashboard/withdrawals/{id}` — S-R R-Withdrawal (E-404M).
#### `POST /api/dashboard/change_status/{Withdrawal_request_id}`
* `WithdrawalRequest`: `status` required|in:accepted,rejected; `rejected_reason` nullable|string|min:3|max:255|required_if:status,rejected.
* Only `status='pending'` rows are found (else E-404M *(probe: second accept → 404)*).
* `accepted`: if the user's wallet balance < amount → 422 `{"status":"fail","data":null,"message":"<user_wallet_less…>"}`; else set `status=accepted, admin_id=auth id`, insert `wallet_transactions {type:'withdrawal', bank_data: JSON {bank_name, branch, account_number, iban}}` (no `added_by`), decrement wallet balance. `rejected`: set status + `rejected_reason`. Notifications to the user are commented out (none sent).
* 200 `{"data":null,"status":"success","message":"<wallet.accepted|wallet.rejected>"}` *(probe)*. Exception (e.g. user has no wallet) → E-422C.
#### `POST /api/dashboard/withdrawals`, `PUT|PATCH /api/dashboard/withdrawals/{id}`, `DELETE /api/dashboard/withdrawals/{id}` — registered by `apiResource` but **methods do not exist → 500** `{"message":"Server Error"}` *(probe)*.

---

### 2.23 Notifications (admin inbox + broadcast)

#### `GET /api/dashboard/notifications` — paginate(**20**)
* The authenticated user's `notifications` (Laravel `notifications` table, morph `App\Models\User`); `type=read|unread` filter; `latest()`.
* 200 S-P of R-Notification + `"unread_count": <unread items on the current page only>` after `meta` *(probe)*:
```json
{"data":[{"id":"00bef279-1b2d-4fb5-8b8d-ab8b83aaa569","created_time":"منذ ثانية","created_at":"04/12/2026","read_at":null,"is_readed":false,"sender_data":{"phone":"123456781","full_name":"admin","phone_code":null,"avatar":"http://localhost/dashboardAssets/images/backgrounds/avatar.jpg","image":"http://localhost/dashboardAssets/images/backgrounds/avatar.jpg","name":"admin"},"notify_type":"management","title":"Hello admin","body":"Body text"}],"links":{…},"meta":{…,"per_page":20,…},"status":"success","message":"","unread_count":1}
```
#### `GET /api/dashboard/unread-notification-count` — 200 `{"status":"success","data":{"unread":<int, all unread of the user>},"messages":""}`.
#### `GET /api/dashboard/notifications/{id}` — notification of **any** admin/superadmin (not only the caller) findOrFail (E-404M); marks `read_at=now()` if unread; S-R R-Notification (`read_at` ISO string).
#### `POST /api/dashboard/{notification}/read_notification` — implicit binding of **any** notification by UUID (no ownership check) → `read_at=now()` → 200 `{"status":"success","data":null,"messages":""}`.
#### `DELETE /api/dashboard/notifications/{id}` — admin-scoped findOrFail → delete → 200 `{"status":"success","data":null,"messages":"dashboard.messages.delete_successfully"}` (raw key). Failure branch passes 422 *inside the array*: HTTP 200 body `{"status":"fail","data":null,"messages":"…","0":422}`.
#### `POST /api/dashboard/notifications` — broadcast
* `NotificationRequest`: `type` required|in:all,client,provider,user; `user_ids` nullable|array|required_if:type,user; `user_ids.*` nullable|exists:users,id; `title` required|string|between:3,200; `body` required|string|between:3,10000.
* Recipients: `all` = every user whose type is not admin/superadmin; `client`; `provider`; `user` = `user_ids`.
* Writes one `notifications` row per recipient: `type="App\\Notifications\\ManagementNotification"`, data `{"sender_data":"<JSON string of {phone,full_name,phone_code,avatar,image,name}>","notify_type":"management","title":{"en":T,"ar":T},"body":{"en":B,"ar":B}}`.
* Then **synchronously** sends FCM (HTTP v1, project `ewanapp-119ff`, OAuth2 JWT-bearer token from base64 env `FIREBASE_CREDENTIALS`, minted per message) to distinct device tokens of recipients: Android payload `{"message":{"token":…,"notification":{"title":T,"body":B},"android":{"notification":{"sound":"res_audio.mp3","channel_id":"home_food"}},"data":{"click_action":"FLUTTER_NOTIFICATION_CLICK"}}}`; iOS `{"message":{"token":…,"notification":{"title":T,"body":B},"apns":{"payload":{"aps":{"sound":"notification_sound.mp3","channel_id":"home_food"}}}}}`. `huawei` devices ignored. Failures are swallowed.
* 200 `{"status":"success","data":null,"messages":"<send_successfully>"}` (en → raw key `dashboard.messages.send_successfully`) *(probe)*.

---

## 3. Common infrastructure: pipeline, envelopes, validation format, permission model, translations

### 3.1 Route registration, middleware and pipeline

#### 3.1.1 Files and prefixes (`app/Providers/RouteServiceProvider.php`)

| Route file | URL prefix | Middleware group | Controller namespace |
|---|---|---|---|
| `routes/api.php` | `/api` | `api` | — **the whole file body is inside a `/* … */` comment (opened at line 6, closed at line 166) → registers nothing.** All `Api\User\*` and `Api\Help\*` controllers are therefore unreachable (dead code; they also reference non-existent models such as `Chat`, `Ad`). |
| `routes/api/dashboard.php` | `/api` + inner `prefix('dashboard')` | `api`, then `setLocale`, then (most routes) `auth:api` | `App\Http\Controllers\Api\Dashboard\…` |
| `routes/api/v2/dashboard.php` | `/api/v2` + inner `prefix('dashboard')` | `api`, then `auth:api`, then `setLocale` (**note the order is reversed vs v1**) | FQCN `App\Http\Controllers\Api\V2\Dashboard\…` |
| `routes/dashboard/web.php` | — | `web` | file is empty (only `<?php` + comments). |
| `routes/web.php` | — | `web` | Blade login pages (`/dashboard/login`, password reset, …). Not used by the Vue admin; out of scope. |

#### 3.1.2 Middleware in effect

| Middleware | Where | Behaviour |
|---|---|---|
| Global: `TrustProxies` (all `X-Forwarded-*`, proxies = null), `HandleCors` (fruitcake), `PreventRequestsDuringMaintenance`, `ValidatePostSize`, `TrimStrings` (except `current_password`, `password`, `password_confirmation`), `ConvertEmptyStringsToNull` | all | `""` input values become `null` before validation; strings are trimmed except password fields. |
| `api` group = `throttle:api` + `SubstituteBindings` | all | Rate limit **60 req/min keyed by authenticated user id, else client IP**. On exceed → handler converts the 429 into **HTTP 403** `{"status":"fail","message":"الصفحة غير موجودة","data":null}` *(probe)*. |
| `setLocale` (`app/Http/Middleware/setLocale.php`) | all v1+v2 | `app()->setLocale($request->header('Accept-Language') ?: 'ar')`. Raw header value; invalid locale strings make Symfony/Carbon throw → **500** `{"message":"Server Error"}` *(probe: `en-US,en;q=0.9` → 500)*. |
| `auth:api` (`App\Http\Middleware\Authenticate`, guard `api` = driver `jwt`, provider `users`) | every route except `POST /api/dashboard/login` | Missing/invalid/blacklisted token → `AuthenticationException` → `401 {"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` when request `wantsJson()`. If the request does **not** want JSON (no `application/json` in `Accept`), `redirectTo()` calls `route('login')`, which does not exist → **500** HTML. Vue/axios always sends `Accept: application/json, text/plain, */*`. |
| `AdminMiddleware`, `LogingActionMiddleware`, `client_middleware`, `driver_middleware`, `normal_user` | **not attached** to any dashboard route | `AdminMiddleware` would check `user_type` + `hasPermissions()` but it is dead code (and `hasPermissions()` references a `route_name` column dropped by migration `2023_04_26_105952`). |

Route-model binding: only `country/{country}/cities` (`Country`), `city/{city}/districts` (`City`), `permission/{permission}` show/update/destroy (`Permission`) and `{notification}/read_notification` (`DatabaseNotification`, keyed by UUID) use implicit binding; a miss → `ModelNotFoundException` → 404 envelope (E-404M). All other `{id}` parameters are plain values looked up with `findOrFail` in the controller.

#### 3.1.3 Authentication / JWT facts (`config/jwt.php`, `config/auth.php`)

* Header: `Authorization: Bearer <jwt>` (tymon also accepts `?token=` query and `token` body param via its default parser chain).
* Algorithm `HS256` (`JWT_ALGO`), secret `JWT_SECRET` (env). `ttl => null` and `exp` removed from `required_claims` → **tokens never expire**. `refresh_ttl` 20160 (unused by dashboard). `leeway` 0.
* Claims produced (decoded from a probe token): `{"iss":"http://localhost/api/dashboard/login","iat":…,"nbf":…,"jti":"<16 chars>","sub":"<user id as string>","prv":"23bd5c8949f600adb39e701c400872db7a5976f7"}`. `iss` = full request URL that issued the token (login URL, or `…/api/dashboard/managers[/id]` for tokens minted by manager store/update). `prv` = sha1 of the model class `App\Models\User` (`lock_subject => true`); .NET must emit/accept the same `prv` to stay interoperable with existing tokens.
* Blacklist enabled (`JWT_BLACKLIST_ENABLED` default true, grace 0) — stored in Laravel cache (`CACHE_DRIVER`). `POST /logout` blacklists the jti; subsequent use → 401 *(probe)*.
* The user is resolved by `sub` → `users.id`; **no `user_type` or `is_active` check on subsequent requests** (only at login).

#### 3.1.4 Localization

* Default app locale `ar`, fallback `en` (`config/app.php`). Translation lookup: requested locale → `en` → raw key string returned when missing in both (several dashboard messages are therefore literal keys like `"dashboard/admin.role.created"` — reproduce them literally; list in §3.4).
* `astrotomic/laravel-translatable`: locales `['ar','en']`, `use_fallback = false`. Top-level translated attributes (`name`, `title`, …) are read for the *current* locale only; a missing translation row yields `null`.
* Validation messages come from `resources/lang/{ar,en}/validation.php`. The `attributes` arrays in **both** files contain Arabic attribute names, so `en` messages look like `"The كود الدولة  field is required."` *(probe)*. Reproduce verbatim (copy both files' message templates and attribute maps).
* Pagination link labels: ar `"&laquo; السابق"` / `"التالي &raquo;"`; en `"&laquo; Previous"` / `"Next &raquo;"` (HTML entities are literal text in the JSON).
* `created_time` in notifications uses Carbon `diffForHumans()` in the current locale (e.g. `"منذ ثانية"`).

#### 3.1.5 Request encoding conventions (as used by the Vue admin)

* `Content-Type: application/json` **or** `multipart/form-data` (all create/update screens with images use `FormData`). Both must be accepted for every POST/PUT/PATCH endpoint.
* Updates are sent as `POST …/{id}` with form field `_method=PUT` (`Form.vue`, `Switcher.vue`, …). Laravel honours `_method` on POST for any route. → **Implement method override from the `_method` form/body field** (not only `X-HTTP-Method-Override`).
* Translatable fields are nested per locale: JSON `{"ar":{"name":"…"},"en":{"name":"…"}}` or multipart `ar[name]=…&en[name]=…`. Arrays as `category_ids[]=1` / `category_ids[0]=1`; nested `product_details[0][media][0][image]=<file>`.
* `ConvertEmptyStringsToNull`: an empty multipart field equals "not provided" for `nullable` rules and `null` for `$request->x` checks.
* Laravel validation is "present-key" based: `validated()` only contains keys that exist in the input (absent `nullable` fields are not written).

#### 3.1.6 Mass-assignment semantics that affect the contract

* All models use `$guarded = ['id','created_at','updated_at',('deleted_at')]`. Laravel ≥6.18 **silently discards attributes that are not real columns** of the table when a model uses `$guarded`. Many controllers pass whole `validated()` arrays containing non-column keys (`profile_date`, `lat`, `lng`, `location`, `avatar`, `image`, `size_guide`, `deactivate_reason`, `slug`, `user_id ` with trailing space, …) — those are ignored, not errors.
* Translatable models' `fill()` routes `ar`/`en` sub-arrays into translation rows; keys inside the sub-array that are not columns of the translation table are dropped (e.g. `category_translations` has `tag` and it *is* stored even though `Category::$translatedAttributes` omits it — the column exists). A **string** value for `ar`/`en` (instead of an array) is silently dropped (probe: permission created with null titles).
* `User::setPasswordAttribute` bcrypts any non-empty value (`$2y$` hashes); empty/null password is ignored (keeps old hash).
* MySQL connection has `'strict' => false` → missing NOT NULL columns get implicit defaults (e.g. `abouts.uuid` = `''`, `ordering` = 0) instead of errors.

---

### 3.2 Common response envelopes, serialization rules and error handling

#### 3.2.1 Serialization rules (apply everywhere)

| Rule | Detail |
|---|---|
| Key order | PHP array order; resources append `ar`/`en` blocks **after** the base keys (`[...] + $locales`). |
| Floats | PHP `json_encode` without `JSON_PRESERVE_ZERO_FRACTION`: `15.0` → `15`, `12.5` → `12.5`. `(float)` casts of null → `0`. |
| `(string)` of null | `""` (e.g. `AdminResource.phone_code`, `ColorResource.image`, `SimpleAboutResource.image`). Many other fields use `x != null ? (string)x : null` → `null`. Each field's rule is listed in §2.0. |
| `(bool)` | real JSON `true/false`. Raw DB tinyint passthrough (e.g. `is_control_permission`, `show_in_side_bar`, statistics `is_active`) stays numeric `0/1`. |
| Dates in resources | `created_at->format('Y-m-d')` → `"2026-12-04"`; coupon times `H:i`; notifications `d/m/Y`. |
| Raw Eloquent serialization (v2 verification `show`, notification `read_at`) | ISO-8601 with microseconds UTC: `"2026-12-04T06:10:29.000000Z"`. |
| Nested resource with null model | `new XResource(null)` *inside another resource array* serializes as `null` (Laravel `filter()` rule). Inside a hand-built `response()->json([...])` array it would throw → 500. |
| `$this->when(cond, v)` | key omitted entirely when false (e.g. `token`, `parent`, `children`). |
| Image URLs | `public_storage_url($path)`: if `FILESYSTEM_DRIVER == 'local'` → `asset('storage/'.$path)` (request host); else `Storage::disk(driver)->url($path)` (for `public` disk = `APP_URL/storage/…`, probe shows `http://localhost:8000/storage/images/products/4/y.jpg`). Placeholder images use `asset('dashboardAssets/…')` → `http(s)://<request-host>/dashboardAssets/…`. Paths: `images/user/`, `images/categories/`, `images/colors/`, `images/country/`, `images/coupons/`, `images/abouts/`, `images/privacies/`, `images/terms/`, `images/sliders/`, `images/providers/`, `images/products/{productId}/[{detailId}/]`, `images/provider_product_rates/`, `images/return_orders/`. Stored filenames = Laravel `hashName()` (40 random chars + ext) or `uuid___original` for GIFs. |

#### 3.2.2 Success envelopes

| Code | Shape | Produced by |
|---|---|---|
| **S-R** | `{"data":{…},"status":"success","message":"<text>"}` | `XResource::make($m)->additional(['status'=>'success','message'=>…])`. HTTP **201** if the wrapped model was created in this request and not re-fetched (`wasRecentlyCreated`), else 200. |
| **S-C** | `{"data":[…],"status":"success","message":""}` | `XResource::collection($collection)->additional(...)` (non-paginated). |
| **S-P** | `{"data":[…],"links":{"first":"<url>?page=1","last":"<url>?page=N","prev":null\|"<url>","next":null\|"<url>"},"meta":{"current_page":1,"from":1\|null,"last_page":1,"links":[{"url":null,"label":"&laquo; السابق","active":false},{"url":"<url>?page=1","label":"1","active":true},{"url":null,"label":"التالي &raquo;","active":false}],"path":"<url without query>","per_page":15,"to":2\|null,"total":2},"status":"success","message":""}` | paginated resource collection. Laravel `LengthAwarePaginator`; `?page=` query param; **other query params are NOT appended to the links** (no `->withQueryString()`). `from`/`to` are `null` on an empty page. `meta.links` window: Laravel default (onEachSide 3) with `"..."` separators for many pages. Extra `additional` keys come after `meta` (e.g. `"profit"`, `"unread_count"`). |
| **S-J** | hand-built `response()->json([...])` | key order as written in the controller; documented per endpoint. Common variants: `{"status":"success","data":null,"messages":"…"}` (deletes) and `{"status":"success","data":null,"message":"…"}`. |

#### 3.2.3 Status codes used

200, 201 (see S-R), 401, 403 (login failures **and** converted 405/429/other HttpExceptions), 404, 422 (validation, business rule, *and* many caught exceptions), 500.

#### 3.2.4 Error envelopes

| Id | When | HTTP | Body |
|---|---|---|---|
| **E-V** | FormRequest / `$request->validate()` failure (no `failedValidation` override — `ApiMasterRequest` has it commented out) | 422 | `{"message":"The given data was invalid.","errors":{"<field>":["<msg>", …], …}}` — all failing rules per field, field keys in dotted form (`ar.name`, `product_details.0.price`). Only when request wants JSON; otherwise 302 redirect back *(probe)*. |
| **E-B** | `HttpResponseException` thrown inside a FormRequest `rules()` (business validation) | 422 | `{"status":"fail","data":null,"message":"<translated>"}` |
| **E-401** | auth failure | 401 | `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` |
| **E-404M** | `ModelNotFoundException` (findOrFail / binding) | 404 | `{"status":"fail","message":"لم يتم العثور علي بيانات","data":null}` |
| **E-404R** | unknown URL (`NotFoundHttpException`) with JSON accept | 404 | `{"status":"fail","message":"الصفحة غير موجودة","data":null}` |
| **E-403H** | any other `HttpException` with JSON accept: 405 MethodNotAllowed, 429 throttle, `abort(403)` | **403** | 403 → `{"status":"fail","message":"ليس لديك صلاحيات الدخول","data":null}`; all other codes → `{"status":"fail","message":"الصفحة غير موجودة","data":null}` with **status 403** *(probe: 405 and 429)* |
| **E-500** | uncaught exception | 500 | `APP_DEBUG=false`: `{"message":"Server Error"}`. With debug on: `{"message":"…","exception":"…","file":"…","line":…,"trace":[…]}`. |
| **E-422C** | controller `catch (\Exception)` blocks | 422 | `{"status":"fail","data":null,"messages":"لم يتم حفظ البيانات رجاء المحاولة مره أخرى"}` (key **messages**, plural) unless stated otherwise per endpoint. **`findOrFail` inside such a `try` turns a 404 into this 422** (about/terms/rate_titles update, manager update). |

All messages above are hard-coded Arabic regardless of locale.

#### 3.2.5 Validation rule notes for re-implementation

* `required|string` etc. are standard Laravel 8 semantics. `bool` is normalised to `boolean` (accepts `true,false,1,0,"1","0"`). `in:0,1` compares the string-cast value: `0`, `1`, `"0"`, `"1"` and JSON `true` (→ `"1"`) pass; JSON `false` (→ `""`) fails.
* `unique:table,column,{ignoreId}` ignores by `id`. `unique:users,phone,NULL,id,phone_code,{x}` adds `where phone_code = x` (see gotchas — several of these extra wheres are wrong but must be mirrored).
* `exists:users` on login `email` is restricted to `user_type IN ('superadmin','admin')`.
* `digits:N` where N comes from `countries.phone_number_limit` of the country whose `phone_code` = request `phone_code` (manager/provider). If `phone_code` given but no such country → **500** (null dereference) *(probe)*.
* Custom rule `PhoneNumberByCountry(phone_code, country_id)`: strips non-digits; `20` → exactly 10 digits not starting with 0; `966` → exactly 9 digits; other → 8–15 digits. If `phone_code` empty it is looked up from `country_id`. Messages (not translated): `"The :attribute must be exactly 10 digits and cannot start with 0 for Egypt."`, `"The :attribute must be exactly 9 digits for Saudi Arabia."`, `"The :attribute format is invalid for the selected country."` (`:attribute` replaced by the localized attribute name, e.g. `"The  الهاتف must be exactly 9 digits for Saudi Arabia."` *(probe)*).
* Input pre-processing done in `getValidatorInstance()` overrides (before validation): `filter_mobile_number()` (Arabic-Indic digits → ASCII, strip one leading `0`) for client/provider phone; `validateIfPhoneStartWithZero()` (strip one leading `0`) for manager/profile phone; injected `profile_date` arrays; `CouponRequest` **forces `apply_coupon_on = 'all'`**; `ProductRequest` injects `added_by_id` and `slug` (both then discarded — not in rules).

---

### 3.3 Permission / role model

#### 3.3.1 Tables (live schema)

* `roles(id, deleted_at, created_at, updated_at)` + `role_translations(role_id, locale, name, slug?, desc?)` — `Role` uses SoftDeletes + Translatable (`name`, `desc`).
* `permission_labels(id, key?, icon?, …)` + `permission_label_translations(name)` — top-level sidebar group.
* `permission_categories(id, permission_label_id, icon?, key?, …)` + `permission_category_translations(name)` — sidebar sub-group.
* `permissions(id, front_route_name?, back_route_name?, icon?, show_in_side_bar tinyint default 0, is_control_permission tinyint default 0, permission_category_id)` + `permission_translations(title)`.
* `permission_role(id, role_id, permission_id, created_at, updated_at)` (pivot with timestamps).
* `users.role_id` (nullable FK), `users.user_type` ∈ `superadmin | admin | provider | client` (string).

#### 3.3.2 How permissions are "checked"

* **Server side: never.** No middleware, gate, policy or controller check references roles/permissions on any dashboard route. Probe: a *client* JWT calling `GET /api/dashboard/statistics` → 200.
* Only gate is at login: `LoginRequest` requires the email to belong to a `superadmin`/`admin` user; inactive/banned admins are rejected (403).
* The SPA builds its menu and hides buttons using `GET /admin_side_bar`, `GET /get_my_permissions`, `GET /get_my_control_permissions`. `superadmin` users normally have no role → sidebar `[]`, `get_my_permissions` → 422 `{"status":"fail","data":null,"message":""}` *(probe)*; the Vue app treats superadmin specially.
* Permissions/roles are **data, not seed**: `DatabaseSeeder` only creates the superadmin (`admin@info.com`, password `123456789`). Labels/categories/permissions/roles are created through the CRUD endpoints in §2.13–2.14 and live only in the production DB → **export them from production for the .NET seed**.
* `User::hasPermissions($route,$method)` (uses a dropped `route_name` column) and `AdminMiddleware` are dead code; do not port.
* .NET recommendation (non-breaking): an admin-type check could be added safely because the Vue admin only ever holds admin/superadmin tokens; but strictly "same behaviour" means accepting any valid token. Flag for product decision.

---

### 3.4 Translation keys used by the dashboard (AR / EN as resolved at runtime)

| Key | ar | en |
|---|---|---|
| `dashboard.auth.login_success` | تم تسجيل الدخول بنجاح | login successfully |
| `dashboard.auth.credentials_not_found` | `تأكد من بياناتك ` (trailing space) | Verify your data |
| `dashboard.auth.not_active` | `الحساب  غير مفعل ` (double + trailing space) | The account is not activated |
| `dashboard.auth.is_ban` | `الحساب محظور ` | Account Banned |
| `dashboard.auth.logout_success` | تم تسجيل الخروج | Successfully logged out |
| `dashboard.messages.success_add` | تمت الإضافة بنجاح | added successfully |
| `dashboard.messages.success_update` | تم التعديل بنجاح | update successfully |
| `dashboard.messages.deleted_successfully` | تم الحذف بنجاح | deleted successfully |
| `dashboard.messages.something_went_wrong_please_try_again` | لم يتم حفظ البيانات رجاء المحاولة مره أخرى | لم يتم حفظ البيانات رجاء المحاولة مره أخرى (EN file holds Arabic) |
| `dashboard.messages.send_successfully` | تم الارسال بنجاح | **`dashboard.messages.send_successfully`** (missing in en → raw key) *(probe)* |
| `dashboard.messages.delete_successfully` | raw key `dashboard.messages.delete_successfully` | raw key |
| `dashboard.messages.user_wallet_less_than_requested_amount` | رصيد المستخدم لا يكفي | User balance is not enough |
| `dashboard.messages.you_cant_do_that` | تأكد من البيانات | verify the data |
| `dashboard.messages.you_cant_add_color_or_size_with_sub_category` | لا يمكن إضافة لون او حجم لهذا القسم | It is not possible to specify a color or size with a sub category |
| `dashboard.messages.this_user_not_store` | raw key | raw key |
| `dashboard.messages.product_not_verified` | There are products that are not verified (ar missing → en fallback) | There are products that are not verified |
| `dashboard.messages.cannot_edit_verified_product_with_children` | لا يمكن تعديل منتج موثق يحتوي على منتجات فرعية | Cannot edit verified product that has children |
| `dashboard.wallet.charge` | تم الايداع بنجاح | wallet charged successfully |
| `dashboard.wallet.withdrawal` | تم السحب بنجاح | withdrawal successfully |
| `dashboard.wallet.accepted` | تم قبول طلب السحب لديك | Your withdrawal request accepted |
| `dashboard.wallet.rejected` | تم رفض طلب السحب لديك | Your withdrawal request rejected |
| `dashboard.error.fail` | raw key | raw key |
| `dashboard.error.value_id_not_true` | تأكد من وجود هذه القيمة | value not found |
| `dashboard.error.image_required` | الصورة مطلوبة | image required |
| `dashboard.error.root_not_true` | `تأكد من وجود الاقسام  المضافه في نفس القسم الرئيسي` | Make sure that the added categories are in the same main category. |
| `dashboard.error.add_picture_details_or_product` | يجب إضافة صورة التفاصيل او المنتج | You must add a picture of the details or the product |
| `dashboard.error.you_cant_add_color_in_this_category` | لا يمكن إضافة لون مع هذا القسم | You cannot add color to this category |
| `dashboard.error.you_cant_add_size_in_this_category` | لا يمكن إضافة حجم مع هذا القسم | You cannot add size in this category |
| `dashboard.statistics.*` | العملاء / العملاء المفعلون / مقدموا الخدمات / مقدموا الخدمات المفعلون / المنتجات / الطلبات الجديدة / الطلبات المقبولة / طلبات في الطريق الى العميل / طلبات تم توصيلها / طلبات مكتملة / طلبات تم إلغاءها من قبل العميل / طلبات تم إلغاءها من قبل مقدم الخدمة / طلبات مرفوضة / طلبات حدث عليها إسترجاع / إيرادات يومية / إيرادات اسبوعية / إيرادات شهرية / إيرادات سنوية | Clients / Active Clients / Providers / Active Providers / Products / New Orders / Accepted Orders / Orders In The Way To Clients / Delivered Orders / Finished Orders / Orders Canceled By Clients / Orders Canceled By Providers / Rejected Orders / Returned Orders / Daily Earnings / Weekly Earnings / Monthly Earnings / Yearly Earnings |
| `dashboard.user.password_regex` (validation message) | ` يجب أن تحتوي كلمة المرور على 8 أحرف على الأقل، بما في ذلك حرف كبير وحرف صغير ورقم ورمز خاص.` (leading space) | (en missing → raw? en has no `user` block → **raw key** `dashboard.user.password_regex`) |
| `dashboard.incorrect_password` (validation message) | raw key | raw key *(probe)* |
| `dashboard.update.success` | raw key | raw key *(probe)* |
| `dashboard.provider.category_is_required` | التصنيف مطلوب | raw key (only used for non-existent rule `category_id.exists`) |
| `app/driver.auth.personal_info_added_successfully` | raw key (file `lang/*/app/driver.php` does not exist) | raw key |
| `app/driver.auth.not_registered_try_again` | raw key | raw key |
| `dashboard/admin.{role,Permission,PermissionCategory,PermissionLabel}.*` | raw keys (file does not exist) | raw keys |
| `dashboard/api.delete.city`, `dashboard/api.delete.fail`, `dashboard/api.update.fail` | raw keys | raw keys |
| `api.orders.not_paid` / `paid` | لم يتم الدفع / تم الدفع | not paid / paid |
| `api.orders.status.<s>` | pending طلب جديد · preparing طلب مقبول · exit_from_the_store طلب خرج من المتجر · in_the_way طلب في الطريق · delivered طلب تم تسليمه · finished طلب منتهي · provider_reject طلب تم رفضه من المحل · client_cancel طلب ألغي من قبل العميل · provider_cancel طلب ألغي من قبل المحل · returned طلب مرتجع · accepted مقبول · rejected مرفوض · canceled طلب ملغي او مرفوض | new order · accepted order · order exit from the store · in the way · delivered order · finished order · rejected order by shop · canceled order by client · canceled order by shop · returned order · accepted · rejected · canceled or rejected order |
| `api.orders.status.desc.<s>` | pending لقد تلقينا طلبك · preparing تم قبول الطلب · exit_from_the_store طلب خرج من المتجر · in_the_way `الطلب في الطريق ` (trailing space) · delivered تم تسليم الطلب · finished تم إنهاء الطلب · provider_reject تم رفض الطلب من قبل المحل · client_cancel تم إلغاء الطلب من قبل العميل · provider_cancel تم إلغاء الطلب من قبل المحل | we have received your order · order accepted · order exit from the store · order in the way · order delivered · order finished · order rejected by shop · order canceled by client · order canceled by shop |
| `api.orders.pay_type.<t>` | cash نقدي · card بطاقة اِئْتمان · wallet محفظة | **missing in en → raw key** e.g. `api.orders.pay_type.cash` |
| `api.messages.EGP` (currency label) | ر.س | SAR |

Unknown status values produce raw keys such as `api.orders.status.foo`.

---

## 4. Migration gotchas (reproduce byte-for-byte unless the product owner explicitly decides otherwise)

**Security / pipeline**
1. **No role enforcement.** Every `/api/dashboard/*` and `/api/v2/dashboard/*` route accepts any valid JWT (client/provider tokens included — *probe*). Only `POST /login` restricts to admin/superadmin. Tightening this is invisible to the Vue admin but is a behaviour change — get sign-off.
2. **JWT interoperability.** HS256 with the shared `JWT_SECRET`; no `exp`; required claims `iss, iat, nbf, sub, jti` (+ `prv` = sha1 of `App\Models\User`, checked because `lock_subject=true`). Existing tokens held by browsers/mobile must keep validating. Blacklist is per-`jti` in the Laravel cache — plan a shared/denylist store if both stacks run side by side.
3. `Accept-Language` is used raw: `ar`, `en` fine; absent → `ar`; values like `en-US,en;q=0.9` → **500**. (Vue always sends `ar`/`en`.)
4. 405 Method Not Allowed and 429 Too Many Requests are rendered as **HTTP 403** with body `{"status":"fail","message":"الصفحة غير موجودة","data":null}` (Vue redirects 403 to its `/402` page). Rate limit: 60/min per user id (or IP for anonymous login).
5. Without `Accept: application/json`: unauthenticated → 500 (missing `login` route), validation failure → 302 redirect. Axios always sends JSON accept, so only the JSON paths matter.
6. Method override: Vue posts `FormData` with `_method=PUT` to `POST /…/{id}`. .NET must route these to the PUT handlers.
7. `TrimStrings` (except password fields) and `ConvertEmptyStringsToNull` run on every request before validation.
8. Passwords are bcrypt `$2y$` (Laravel `bcrypt`, cost 10). Login verification and password updates must remain compatible.

**Envelopes and serialization**
9. Mixed keys `message` vs `messages`, different key orders (resource envelopes `{"data","status","message"}`; hand-built `{"status","data","message(s)"}`; reject-reason and wallet hand-built `{"data","status","message"}`; change_password `{"data","message","status"}`; role/permission lists `{…,"message","status"}`). Follow §2 per endpoint.
10. Status/body contradictions to keep: role delete → **422 with `"status":"success"`**; `managers/{id}/active` on a missing id → **200 with `"status":"fail"`** and the raw exception message; notification destroy failure → 200 with `"0":422` key.
11. Literal translation keys returned as user-facing text: `app/driver.auth.personal_info_added_successfully`, `app/driver.auth.not_registered_try_again`, `dashboard/admin.*`, `dashboard/api.delete.city`, `dashboard.update.success`, `dashboard.messages.delete_successfully`, `dashboard.messages.this_user_not_store`, `dashboard.error.fail`, `dashboard.incorrect_password`, `dashboard.messages.send_successfully` (en only), `api.orders.pay_type.*` (en only), `dashboard.user.password_regex` (en only).
12. Validation envelope is Laravel 8's `{"message":"The given data was invalid.","errors":{…}}`; messages per `resources/lang/{ar,en}/validation.php`, with **Arabic attribute names in both locales** and occasional double spaces — port the template + attribute tables verbatim and implement Laravel's `:attribute` / `:other` / `:value` / `:date` replacement (e.g. `after:` embeds `now()` as `Y-m-d H:i:s`).
13. HTTP **201 vs 200** on create: 201 for `countries`, `category`, `color`, `size`, `about`, `privacy`, `terms`, `rate_titles`, `coupon`, `slider` (v1 & v2) (resource wraps the just-created model); 200 for `cities`, `districts`, `client`, `provider` (re-fetched with `fresh()`), `managers`, `products` (v1/v2), `feature`, `reject_reason`, `role`, permission CRUD (hand-built JSON).
14. Create/update responses serialize the **in-memory** model: columns not sent show PHP defaults (`is_active:false`, `ordering:0`, `verification_status:null`, coupon `is_active:false`) even though the DB stored a different default.
15. Floats are emitted without `.0` (`15`, `70`), `(string)null` → `""` in some fields and `null` in others, `(int)null` → `0`, typo keys: `is_shapping`, `create_at`, `applly_coupon_on` (always null), `applly_on_category`, `apply_on_product` (always `[]`), `addtion_options`, `is_readed`, `category_id` holding a category **object** in sliders.
16. Pagination sizes: 15 default; 10 (cities, districts, withdrawals); 16 (products v1/v2); 20 (notifications); 25 (managers, roles, permission labels, permission categories, settings). Pagination links never carry the filter query string. Labels are localized HTML-entity strings.
17. `transactions/{user}` paginates but drops `links`/`meta` (embedded collection).
18. `statistics` item `id` is `rand(0,999)`; the "daily" earnings compare `orders.created_at = NOW()` to the second.
19. Dates: resources format in app timezone **Asia/Riyadh** (`Y-m-d`, `H:i`, `d/m/Y`); raw-model serialization (v2 verification `show`, notification `read_at`) is ISO-8601 **UTC** with 6-digit microseconds and `Z`.
20. Image URLs: `public_storage_url()` depends on `FILESYSTEM_DRIVER` (local → request-host `/storage/…`; other disks → that disk's URL, e.g. `APP_URL/storage/…`); placeholders use the request host + `/dashboardAssets/...`. Directory layout and `hashName()` filenames must be preserved for already-stored media.

**Data-handling quirks**
21. Unknown/non-column fields are **silently ignored** (guarded + column check). Never 400 on extra fields.
22. Translatable payloads must be `{locale:{field:value}}`; a scalar `ar`/`en` value is ignored (e.g. permission titles must be `titles[i][ar][title]`).
23. Client/provider **update wipes profile fields** (`lat`, `lng`, `location_description`, `country_id`) that are not re-sent; provider `providers.phone` is always set from the *user* `phone` (the validated `provider_phone` is never stored).
24. Route-parameter-name mismatches change validation: `districts` update always requires all create fields; v2 `slider` update validates as a create (ordering unique against itself → fails unless changed; both locale images required).
25. `findOrFail` inside `try` turns 404 into 422 E-422C: `about` update, `terms` update, `rate_titles` update, `managers` update.
26. Country update with `phone_code` **rewrites `phone_code` for every user and provider** that had the country's old code (typo `phonecode` makes the "changed?" guard always true).
27. `PATCH products/{p}/details/{d}` **adds** `quantity` to the stock (increment), and only on `product_details`.
28. Coupon `apply_coupon_on` is forced to `all` server-side; product/category-scoped coupons cannot be created.
29. Settings store response contains only keys that existed before the call.
30. v1 product store does **not** create `provider_products`/`provider_product_details` and leaves `verification_status='pending'`; v2 store creates them and sets `verified`. v1 update adds detail media **without** `option`, which then never shows in `product_details[].media`.
31. v1 `product_details.*.limit_num` must be an existing **size id** (`exists:sizes,id`).
32. Phone uniqueness rules with odd scopes: manager `unique:users,phone,NULL,id,phone_code,<route id>` and profile `…phone_code,<auth id>` effectively never collide; client/provider scope by the posted/derived `phone_code`.
33. `delete_provider_category` deletes the first matching `provider_categories` row of **any** provider; `read_notification` and notification `show/destroy` are not scoped to the caller.
34. `managers/{id}/active` is a **GET that mutates** (`is_active`); `deactivate_reason` is validated but never stored.
35. Role deletion is impossible (always 422).
36. `ProviderResource.categories` depends on the `?provider_id` query parameter (Vue sends it); `StoreDataResource.categories` is computed for the logged-in admin (effectively `[]`).

**Listing/filter quirks**
37. Category-filtered product lists (`products?category_id=` on a **leaf** category, `category/{leaf}/products`) return **empty** because the leaf-descendant set is empty (`whereIn([])`).
38. Ungrouped `OR` in keyword filters leaks rows past other filters: categories (`desc`), managers (`phone`/`email` → non-admins), v2 products (`code`).
39. `provider_products/{id}?keyword=` always returns an empty page; `feature?keyword=` is an exact (no-wildcard) LIKE.
40. `get_categories_features` effectively uses only the first id in `category_ids`.
41. `orders` / `return_orders` apply the date filter only when both `from_date` and `to_date` are present; `client_orders` / `provider_orders` / `rates` apply `from_date` alone with `to_date` defaulting to today.
42. `latest()` = `ORDER BY created_at DESC` with no tiebreaker (MySQL order for equal timestamps) — add `id DESC` only if acceptable.
43. Client list (`GET /client`) excludes clients without a `profiles` row; `GET /provider` excludes providers without a `providers` row; the `_without_pagination` variants do not.

**Known crash paths (500) — decide whether to replicate or harden**
44. `withdrawals` POST/PUT/PATCH/DELETE (missing methods); provider store exception (`dd()`); `ProviderRequest` with a `phone_code` that matches no country; `delete_provider_category` for a user without provider categories; `get_root` / `category/{id}/products` with unknown id; `get_categories_features` without ids; product create/update with `product_details` but no `category_ids`; products `order` other than asc/desc or unknown `sort` column; v2 slider with `type=provider`; `rates` when an order item's product has no media; return orders whose user has no profile; v2 verification `show` when parent/child categories differ; any "full" translatable resource when one locale's translation row is missing; permission bulk-create with missing parallel arrays.

**Side effects to port**
45. Observers: per-model media upload/replace/delete on `saved`/`deleted` (users avatar, categories, colors, countries, coupons, providers, product size guide, per-locale images for about/privacy/terms/sliders). User avatar is **not** deleted on user delete.
46. Notifications: DB rows in Laravel's `notifications` table (UUID id, `type` = PHP class name, `notifiable_type` = `App\Models\User`, `data` JSON text) — the mobile/provider apps read these, so keep `type` strings and `data` shapes identical. FCM is sent synchronously inside the request (HTTP v1, project `ewanapp-119ff`).
47. Wallet: admin charge/withdraw and withdrawal acceptance write `wallet_transactions` and mutate `wallets.balance` without row locks.
48. v2 verification/child-apply soft-deletes the child product after copying it into the parent.

---

### 4.49 Unresolved items / open questions

* Production `FILESYSTEM_DRIVER`, `APP_URL`, `APP_DEBUG`, `CACHE_DRIVER` (blacklist store) — affect image URL format, 500 bodies, and logout interop. Local `.env` uses `public` disk and `APP_DEBUG=true`.
* Role/permission/label/category rows exist only in the production DB (not seeded) — export required for .NET seed/tests.
* Which crash paths (§4 item 44) the business wants preserved vs fixed.
* Whether to add an admin-only authorization check (item 1).
* The Vue admin repository still contains many template screens calling endpoints that do not exist on this backend (`all_category`, `brands`, `zones`, `pos/*`, …); only the endpoints listed in §1 exist server-side.
* `ProductVerificationService::getChangedFieldsBetweenProducts` categorization diff (500) was inferred from code, not probed.

---

## 5. Files read (with line counts)

All files below were opened and read in full (line count from `wc -l`). Paths relative to `D:\Ewan-Laravel\Ewan-Laravel`.

**Routes & bootstrap:** 
`routes/api.php` (165) · `routes/api/dashboard.php` (176) · `routes/api/v2/dashboard.php` (29) · `routes/web.php` (36) · `routes/dashboard/web.php` (72) · `app/Providers/RouteServiceProvider.php` (97) · `app/Http/Kernel.php` (82) · `app/Exceptions/Handler.php` (110) · 

**Middleware:** 
`app/Http/Middleware/AdminMiddleware.php` (54) · `app/Http/Middleware/Authenticate.php` (24) · `app/Http/Middleware/ClientMiddleware.php` (27) · `app/Http/Middleware/EncryptCookies.php` (17) · `app/Http/Middleware/HttpsProtocol.php` (29) · `app/Http/Middleware/LogingActionMiddleware.php` (32) · `app/Http/Middleware/PreventRequestsDuringMaintenance.php` (17) · `app/Http/Middleware/ProviderMiddleware.php` (27) · `app/Http/Middleware/RedirectIfAuthenticated.php` (36) · `app/Http/Middleware/TrimStrings.php` (19) · `app/Http/Middleware/TrustHosts.php` (20) · `app/Http/Middleware/TrustProxies.php` (23) · `app/Http/Middleware/UserMiddleware.php` (27) · `app/Http/Middleware/VerifyCsrfToken.php` (17) · `app/Http/Middleware/setLocale.php` (21) · 

**Helpers / rules / services / notifications / observers:** 
`app/Http/helpers.php` (659) · `app/Rules/PhoneNumberByCountry.php` (60) · `app/Services/ProductVerificationService.php` (714) · `app/Notifications/ManagementNotification.php` (61) · `app/Notifications/Product/ProductVerificationApprovedNotification.php` (74) · `app/Notifications/Product/ProductVerificationRejectedNotification.php` (74) · `app/Observers/AboutObserver.php` (48) · `app/Observers/CategoryObserver.php` (43) · `app/Observers/ColorObserver.php` (42) · `app/Observers/CountryObserver.php` (59) · `app/Observers/CouponObserver.php` (43) · `app/Observers/PrivacyObserver.php` (48) · `app/Observers/ProductObserver.php` (76) · `app/Observers/ProviderObserver.php` (43) · `app/Observers/ProviderProductRateObserver.php` (26) · `app/Observers/ReturnOrderObserver.php` (36) · `app/Observers/SliderObserver.php` (48) · `app/Observers/TermObserver.php` (48) · `app/Observers/UserObserver.php` (88) · 

**Config & translations:** 
`config/auth.php` (117) · `config/jwt.php` (304) · `config/translatable.php` (145) · `config/trackable_product_fields.php` (113) · `resources/lang/ar/dashboard.php` (684) · `resources/lang/en/dashboard.php` (140) · `resources/lang/ar/api.php` (121) · `resources/lang/en/api.php` (123) · `resources/lang/ar/pagination.php` (17) · `resources/lang/en/pagination.php` (19) · `database/seeders/DatabaseSeeder.php` (33) · 

**Controllers (base + dashboard v1/v2 + shared Help/User, the latter unrouted):** 
`app/Http/Controllers/Controller.php` (13) · `app/Http/Controllers/Api/Dashboard/About/AboutController.php` (89) · `app/Http/Controllers/Api/Dashboard/Auth/AuthController.php` (47) · `app/Http/Controllers/Api/Dashboard/Category/CategoryController.php` (160) · `app/Http/Controllers/Api/Dashboard/City/CityController.php` (125) · `app/Http/Controllers/Api/Dashboard/Client/ClientController.php` (145) · `app/Http/Controllers/Api/Dashboard/Color/ColorController.php` (90) · `app/Http/Controllers/Api/Dashboard/Country/CountryController.php` (114) · `app/Http/Controllers/Api/Dashboard/Coupon/CouponController.php` (90) · `app/Http/Controllers/Api/Dashboard/District/DistrictController.php` (93) · `app/Http/Controllers/Api/Dashboard/Feature/FeatureController.php` (138) · `app/Http/Controllers/Api/Dashboard/Home/HomeController.php` (157) · `app/Http/Controllers/Api/Dashboard/Manager/ManagerController.php` (266) · `app/Http/Controllers/Api/Dashboard/Notification/NotificationController.php` (118) · `app/Http/Controllers/Api/Dashboard/Order/OrderController.php` (59) · `app/Http/Controllers/Api/Dashboard/Order/ReturnOrderController.php` (48) · `app/Http/Controllers/Api/Dashboard/Permission/PermissionCategoryController.php` (55) · `app/Http/Controllers/Api/Dashboard/Permission/PermissionController.php` (68) · `app/Http/Controllers/Api/Dashboard/Permission/PermissionLabelController.php` (53) · `app/Http/Controllers/Api/Dashboard/Privacy/PrivacyController.php` (85) · `app/Http/Controllers/Api/Dashboard/Product/ProductController.php` (312) · `app/Http/Controllers/Api/Dashboard/Profile/ProfileController.php` (70) · `app/Http/Controllers/Api/Dashboard/Provider/ProviderController.php` (296) · `app/Http/Controllers/Api/Dashboard/Rate/RateController.php` (56) · `app/Http/Controllers/Api/Dashboard/RateTitle/RateTitleController.php` (85) · `app/Http/Controllers/Api/Dashboard/RejectReason/RejectReasonController.php` (80) · `app/Http/Controllers/Api/Dashboard/Role/RoleController.php` (58) · `app/Http/Controllers/Api/Dashboard/Setting/SettingController.php` (56) · `app/Http/Controllers/Api/Dashboard/Size/SizeController.php` (116) · `app/Http/Controllers/Api/Dashboard/Slider/SliderController.php` (97) · `app/Http/Controllers/Api/Dashboard/Term/TermController.php` (85) · `app/Http/Controllers/Api/Dashboard/User/UserController.php` (19) · `app/Http/Controllers/Api/Dashboard/Wallet/WalletController.php` (76) · `app/Http/Controllers/Api/Dashboard/Wallet/WithdrawalController.php` (111) · `app/Http/Controllers/Api/V2/Dashboard/Product/ProductController.php` (474) · `app/Http/Controllers/Api/V2/Dashboard/Product/ProductVerificationController.php` (179) · `app/Http/Controllers/Api/V2/Dashboard/Slider/SliderController.php` (111) · `app/Http/Controllers/Api/Help/CityController.php` (23) · `app/Http/Controllers/Api/Help/CountryController.php` (29) · `app/Http/Controllers/Api/Help/HelpController.php` (19) · `app/Http/Controllers/Api/Help/HomeController.php` (123) · `app/Http/Controllers/Api/User/AuthController.php` (317) · `app/Http/Controllers/Api/User/ChatController.php` (157) · `app/Http/Controllers/Api/User/NotificationController.php` (46) · `app/Http/Controllers/Api/User/UserController.php` (94) · 

**Form requests:** 
`app/Http/Requests/Api/ApiMasterRequest.php` (29) · `app/Http/Requests/Api/Dashboard/About/AboutRequest.php` (41) · `app/Http/Requests/Api/Dashboard/Auth/LoginRequest.php` (37) · `app/Http/Requests/Api/Dashboard/Category/CategoryRequest.php` (69) · `app/Http/Requests/Api/Dashboard/City/CityRequest.php` (50) · `app/Http/Requests/Api/Dashboard/Client/ClientRequest.php` (90) · `app/Http/Requests/Api/Dashboard/Color/ColorRequest.php` (40) · `app/Http/Requests/Api/Dashboard/Country/CountryRequest.php` (60) · `app/Http/Requests/Api/Dashboard/Coupon/CouponRequest.php` (65) · `app/Http/Requests/Api/Dashboard/District/DistrictRequest.php` (45) · `app/Http/Requests/Api/Dashboard/Feature/FeatureRequest.php` (44) · `app/Http/Requests/Api/Dashboard/Manager/ActiveManagerRequest.php` (35) · `app/Http/Requests/Api/Dashboard/Manager/ManagerRequest.php` (72) · `app/Http/Requests/Api/Dashboard/Notification/NotificationRequest.php` (34) · `app/Http/Requests/Api/Dashboard/Permission/PermissionCategoryRequest.php` (37) · `app/Http/Requests/Api/Dashboard/Permission/PermissionLabelRequest.php` (35) · `app/Http/Requests/Api/Dashboard/Permission/PermissionRequest.php` (43) · `app/Http/Requests/Api/Dashboard/Permission/SinglePermissionRequest.php` (39) · `app/Http/Requests/Api/Dashboard/Privacy/PrivacyRequest.php` (39) · `app/Http/Requests/Api/Dashboard/Product/ProductRequest.php` (156) · `app/Http/Requests/Api/Dashboard/Product/UpdateQuantityRequest.php` (30) · `app/Http/Requests/Api/Dashboard/Profile/ChangePasswordRequest.php` (43) · `app/Http/Requests/Api/Dashboard/Profile/ProfileRequest.php` (61) · `app/Http/Requests/Api/Dashboard/Provider/ProviderRequest.php` (112) · `app/Http/Requests/Api/Dashboard/RateTitle/RateTitleRequest.php` (37) · `app/Http/Requests/Api/Dashboard/RejectReason/RejectReasonRequest.php` (41) · `app/Http/Requests/Api/Dashboard/Role/RoleRequest.php` (35) · `app/Http/Requests/Api/Dashboard/Setting/SettingRequest.php` (48) · `app/Http/Requests/Api/Dashboard/Size/SizeRequest.php` (42) · `app/Http/Requests/Api/Dashboard/Slider/SliderRequest.php` (51) · `app/Http/Requests/Api/Dashboard/Term/TermRequest.php` (39) · `app/Http/Requests/Api/Dashboard/Wallet/WalletChargeRequest.php` (32) · `app/Http/Requests/Api/Dashboard/Wallet/WithdrawalRequest.php` (32) · `app/Http/Requests/Api/V2/Dashboard/Product/ProductRequest.php` (185) · `app/Http/Requests/Api/V2/Dashboard/Product/UpdateQuantityRequest.php` (31) · 

**Resources (dashboard + every nested cross-namespace resource reached from them):** 
`app/Http/Resources/Api/Dashboard/About/AboutResource.php` (30) · `app/Http/Resources/Api/Dashboard/About/SimpleAboutResource.php` (27) · `app/Http/Resources/Api/Dashboard/Admin/AdminResource.php` (37) · `app/Http/Resources/Api/Dashboard/Admin/PermissionResource.php` (25) · `app/Http/Resources/Api/Dashboard/Admin/Sidebare.php` (28) · `app/Http/Resources/Api/Dashboard/Auth/AdminResource.php` (29) · `app/Http/Resources/Api/Dashboard/Category/CategoryResource.php` (47) · `app/Http/Resources/Api/Dashboard/Category/CategoryWithAllChildrenResource.php` (28) · `app/Http/Resources/Api/Dashboard/Category/SimpleCategoryResource.php` (46) · `app/Http/Resources/Api/Dashboard/City/CityResource.php` (36) · `app/Http/Resources/Api/Dashboard/City/SimpleCityResource.php` (28) · `app/Http/Resources/Api/Dashboard/Client/ClientResource.php` (32) · `app/Http/Resources/Api/Dashboard/Client/SimpleClientResource.php` (31) · `app/Http/Resources/Api/Dashboard/Color/ColorResource.php` (30) · `app/Http/Resources/Api/Dashboard/Color/SimpleColorResource.php` (25) · `app/Http/Resources/Api/Dashboard/Country/CountryResource.php` (37) · `app/Http/Resources/Api/Dashboard/Country/SimpleCountryResource.php` (31) · `app/Http/Resources/Api/Dashboard/Coupon/CouponCategoryResource.php` (22) · `app/Http/Resources/Api/Dashboard/Coupon/CouponProductDetailResource.php` (30) · `app/Http/Resources/Api/Dashboard/Coupon/CouponProductResource.php` (29) · `app/Http/Resources/Api/Dashboard/Coupon/CouponResource.php` (59) · `app/Http/Resources/Api/Dashboard/Coupon/SimpleCouponResource.php` (36) · `app/Http/Resources/Api/Dashboard/District/DistrictResource.php` (34) · `app/Http/Resources/Api/Dashboard/District/SimpleDistrictResource.php` (29) · `app/Http/Resources/Api/Dashboard/Feature/FeatureResource.php` (31) · `app/Http/Resources/Api/Dashboard/Feature/FeatureValueResource.php` (26) · `app/Http/Resources/Api/Dashboard/Feature/SimpleFeatureResource.php` (27) · `app/Http/Resources/Api/Dashboard/Notification/NotificationResource.php` (35) · `app/Http/Resources/Api/Dashboard/Order/OrderItemResource.php` (29) · `app/Http/Resources/Api/Dashboard/Order/OrderPriceResource.php` (32) · `app/Http/Resources/Api/Dashboard/Order/OrderResource.php` (89) · `app/Http/Resources/Api/Dashboard/Permission/PermissionCategoryResource.php` (30) · `app/Http/Resources/Api/Dashboard/Permission/PermissionCategoryWithPermissionResource.php` (32) · `app/Http/Resources/Api/Dashboard/Permission/PermissionLabelResource.php` (28) · `app/Http/Resources/Api/Dashboard/Permission/PermissionResource.php` (32) · `app/Http/Resources/Api/Dashboard/Permission/PermissionsByCategoryResource.php` (29) · `app/Http/Resources/Api/Dashboard/Privacy/PrivacyResource.php` (33) · `app/Http/Resources/Api/Dashboard/Privacy/SimplePrivacyResource.php` (27) · `app/Http/Resources/Api/Dashboard/Product/FeatureResource.php` (29) · `app/Http/Resources/Api/Dashboard/Product/ProductDetailMediaResource.php` (22) · `app/Http/Resources/Api/Dashboard/Product/ProductDetailResource.php` (33) · `app/Http/Resources/Api/Dashboard/Product/ProductMediaResource.php` (22) · `app/Http/Resources/Api/Dashboard/Product/ProductResource.php` (61) · `app/Http/Resources/Api/Dashboard/Product/SimpleProductResource.php` (54) · `app/Http/Resources/Api/Dashboard/Provider/ProviderCategoryResource.php` (41) · `app/Http/Resources/Api/Dashboard/Provider/ProviderResource.php` (50) · `app/Http/Resources/Api/Dashboard/Provider/ProviderSubCategoryResource.php` (0) · `app/Http/Resources/Api/Dashboard/Provider/SimpleProviderResource.php` (31) · `app/Http/Resources/Api/Dashboard/Provider/StoreDataResource.php` (45) · `app/Http/Resources/Api/Dashboard/Rate/ProviderProductRateResource.php` (38) · `app/Http/Resources/Api/Dashboard/RateTitle/RateTitleResource.php` (28) · `app/Http/Resources/Api/Dashboard/RejectReason/RejectReasonResource.php` (32) · `app/Http/Resources/Api/Dashboard/Role/RoleResource.php` (24) · `app/Http/Resources/Api/Dashboard/Role/TranslatedRoleResource.php` (27) · `app/Http/Resources/Api/Dashboard/Setting/SettingResource.php` (23) · `app/Http/Resources/Api/Dashboard/Size/SimpleSizeResource.php` (27) · `app/Http/Resources/Api/Dashboard/Size/SizeResource.php` (30) · `app/Http/Resources/Api/Dashboard/Slider/SimpleSliderResource.php` (35) · `app/Http/Resources/Api/Dashboard/Slider/SliderResource.php` (44) · `app/Http/Resources/Api/Dashboard/Statistics/StatisticsResource.php` (26) · `app/Http/Resources/Api/Dashboard/Term/SimpleTermResource.php` (28) · `app/Http/Resources/Api/Dashboard/Term/TermResource.php` (33) · `app/Http/Resources/Api/Dashboard/Wallet/WalletTransactionResource.php` (32) · `app/Http/Resources/Api/Dashboard/Wallet/WithdrawalResource.php` (37) · `app/Http/Resources/Api/Client/Order/OrderResource.php` (115) · `app/Http/Resources/Api/Client/Order/OrderPriceResource.php` (33) · `app/Http/Resources/Api/Client/Order/OrderItemResource.php` (34) · `app/Http/Resources/Api/Client/Order/ReturnOrderItemResource.php` (27) · `app/Http/Resources/Api/Client/Order/SimpleOrderResource.php` (39) · `app/Http/Resources/Api/Client/Address/AddressResource.php` (34) · `app/Http/Resources/Api/Client/Product/SimpleProductDetailResource.php` (37) · `app/Http/Resources/Api/Client/Product/ProductMediaResource.php` (33) · `app/Http/Resources/Api/Client/Product/ProviderProductDetailResource.php` (41) · `app/Http/Resources/Api/Client/Help/CityResource.php` (22) · `app/Http/Resources/Api/Client/Help/CountryResource.php` (25) · `app/Http/Resources/Api/Client/Help/ColorResource.php` (24) · `app/Http/Resources/Api/Client/Help/SizeResource.php` (23) · `app/Http/Resources/Api/Client/Help/ProviderCategoryResource.php` (39) · `app/Http/Resources/Api/Client/Help/ProviderSubCategoryResource.php` (31) · `app/Http/Resources/Api/Client/Help/FeatureResource.php` (24) · `app/Http/Resources/Api/Client/Help/CategoryResource.php` (29) · `app/Http/Resources/Api/Client/User/SimpleUserResource.php` (32) · `app/Http/Resources/Api/Client/User/SimpleProviderResource.php` (26) · `app/Http/Resources/Api/Client/Rate/RateTitleResource.php` (23) · `app/Http/Resources/Api/Client/Rate/ProviderProductRateResource.php` (36) · `app/Http/Resources/Api/Provider/Order/OrderResource.php` (118) · `app/Http/Resources/Api/Provider/Order/OrderPriceResource.php` (33) · `app/Http/Resources/Api/Provider/Order/OrderItemResource.php` (30) · `app/Http/Resources/Api/Provider/Order/ReturnOrderResource.php` (30) · `app/Http/Resources/Api/Provider/Order/ReturnOrderItemResource.php` (27) · `app/Http/Resources/Api/Provider/Product/SimpleProductResource.php` (38) · `app/Http/Resources/Api/Provider/Product/ProviderProductDetailResource.php` (103) · `app/Http/Resources/Api/Provider/Product/CategoryResource.php` (31) · `app/Http/Resources/Api/Provider/Help/ProductDetailResource.php` (29) · `app/Http/Resources/Api/Provider/Help/ProductMediaResource.php` (33) · `app/Http/Resources/Api/Provider/Help/ProductDetailMediaResource.php` (22) · `app/Http/Resources/Api/Provider/Help/ColorResource.php` (24) · `app/Http/Resources/Api/Provider/Help/SizeResource.php` (23) · 

**Models:** 
`app/Models/About.php` (45) · `app/Models/AboutTranslation.php` (12) · `app/Models/Address.php` (26) · `app/Models/AppMedia.php` (15) · `app/Models/Cart.php` (30) · `app/Models/CartProduct.php` (31) · `app/Models/Category.php` (74) · `app/Models/CategoryFeature.php` (11) · `app/Models/CategoryProduct.php` (27) · `app/Models/CategorySize.php` (11) · `app/Models/CategoryTranslation.php` (12) · `app/Models/City.php` (71) · `app/Models/CityTranslation.php` (11) · `app/Models/Color.php` (35) · `app/Models/ColorTranslation.php` (12) · `app/Models/Contact.php` (112) · `app/Models/Country.php` (81) · `app/Models/CountryTranslation.php` (11) · `app/Models/Coupon.php` (36) · `app/Models/Device.php` (15) · `app/Models/District.php` (56) · `app/Models/DistrictTranslation.php` (12) · `app/Models/FavouriteProduct.php` (16) · `app/Models/Feature.php` (26) · `app/Models/FeatureTranslation.php` (13) · `app/Models/FeatureValue.php` (21) · `app/Models/FeatureValueTranslation.php` (13) · `app/Models/LogingAction.php` (20) · `app/Models/LogingActionTranslation.php` (10) · `app/Models/Order.php` (45) · `app/Models/OrderCoupon.php` (27) · `app/Models/OrderItem.php` (19) · `app/Models/OrderPrice.php` (15) · `app/Models/Permission.php` (25) · `app/Models/PermissionCategory.php` (25) · `app/Models/PermissionCategoryTranslation.php` (14) · `app/Models/PermissionLabel.php` (16) · `app/Models/PermissionLabelTranslation.php` (13) · `app/Models/PermissionTranslation.php` (13) · `app/Models/Privacy.php` (45) · `app/Models/PrivacyTranslation.php` (12) · `app/Models/Product.php` (181) · `app/Models/ProductDetail.php` (92) · `app/Models/ProductMedia.php` (17) · `app/Models/ProductTranslation.php` (12) · `app/Models/Profile.php` (33) · `app/Models/Provider.php` (64) · `app/Models/ProviderCategory.php` (21) · `app/Models/ProviderProduct.php` (41) · `app/Models/ProviderProductDetail.php` (49) · `app/Models/ProviderProductRate.php` (71) · `app/Models/RateTitle.php` (17) · `app/Models/RateTitleTranslation.php` (14) · `app/Models/RejectReason.php` (20) · `app/Models/RejectReasonTranslation.php` (12) · `app/Models/ReturnOrder.php` (57) · `app/Models/ReturnOrderItem.php` (26) · `app/Models/Role.php` (25) · `app/Models/RoleTranslation.php` (11) · `app/Models/Search.php` (15) · `app/Models/Setting.php` (10) · `app/Models/Size.php` (25) · `app/Models/SizeTranslation.php` (12) · `app/Models/Slider.php` (59) · `app/Models/SliderTranslation.php` (12) · `app/Models/SocialLogin.php` (12) · `app/Models/Term.php` (46) · `app/Models/TermTranslation.php` (12) · `app/Models/UpdatePhone.php` (11) · `app/Models/User.php` (269) · `app/Models/wallet.php` (11) · `app/Models/walletTransaction.php` (37) · `app/Models/withdrawal.php` (16) · 

**Consulted by targeted grep only (not read in full):** `composer.json` (laravel/framework v8.83.29, tymon/jwt-auth dev-develop, astrotomic/laravel-translatable v11.12.1 from composer.lock; `files` autoload of helpers.php) · `app/Providers/EventServiceProvider.php` (listeners) · `config/app.php` (locale ar, fallback en, timezone Asia/Riyadh) · `config/database.php` (mysql strict=false) · `config/filesystems.php` / `config/logging.php` / `config/cache.php` (defaults) · `.env` (APP_DEBUG, FILESYSTEM_DRIVER=public, CACHE_DRIVER=file) · `resources/lang/{ar,en}/validation.php` (messages observed via probe).

**Migrations consulted (FK/cascade + abouts):** 
`database/migrations/2020_02_05_171157_create_profiles_table.php` (49) · `database/migrations/2022_12_27_090238_create_providers_table.php` (53) · `database/migrations/2022_12_27_103331_create_provider_categories_table.php` (42) · `database/migrations/2023_01_16_131156_create_wallets_table.php` (33) · `database/migrations/2023_02_19_132702_create_orders_table.php` (54) · `database/migrations/2024_01_21_131243_create_category_provider_table.php` (32) · 

**Live schema:** `information_schema.columns` of 60 tables in the local MySQL `ewan` database (users, profiles, providers, roles, permission_*, settings, sliders, coupons, withdrawals, wallets, wallet_transactions, notifications, categories & all *_translations, products, product_details, product_media, provider_products, provider_product_details, app_media, category_provider, provider_categories, category_products, category_sizes, category_features, orders, order_prices, return_orders, provider_product_rates, devices, …).

**Vue admin (contract cross-check only):** `D:\Ewan-Vue-Admin\Ewan-Vue-Admin\src\plugins\axios.ts` (59) · `src\plugins\api.ts` (49) · `.env` · grep of all `axios/apiV1/apiV2` call sites and `_method` usages.

**Not read (out of scope):** `routes/api/client.php`, `routes/api/provider.php`, `routes/api/v2/{client,provider}.php` and their controllers (covered by the client/provider analyses), `app/Http/Requests/Dashboard/**` (Blade-era requests, not used by any API route — verified by grep), Blade views.
