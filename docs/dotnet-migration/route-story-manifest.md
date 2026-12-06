# Route → story manifest

Generated from `php artisan route:list --json` on the analysed Laravel code (identical application code to `origin/release`). One row per Laravel route; the .NET route-table gate (D23) and story sizing (§6.1) are checked against this file. Approved additions are listed in `approved-route-additions.md`, not here.

| Story | Routes |
|---|---|
| S-016 | 9 |
| S-017 | 10 |
| S-018 | 7 |
| S-019 | 15 |
| S-020 | 13 |
| S-021 | 7 |
| S-022 | 16 |
| S-023 | 12 |
| S-024 | 7 |
| S-025 | 11 |
| S-026 | 9 |
| S-027 | 15 |
| S-028 | 10 |
| S-029 | 11 |
| S-030 | 16 |
| S-031 | 12 |
| S-032 | 12 |
| S-033 | 10 |
| S-034 | 14 |
| S-035 | 10 |
| S-036 | 14 |
| S-037 | 10 |
| S-038 | 4 |
| S-039 | 14 |
| S-040 | 4 |
| S-041 | 6 |
| S-042 | 7 |
| S-043 | 2 |
| S-044 | 4 |
| S-045 | 7 |
| S-046 | 3 |
| S-047 | 7 |
| S-048 | 8 |
| S-049 | 10 |
| S-050 | 6 |
| S-051 | 9 |
| S-052 | 6 |
| S-053 | 3 |
| S-054 | 12 |
| **Total** | **362** |

| Story | Method | URI | Laravel action |
|---|---|---|---|
| S-016 | DELETE | `/api/dashboard/countries/{country}` | `Api/Dashboard/Country/CountryController@destroy` |
| S-016 | GET|HEAD | `/api/client/countries` | `Api/Client/Help/CountryController@index` |
| S-016 | GET|HEAD | `/api/dashboard/countries` | `Api/Dashboard/Country/CountryController@index` |
| S-016 | GET|HEAD | `/api/dashboard/countries/{country}` | `Api/Dashboard/Country/CountryController@show` |
| S-016 | GET|HEAD | `/api/dashboard/countries_without_pagination` | `Api/Dashboard/Country/CountryController@getCountriesWithoutPagination` |
| S-016 | GET|HEAD | `/api/dashboard/country/{country}/cities` | `Api/Dashboard/Country/CountryController@getCities` |
| S-016 | GET|HEAD | `/api/provider/countries` | `Api/Provider/Help/CountryController@index` |
| S-016 | POST | `/api/dashboard/countries` | `Api/Dashboard/Country/CountryController@store` |
| S-016 | PUT|PATCH | `/api/dashboard/countries/{country}` | `Api/Dashboard/Country/CountryController@update` |
| S-017 | DELETE | `/api/dashboard/cities/{city}` | `Api/Dashboard/City/CityController@destroy` |
| S-017 | GET|HEAD | `/api/client/all_cities` | `Api/Client/Help/CityController@all_cities` |
| S-017 | GET|HEAD | `/api/client/country/{country_id}/cities` | `Api/Client/Help/CityController@index` |
| S-017 | GET|HEAD | `/api/dashboard/cities` | `Api/Dashboard/City/CityController@index` |
| S-017 | GET|HEAD | `/api/dashboard/cities/{city}` | `Api/Dashboard/City/CityController@show` |
| S-017 | GET|HEAD | `/api/dashboard/cities_without_pagination` | `Api/Dashboard/City/CityController@getCitiesWithoutPagination` |
| S-017 | GET|HEAD | `/api/dashboard/city/{city}/districts` | `Api/Dashboard/City/CityController@getDistricts` |
| S-017 | GET|HEAD | `/api/provider/country/{country_id}/cities` | `Api/Provider/Help/CityController@index` |
| S-017 | POST | `/api/dashboard/cities` | `Api/Dashboard/City/CityController@store` |
| S-017 | PUT|PATCH | `/api/dashboard/cities/{city}` | `Api/Dashboard/City/CityController@update` |
| S-018 | DELETE | `/api/dashboard/districts/{district}` | `Api/Dashboard/District/DistrictController@destroy` |
| S-018 | GET|HEAD | `/api/dashboard/districts` | `Api/Dashboard/District/DistrictController@index` |
| S-018 | GET|HEAD | `/api/dashboard/districts/{district}` | `Api/Dashboard/District/DistrictController@show` |
| S-018 | GET|HEAD | `/api/dashboard/districts_without_pagination` | `Api/Dashboard/District/DistrictController@getDistrictsWithoutPagination` |
| S-018 | GET|HEAD | `/api/provider/city/{city_id}/districts` | `Api/Provider/Help/DistrictController@index` |
| S-018 | POST | `/api/dashboard/districts` | `Api/Dashboard/District/DistrictController@store` |
| S-018 | PUT|PATCH | `/api/dashboard/districts/{district}` | `Api/Dashboard/District/DistrictController@update` |
| S-019 | DELETE | `/api/dashboard/about/{about}` | `Api/Dashboard/About/AboutController@destroy` |
| S-019 | DELETE | `/api/dashboard/privacy/{privacy}` | `Api/Dashboard/Privacy/PrivacyController@destroy` |
| S-019 | DELETE | `/api/dashboard/terms/{term}` | `Api/Dashboard/Term/TermController@destroy` |
| S-019 | GET|HEAD | `/api/dashboard/about` | `Api/Dashboard/About/AboutController@index` |
| S-019 | GET|HEAD | `/api/dashboard/about/{about}` | `Api/Dashboard/About/AboutController@show` |
| S-019 | GET|HEAD | `/api/dashboard/privacy` | `Api/Dashboard/Privacy/PrivacyController@index` |
| S-019 | GET|HEAD | `/api/dashboard/privacy/{privacy}` | `Api/Dashboard/Privacy/PrivacyController@show` |
| S-019 | GET|HEAD | `/api/dashboard/terms` | `Api/Dashboard/Term/TermController@index` |
| S-019 | GET|HEAD | `/api/dashboard/terms/{term}` | `Api/Dashboard/Term/TermController@show` |
| S-019 | POST | `/api/dashboard/about` | `Api/Dashboard/About/AboutController@store` |
| S-019 | POST | `/api/dashboard/privacy` | `Api/Dashboard/Privacy/PrivacyController@store` |
| S-019 | POST | `/api/dashboard/terms` | `Api/Dashboard/Term/TermController@store` |
| S-019 | PUT|PATCH | `/api/dashboard/about/{about}` | `Api/Dashboard/About/AboutController@update` |
| S-019 | PUT|PATCH | `/api/dashboard/privacy/{privacy}` | `Api/Dashboard/Privacy/PrivacyController@update` |
| S-019 | PUT|PATCH | `/api/dashboard/terms/{term}` | `Api/Dashboard/Term/TermController@update` |
| S-020 | GET|HEAD | `/api/client/about` | `Api/Client/Help/SettingController@getAbout` |
| S-020 | GET|HEAD | `/api/client/contact` | `Api/Client/Help/SettingController@getContact` |
| S-020 | GET|HEAD | `/api/client/policy` | `Api/Client/Help/SettingController@getPrivacy` |
| S-020 | GET|HEAD | `/api/client/return_policy` | `Api/Client/Help/SettingController@getReturnPolicy` |
| S-020 | GET|HEAD | `/api/client/terms` | `Api/Client/Help/SettingController@getTerms` |
| S-020 | GET|HEAD | `/api/dashboard/settings` | `Api/Dashboard/Setting/SettingController@index` |
| S-020 | GET|HEAD | `/api/provider/about` | `Api/Provider/Help/SettingController@getAbout` |
| S-020 | GET|HEAD | `/api/provider/contact` | `Api/Provider/Help/SettingController@getContact` |
| S-020 | GET|HEAD | `/api/provider/policy` | `Api/Provider/Help/SettingController@getPrivacy` |
| S-020 | GET|HEAD | `/api/provider/terms` | `Api/Provider/Help/SettingController@getTerms` |
| S-020 | POST | `/api/client/contact` | `Api/Client/Help/SettingController@contact` |
| S-020 | POST | `/api/dashboard/settings` | `Api/Dashboard/Setting/SettingController@store` |
| S-020 | POST | `/api/provider/contact` | `Api/Provider/Help/SettingController@contact` |
| S-021 | DELETE | `/api/dashboard/slider/{slider}` | `Api/Dashboard/Slider/SliderController@destroy` |
| S-021 | GET|HEAD | `/api/dashboard/slider` | `Api/Dashboard/Slider/SliderController@index` |
| S-021 | GET|HEAD | `/api/dashboard/slider/{slider}` | `Api/Dashboard/Slider/SliderController@show` |
| S-021 | POST | `/api/dashboard/slider` | `Api/Dashboard/Slider/SliderController@store` |
| S-021 | POST | `/api/v2/dashboard/slider` | `Api/V2/Dashboard/Slider/SliderController@store` |
| S-021 | PUT | `/api/v2/dashboard/slider/{id}` | `Api/V2/Dashboard/Slider/SliderController@update` |
| S-021 | PUT|PATCH | `/api/dashboard/slider/{slider}` | `Api/Dashboard/Slider/SliderController@update` |
| S-022 | DELETE | `/api/dashboard/category/{category}` | `Api/Dashboard/Category/CategoryController@destroy` |
| S-022 | GET|HEAD | `/api/client/main_category` | `Api/Client/Help/CategoryController@index` |
| S-022 | GET|HEAD | `/api/client/provider_categories/{provider_id}` | `Api/Client/Help/CategoryController@providerCategories` |
| S-022 | GET|HEAD | `/api/dashboard/category` | `Api/Dashboard/Category/CategoryController@index` |
| S-022 | GET|HEAD | `/api/dashboard/category/{category}` | `Api/Dashboard/Category/CategoryController@show` |
| S-022 | GET|HEAD | `/api/dashboard/category/{id}/get_root` | `Api/Dashboard/Category/CategoryController@getRoot` |
| S-022 | GET|HEAD | `/api/dashboard/category_tree` | `Api/Dashboard/Category/CategoryController@categoryTree` |
| S-022 | GET|HEAD | `/api/dashboard/get_all_category` | `Api/Dashboard/Category/CategoryController@getAllCategory` |
| S-022 | GET|HEAD | `/api/dashboard/get_all_main_category` | `Api/Dashboard/Category/CategoryController@getAllMainCategory` |
| S-022 | GET|HEAD | `/api/dashboard/get_categories_features` | `Api/Dashboard/Category/CategoryController@getCategoriesFeatures` |
| S-022 | GET|HEAD | `/api/provider/categories/{category_id?}` | `Api/Provider/Help/CategoryController@index` |
| S-022 | GET|HEAD | `/api/provider/provider/categories` | `Api/Provider/Help/CategoryController@providerAvailableCategories` |
| S-022 | GET|HEAD | `/api/provider/provider/categories/{category_id}` | `Api/Provider/Help/CategoryController@subcategory` |
| S-022 | GET|HEAD | `/api/provider/provider_clients` | `Api/Provider/Help/CategoryController@provider_clients` |
| S-022 | POST | `/api/dashboard/category` | `Api/Dashboard/Category/CategoryController@store` |
| S-022 | PUT|PATCH | `/api/dashboard/category/{category}` | `Api/Dashboard/Category/CategoryController@update` |
| S-023 | DELETE | `/api/dashboard/color/{color}` | `Api/Dashboard/Color/ColorController@destroy` |
| S-023 | DELETE | `/api/dashboard/size/{size}` | `Api/Dashboard/Size/SizeController@destroy` |
| S-023 | GET|HEAD | `/api/dashboard/color` | `Api/Dashboard/Color/ColorController@index` |
| S-023 | GET|HEAD | `/api/dashboard/color/{color}` | `Api/Dashboard/Color/ColorController@show` |
| S-023 | GET|HEAD | `/api/dashboard/colors_without_pagination` | `Api/Dashboard/Color/ColorController@getColorsWithoutPagination` |
| S-023 | GET|HEAD | `/api/dashboard/size` | `Api/Dashboard/Size/SizeController@index` |
| S-023 | GET|HEAD | `/api/dashboard/size/{size}` | `Api/Dashboard/Size/SizeController@show` |
| S-023 | GET|HEAD | `/api/dashboard/sizes_without_pagination` | `Api/Dashboard/Size/SizeController@getSizesWithoutPagination` |
| S-023 | POST | `/api/dashboard/color` | `Api/Dashboard/Color/ColorController@store` |
| S-023 | POST | `/api/dashboard/size` | `Api/Dashboard/Size/SizeController@store` |
| S-023 | PUT|PATCH | `/api/dashboard/color/{color}` | `Api/Dashboard/Color/ColorController@update` |
| S-023 | PUT|PATCH | `/api/dashboard/size/{size}` | `Api/Dashboard/Size/SizeController@update` |
| S-024 | DELETE | `/api/dashboard/feature/{feature}` | `Api/Dashboard/Feature/FeatureController@destroy` |
| S-024 | DELETE | `/api/dashboard/feature/{feature}/values/{value}` | `Api/Dashboard/Feature/FeatureController@deleteValue` |
| S-024 | GET|HEAD | `/api/dashboard/feature` | `Api/Dashboard/Feature/FeatureController@index` |
| S-024 | GET|HEAD | `/api/dashboard/feature/{feature}` | `Api/Dashboard/Feature/FeatureController@show` |
| S-024 | POST | `/api/dashboard/feature` | `Api/Dashboard/Feature/FeatureController@store` |
| S-024 | POST | `/api/dashboard/feature/{feature}/values` | `Api/Dashboard/Feature/FeatureController@addValueToFeature` |
| S-024 | PUT|PATCH | `/api/dashboard/feature/{feature}` | `Api/Dashboard/Feature/FeatureController@update` |
| S-025 | DELETE | `/api/dashboard/rate_titles/{rate_title}` | `Api/Dashboard/RateTitle/RateTitleController@destroy` |
| S-025 | DELETE | `/api/dashboard/reject_reason/{reject_reason}` | `Api/Dashboard/RejectReason/RejectReasonController@destroy` |
| S-025 | GET|HEAD | `/api/dashboard/all_reject_reason` | `Api/Dashboard/RejectReason/RejectReasonController@all_reason` |
| S-025 | GET|HEAD | `/api/dashboard/rate_titles` | `Api/Dashboard/RateTitle/RateTitleController@index` |
| S-025 | GET|HEAD | `/api/dashboard/rate_titles/{rate_title}` | `Api/Dashboard/RateTitle/RateTitleController@show` |
| S-025 | GET|HEAD | `/api/dashboard/reject_reason` | `Api/Dashboard/RejectReason/RejectReasonController@index` |
| S-025 | GET|HEAD | `/api/dashboard/reject_reason/{reject_reason}` | `Api/Dashboard/RejectReason/RejectReasonController@show` |
| S-025 | POST | `/api/dashboard/rate_titles` | `Api/Dashboard/RateTitle/RateTitleController@store` |
| S-025 | POST | `/api/dashboard/reject_reason` | `Api/Dashboard/RejectReason/RejectReasonController@store` |
| S-025 | PUT|PATCH | `/api/dashboard/rate_titles/{rate_title}` | `Api/Dashboard/RateTitle/RateTitleController@update` |
| S-025 | PUT|PATCH | `/api/dashboard/reject_reason/{reject_reason}` | `Api/Dashboard/RejectReason/RejectReasonController@update` |
| S-026 | POST | `/api/client/check_code` | `Api/Client/Auth/AuthController@checkCode` |
| S-026 | POST | `/api/client/edit_number` | `Api/Client/Auth/AuthController@editNumber` |
| S-026 | POST | `/api/client/forgot_password` | `Api/Client/Auth/AuthController@forgotPassword` |
| S-026 | POST | `/api/client/login` | `Api/Client/Auth/AuthController@login` |
| S-026 | POST | `/api/client/logout` | `Api/Client/Auth/AuthController@logout` |
| S-026 | POST | `/api/client/register` | `Api/Client/Auth/AuthController@register` |
| S-026 | POST | `/api/client/resend_code` | `Api/Client/Auth/AuthController@resendCode` |
| S-026 | POST | `/api/client/reset_password` | `Api/Client/Auth/AuthController@resetPassword` |
| S-026 | POST | `/api/client/verify` | `Api/Client/Auth/AuthController@verify` |
| S-027 | DELETE | `/api/client/addresses/{address}` | `Api/Client/Address/AddressController@destroy` |
| S-027 | DELETE | `/api/client/delete_my_account` | `Api/Client/User/UserController@deleteMyAccount` |
| S-027 | GET|HEAD | `/api/client/addresses` | `Api/Client/Address/AddressController@index` |
| S-027 | GET|HEAD | `/api/client/addresses/{address}` | `Api/Client/Address/AddressController@show` |
| S-027 | GET|HEAD | `/api/client/count_of_values` | `Api/Client/User/UserController@countValues` |
| S-027 | GET|HEAD | `/api/client/profile` | `Api/Client/User/UserController@profile` |
| S-027 | POST | `/api/client/add_phone` | `Api/Client/User/UserController@addPhone` |
| S-027 | POST | `/api/client/addresses` | `Api/Client/Address/AddressController@store` |
| S-027 | POST | `/api/client/addresses/{address_id}/is_default` | `Api/Client/Address/AddressController@is_default` |
| S-027 | POST | `/api/client/edit_password` | `Api/Client/User/UserController@editPassword` |
| S-027 | POST | `/api/client/is_allow_notification` | `Api/Client/User/UserController@isNotification` |
| S-027 | POST | `/api/client/profile` | `Api/Client/User/UserController@updateProfile` |
| S-027 | POST | `/api/client/update_lang` | `Api/Client/User/UserController@updateLang` |
| S-027 | POST | `/api/client/verify_phone` | `Api/Client/User/UserController@verifyPhone` |
| S-027 | PUT|PATCH | `/api/client/addresses/{address}` | `Api/Client/Address/AddressController@update` |
| S-028 | POST | `/api/provider/check_code` | `Api/Provider/Auth/AuthController@checkCode` |
| S-028 | POST | `/api/provider/edit_number` | `Api/Provider/Auth/AuthController@editNumber` |
| S-028 | POST | `/api/provider/first_step_for_register` | `Api/Provider/Auth/AuthController@firstStepForRegister` |
| S-028 | POST | `/api/provider/forgot_password` | `Api/Provider/Auth/AuthController@forgotPassword` |
| S-028 | POST | `/api/provider/login` | `Api/Provider/Auth/AuthController@login` |
| S-028 | POST | `/api/provider/logout` | `Api/Provider/Auth/AuthController@logout` |
| S-028 | POST | `/api/provider/resend_code` | `Api/Provider/Auth/AuthController@resendCode` |
| S-028 | POST | `/api/provider/reset_password` | `Api/Provider/Auth/AuthController@resetPassword` |
| S-028 | POST | `/api/provider/second_step_for_register` | `Api/Provider/Auth/AuthController@secondStepForRegister` |
| S-028 | POST | `/api/provider/verify` | `Api/Provider/Auth/AuthController@verify` |
| S-029 | DELETE | `/api/provider/delete_my_account` | `Api/Provider/User/UserController@deleteMyAccount` |
| S-029 | GET|HEAD | `/api/provider/count_of_values` | `Api/Provider/User/UserController@countValues` |
| S-029 | GET|HEAD | `/api/provider/profile` | `Api/Provider/User/UserController@profile` |
| S-029 | GET|HEAD | `/api/provider/provider_data` | `Api/Provider/User/UserController@provider` |
| S-029 | POST | `/api/provider/add_phone` | `Api/Provider/User/UserController@addPhone` |
| S-029 | POST | `/api/provider/edit_password` | `Api/Provider/User/UserController@editPassword` |
| S-029 | POST | `/api/provider/is_allow_notification` | `Api/Provider/User/UserController@isNotification` |
| S-029 | POST | `/api/provider/profile` | `Api/Provider/User/UserController@updateProfile` |
| S-029 | POST | `/api/provider/provider_data` | `Api/Provider/User/UserController@updateProviderData` |
| S-029 | POST | `/api/provider/update_lang` | `Api/Provider/User/UserController@updateLang` |
| S-029 | POST | `/api/provider/verify_phone` | `Api/Provider/User/UserController@verifyPhone` |
| S-030 | DELETE | `/api/dashboard/managers/{manager}` | `Api/Dashboard/Manager/ManagerController@destroy` |
| S-030 | GET|HEAD | `/api/dashboard/admin_side_bar` | `Api/Dashboard/Manager/ManagerController@sideBar` |
| S-030 | GET|HEAD | `/api/dashboard/get_my_control_permissions` | `Api/Dashboard/Manager/ManagerController@getMyControlPermissions` |
| S-030 | GET|HEAD | `/api/dashboard/get_my_permissions` | `Api/Dashboard/Manager/ManagerController@getMyPermissions` |
| S-030 | GET|HEAD | `/api/dashboard/managers` | `Api/Dashboard/Manager/ManagerController@index` |
| S-030 | GET|HEAD | `/api/dashboard/managers/{manager}` | `Api/Dashboard/Manager/ManagerController@show` |
| S-030 | GET|HEAD | `/api/dashboard/managers/{manager}/active` | `Api/Dashboard/Manager/ManagerController@active` |
| S-030 | GET|HEAD | `/api/dashboard/managers_without_pagination` | `Api/Dashboard/Manager/ManagerController@getManagersWithoutPagination` |
| S-030 | GET|HEAD | `/api/dashboard/profile` | `Api/Dashboard/Profile/ProfileController@show` |
| S-030 | GET|HEAD | `/api/dashboard/users` | `Api/Dashboard/User/UserController@index` |
| S-030 | POST | `/api/dashboard/change_password` | `Api/Dashboard/Profile/ProfileController@changePassword` |
| S-030 | POST | `/api/dashboard/login` | `Api/Dashboard/Auth/AuthController@login` |
| S-030 | POST | `/api/dashboard/logout` | `Api/Dashboard/Auth/AuthController@logout` |
| S-030 | POST | `/api/dashboard/managers` | `Api/Dashboard/Manager/ManagerController@store` |
| S-030 | POST | `/api/dashboard/update_profile` | `Api/Dashboard/Profile/ProfileController@update` |
| S-030 | PUT|PATCH | `/api/dashboard/managers/{manager}` | `Api/Dashboard/Manager/ManagerController@update` |
| S-031 | DELETE | `/api/dashboard/permission/{permission}` | `Api/Dashboard/Permission/PermissionController@destroy` |
| S-031 | DELETE | `/api/dashboard/role/{role}` | `Api/Dashboard/Role/RoleController@destroy` |
| S-031 | GET|HEAD | `/api/dashboard/permission` | `Api/Dashboard/Permission/PermissionController@index` |
| S-031 | GET|HEAD | `/api/dashboard/permission/{permission}` | `Api/Dashboard/Permission/PermissionController@show` |
| S-031 | GET|HEAD | `/api/dashboard/permission_not_paginated` | `Api/Dashboard/Permission/PermissionController@indexNotPaginated` |
| S-031 | GET|HEAD | `/api/dashboard/role` | `Api/Dashboard/Role/RoleController@index` |
| S-031 | GET|HEAD | `/api/dashboard/role/{role}` | `Api/Dashboard/Role/RoleController@show` |
| S-031 | GET|HEAD | `/api/dashboard/role_not_paginated` | `Api/Dashboard/Role/RoleController@indexNotPaginated` |
| S-031 | POST | `/api/dashboard/permission` | `Api/Dashboard/Permission/PermissionController@store` |
| S-031 | POST | `/api/dashboard/role` | `Api/Dashboard/Role/RoleController@store` |
| S-031 | PUT|PATCH | `/api/dashboard/permission/{permission}` | `Api/Dashboard/Permission/PermissionController@update` |
| S-031 | PUT|PATCH | `/api/dashboard/role/{role}` | `Api/Dashboard/Role/RoleController@update` |
| S-032 | DELETE | `/api/dashboard/permission_category/{permission_category}` | `Api/Dashboard/Permission/PermissionCategoryController@destroy` |
| S-032 | DELETE | `/api/dashboard/permission_label/{permission_label}` | `Api/Dashboard/Permission/PermissionLabelController@destroy` |
| S-032 | GET|HEAD | `/api/dashboard/permission_category` | `Api/Dashboard/Permission/PermissionCategoryController@index` |
| S-032 | GET|HEAD | `/api/dashboard/permission_category/{permission_category}` | `Api/Dashboard/Permission/PermissionCategoryController@show` |
| S-032 | GET|HEAD | `/api/dashboard/permission_category_not_paginated` | `Api/Dashboard/Permission/PermissionCategoryController@indexNotPaginated` |
| S-032 | GET|HEAD | `/api/dashboard/permission_label` | `Api/Dashboard/Permission/PermissionLabelController@index` |
| S-032 | GET|HEAD | `/api/dashboard/permission_label/{permission_label}` | `Api/Dashboard/Permission/PermissionLabelController@show` |
| S-032 | GET|HEAD | `/api/dashboard/permission_label_not_paginated` | `Api/Dashboard/Permission/PermissionLabelController@indexNotPaginated` |
| S-032 | POST | `/api/dashboard/permission_category` | `Api/Dashboard/Permission/PermissionCategoryController@store` |
| S-032 | POST | `/api/dashboard/permission_label` | `Api/Dashboard/Permission/PermissionLabelController@store` |
| S-032 | PUT|PATCH | `/api/dashboard/permission_category/{permission_category}` | `Api/Dashboard/Permission/PermissionCategoryController@update` |
| S-032 | PUT|PATCH | `/api/dashboard/permission_label/{permission_label}` | `Api/Dashboard/Permission/PermissionLabelController@update` |
| S-033 | DELETE | `/api/dashboard/client/{client}` | `Api/Dashboard/Client/ClientController@destroy` |
| S-033 | DELETE | `/api/dashboard/provider/{provider}` | `Api/Dashboard/Provider/ProviderController@destroy` |
| S-033 | GET|HEAD | `/api/dashboard/client` | `Api/Dashboard/Client/ClientController@index` |
| S-033 | GET|HEAD | `/api/dashboard/client/{client}` | `Api/Dashboard/Client/ClientController@show` |
| S-044 | GET|HEAD | `/api/dashboard/client_orders/{id}` | `Api/Dashboard/Client/ClientController@ClientOrders` |
| S-033 | GET|HEAD | `/api/dashboard/clients_without_pagination` | `Api/Dashboard/Client/ClientController@getClientsWithoutPagination` |
| S-033 | GET|HEAD | `/api/dashboard/provider` | `Api/Dashboard/Provider/ProviderController@index` |
| S-036 | GET|HEAD | `/api/dashboard/provider/{provider}` | `Api/Dashboard/Provider/ProviderController@show` |
| S-045 | GET|HEAD | `/api/dashboard/provider_orders/{id}` | `Api/Dashboard/Provider/ProviderController@providerOrders` |
| S-036 | GET|HEAD | `/api/dashboard/provider_products/{id}` | `Api/Dashboard/Provider/ProviderController@products` |
| S-033 | GET|HEAD | `/api/dashboard/providers_without_pagination` | `Api/Dashboard/Provider/ProviderController@getProvidersWithoutPagination` |
| S-033 | POST | `/api/dashboard/client` | `Api/Dashboard/Client/ClientController@store` |
| S-033 | POST | `/api/dashboard/delete_provider_category` | `Api/Dashboard/Provider/ProviderController@delete_provider_category` |
| S-036 | POST | `/api/dashboard/provider` | `Api/Dashboard/Provider/ProviderController@store` |
| S-033 | PUT|PATCH | `/api/dashboard/client/{client}` | `Api/Dashboard/Client/ClientController@update` |
| S-036 | PUT|PATCH | `/api/dashboard/provider/{provider}` | `Api/Dashboard/Provider/ProviderController@update` |
| S-034 | DELETE | `/api/provider/product_detail/{id}` | `Api/Provider/Product/ProductController@deleteProductDetail` |
| S-034 | DELETE | `/api/provider/products/images/{image}` | `Api/Provider/Product/ProductController@deleteProductDetailsImage` |
| S-034 | DELETE | `/api/provider/products/{product}` | `Api/Provider/Product/ProductController@destroy` |
| S-034 | GET|HEAD | `/api/provider/category/{category_id}/filter` | `Api/Provider/Filter/FilterController@getCategoryFeatures` |
| S-034 | GET|HEAD | `/api/provider/category/{category_id}/products` | `Api/Provider/Help/ProductController@index` |
| S-034 | GET|HEAD | `/api/provider/category_tree` | `Api/Provider/Category/CategoryController@categoryTree` |
| S-034 | GET|HEAD | `/api/provider/clear_search_history` | `Api/Provider/Help/ProductController@deleteSearchHistory` |
| S-034 | GET|HEAD | `/api/provider/get_search_history` | `Api/Provider/Help/ProductController@getSearchHistory` |
| S-034 | GET|HEAD | `/api/provider/product_categories` | `Api/Provider/Category/CategoryController@index` |
| S-034 | GET|HEAD | `/api/provider/products` | `Api/Provider/Product/ProductController@index` |
| S-034 | GET|HEAD | `/api/provider/products/{product}` | `Api/Provider/Product/ProductController@show` |
| S-034 | GET|HEAD | `/api/provider/search` | `Api/Provider/Help/ProductController@search` |
| S-034 | POST | `/api/provider/products` | `Api/Provider/Product/ProductController@store` |
| S-034 | PUT|PATCH | `/api/provider/products/{product}` | `Api/Provider/Product/ProductController@update` |
| S-035 | DELETE | `/api/provider/own_products/{own_product}` | `Api/Provider/Product/OwnProductsController@destroy` |
| S-035 | DELETE | `/api/v2/provider/own_products/{own_product}` | `Api/V2/Provider/Product/OwnProductsController@destroy` |
| S-035 | GET|HEAD | `/api/provider/own_products` | `Api/Provider/Product/OwnProductsController@index` |
| S-035 | GET|HEAD | `/api/provider/own_products/{own_product}` | `Api/Provider/Product/OwnProductsController@show` |
| S-035 | GET|HEAD | `/api/v2/provider/own_products` | `Api/V2/Provider/Product/OwnProductsController@index` |
| S-035 | GET|HEAD | `/api/v2/provider/own_products/{own_product}` | `Api/V2/Provider/Product/OwnProductsController@show` |
| S-035 | POST | `/api/provider/own_products` | `Api/Provider/Product/OwnProductsController@store` |
| S-035 | POST | `/api/v2/provider/own_products` | `Api/V2/Provider/Product/OwnProductsController@store` |
| S-035 | PUT|PATCH | `/api/provider/own_products/{own_product}` | `Api/Provider/Product/OwnProductsController@update` |
| S-035 | PUT|PATCH | `/api/v2/provider/own_products/{own_product}` | `Api/V2/Provider/Product/OwnProductsController@update` |
| S-036 | DELETE | `/api/dashboard/products/images/{image}` | `Api/Dashboard/Product/ProductController@deleteProductDetailsImage` |
| S-036 | DELETE | `/api/dashboard/products/{product}` | `Api/Dashboard/Product/ProductController@destroy` |
| S-036 | DELETE | `/api/dashboard/products/{product}/details/{detail}` | `Api/Dashboard/Product/ProductController@deleteProductDetail` |
| S-036 | GET|HEAD | `/api/dashboard/category/{id}/products` | `Api/Dashboard/Product/ProductController@products` |
| S-036 | GET|HEAD | `/api/dashboard/products` | `Api/Dashboard/Product/ProductController@index` |
| S-036 | GET|HEAD | `/api/dashboard/products/{product}` | `Api/Dashboard/Product/ProductController@show` |
| S-036 | GET|HEAD | `/api/dashboard/products_without_paginate` | `Api/Dashboard/Product/ProductController@productsWithoutPaginate` |
| S-036 | PATCH | `/api/dashboard/products/{product}/details/{detail}` | `Api/Dashboard/Product/ProductController@updateQuantity` |
| S-036 | POST | `/api/dashboard/products` | `Api/Dashboard/Product/ProductController@store` |
| S-036 | PUT|PATCH | `/api/dashboard/products/{product}` | `Api/Dashboard/Product/ProductController@update` |
| S-037 | DELETE | `/api/v2/dashboard/products/images/{image}` | `Api/V2/Dashboard/Product/ProductController@deleteProductDetailsImage` |
| S-037 | DELETE | `/api/v2/dashboard/products/{product}` | `Api/V2/Dashboard/Product/ProductController@destroy` |
| S-037 | DELETE | `/api/v2/dashboard/products/{product}/details/{detail}` | `Api/V2/Dashboard/Product/ProductController@deleteProductDetail` |
| S-037 | GET|HEAD | `/api/v2/dashboard/category/{id}/products` | `Api/V2/Dashboard/Product/ProductController@products` |
| S-037 | GET|HEAD | `/api/v2/dashboard/products` | `Api/V2/Dashboard/Product/ProductController@index` |
| S-037 | GET|HEAD | `/api/v2/dashboard/products/{product}` | `Api/V2/Dashboard/Product/ProductController@show` |
| S-037 | GET|HEAD | `/api/v2/dashboard/products_without_paginate` | `Api/V2/Dashboard/Product/ProductController@productsWithoutPaginate` |
| S-037 | PATCH | `/api/v2/dashboard/products/{product}/details/{detail}` | `Api/V2/Dashboard/Product/ProductController@updateQuantity` |
| S-037 | POST | `/api/v2/dashboard/products` | `Api/V2/Dashboard/Product/ProductController@store` |
| S-037 | PUT|PATCH | `/api/v2/dashboard/products/{product}` | `Api/V2/Dashboard/Product/ProductController@update` |
| S-038 | GET|HEAD | `/api/v2/dashboard/verification/products/{id}` | `Api/V2/Dashboard/Product/ProductVerificationController@show` |
| S-038 | GET|HEAD | `/api/v2/dashboard/verification/stats` | `Api/V2/Dashboard/Product/ProductVerificationController@stats` |
| S-038 | POST | `/api/v2/dashboard/verification/products/{id}/reject` | `Api/V2/Dashboard/Product/ProductVerificationController@reject` |
| S-038 | POST | `/api/v2/dashboard/verification/products/{id}/verify` | `Api/V2/Dashboard/Product/ProductVerificationController@verify` |
| S-039 | GET|HEAD | `/api/client/categories/{id}` | `Api/Client/Home/HomeController@categories` |
| S-039 | GET|HEAD | `/api/client/category/{category_id}/filter` | `Api/Client/Filter/FilterController@getCategoryFeatures` |
| S-039 | GET|HEAD | `/api/client/category/{id}/products` | `Api/Client/Product/ProductController@index` |
| S-039 | GET|HEAD | `/api/client/clear_search_history` | `Api/Client/Product/ProductController@deleteSearchHistory` |
| S-039 | GET|HEAD | `/api/client/get_categories` | `Api/Client/Home/HomeController@main_categories` |
| S-039 | GET|HEAD | `/api/client/get_search_history` | `Api/Client/Product/ProductController@getSearchHistory` |
| S-039 | GET|HEAD | `/api/client/home` | `Api/Client/Home/HomeController@index` |
| S-039 | GET|HEAD | `/api/client/products/search` | `Api/Client/Product/ProductController@search` |
| S-039 | GET|HEAD | `/api/client/products/{id}` | `Api/Client/Product/ProductController@show` |
| S-039 | GET|HEAD | `/api/client/provider/{user}/category/{category}/products` | `Api/Client/Product/ProductController@getCategoryProducts` |
| S-039 | GET|HEAD | `/api/client/providers` | `Api/Client/Home/HomeController@providers` |
| S-039 | GET|HEAD | `/api/client/providers/{user}` | `Api/Client/Home/HomeController@showProviderDetails` |
| S-039 | GET|HEAD | `/api/client/rate_titles` | `Api/Client/Home/HomeController@rateTitle` |
| S-039 | GET|HEAD | `/api/client/reject_reasons` | `Api/Client/Home/HomeController@getRejectReason` |
| S-040 | GET|HEAD | `/api/client/favourites` | `Api/Client/Favourite/FavouriteController@index` |
| S-040 | GET|HEAD | `/api/v2/client/favourites` | `Api/V2/Client/Favourite/FavouriteController@index` |
| S-040 | POST | `/api/client/products/{provider_product_detail_id}/fav` | `Api/Client/Favourite/FavouriteController@fav` |
| S-040 | POST | `/api/v2/client/products/{provider_product_detail_id}/fav` | `Api/V2/Client/Favourite/FavouriteController@fav` |
| S-041 | DELETE | `/api/client/carts` | `Api/Client/Cart/CartController@deleteAllCart` |
| S-041 | DELETE | `/api/client/carts/{item_id}` | `Api/Client/Cart/CartController@deleteItem` |
| S-041 | GET|HEAD | `/api/client/carts` | `Api/Client/Cart/CartController@index` |
| S-041 | POST | `/api/client/carts` | `Api/Client/Cart/CartController@store` |
| S-041 | POST | `/api/client/carts/reorder/{order_id}` | `Api/Client/Cart/CartController@reOrder` |
| S-041 | PUT | `/api/client/carts/update_count` | `Api/Client/Cart/CartController@cartProductCount` |
| S-042 | DELETE | `/api/dashboard/coupon/{coupon}` | `Api/Dashboard/Coupon/CouponController@destroy` |
| S-042 | GET|HEAD | `/api/client/coupons` | `Api/Client/Coupon/CouponController@index` |
| S-042 | GET|HEAD | `/api/dashboard/coupon` | `Api/Dashboard/Coupon/CouponController@index` |
| S-042 | GET|HEAD | `/api/dashboard/coupon/{coupon}` | `Api/Dashboard/Coupon/CouponController@show` |
| S-042 | POST | `/api/client/check_coupon` | `Api/Client/Coupon/CouponController@checkCoupon` |
| S-042 | POST | `/api/dashboard/coupon` | `Api/Dashboard/Coupon/CouponController@store` |
| S-042 | PUT|PATCH | `/api/dashboard/coupon/{coupon}` | `Api/Dashboard/Coupon/CouponController@update` |
| S-043 | POST | `/api/client/orders` | `Api/Client/Order/OrderController@store` |
| S-043 | POST | `/api/client/orders/{id}/is_payment` | `Api/Client/Order/OrderController@isPayment` |
| S-044 | GET|HEAD | `/api/client/orders` | `Api/Client/Order/OrderController@index` |
| S-044 | GET|HEAD | `/api/client/orders/{id}` | `Api/Client/Order/OrderController@show` |
| S-044 | POST | `/api/client/orders/cancel_order/{order_id}` | `Api/Client/Order/OrderController@changeStatus` |
| S-045 | DELETE | `/api/provider/orders/{order}` | `Api/Provider/Order/OrderController@destroy` |
| S-045 | GET|HEAD | `/api/provider/orders` | `Api/Provider/Order/OrderController@index` |
| S-045 | GET|HEAD | `/api/provider/orders/{order}` | `Api/Provider/Order/OrderController@show` |
| S-045 | POST | `/api/provider/change_status/{order_id}` | `Api/Provider/Order/OrderController@changeStatus` |
| S-045 | POST | `/api/provider/orders` | `Api/Provider/Order/OrderController@store` |
| S-045 | PUT|PATCH | `/api/provider/orders/{order}` | `Api/Provider/Order/OrderController@update` |
| S-046 | DELETE | `/api/dashboard/orders/{order}` | `Api/Dashboard/Order/OrderController@destroy` |
| S-046 | GET|HEAD | `/api/dashboard/orders` | `Api/Dashboard/Order/OrderController@index` |
| S-046 | GET|HEAD | `/api/dashboard/orders/{order}` | `Api/Dashboard/Order/OrderController@show` |
| S-047 | GET|HEAD | `/api/dashboard/return_orders` | `Api/Dashboard/Order/ReturnOrderController@index` |
| S-047 | GET|HEAD | `/api/dashboard/return_orders/{return_order}` | `Api/Dashboard/Order/ReturnOrderController@show` |
| S-047 | GET|HEAD | `/api/provider/return_orders` | `Api/Provider/Order/ReturnOrderController@index` |
| S-047 | GET|HEAD | `/api/provider/return_orders/{id}` | `Api/Provider/Order/ReturnOrderController@show` |
| S-047 | POST | `/api/client/return_orders` | `Api/Client/Order/ReturnOrderController@store` |
| S-047 | POST | `/api/provider/change_return_status/{item_id}` | `Api/Provider/Order/ReturnOrderController@changeStatus` |
| S-047 | POST | `/api/provider/delete_return_order/{id}` | `Api/Provider/Order/ReturnOrderController@delete` |
| S-048 | DELETE | `/api/dashboard/rates/{rate}` | `Api/Dashboard/Rate/RateController@destroy` |
| S-048 | GET|HEAD | `/api/client/my_rates` | `Api/Client/Rate/RateController@myRates` |
| S-048 | GET|HEAD | `/api/client/rates/show/{rate_id}` | `Api/Client/Rate/RateController@show` |
| S-048 | GET|HEAD | `/api/client/rates/{provider_product_detail_id}` | `Api/Client/Rate/RateController@index` |
| S-048 | GET|HEAD | `/api/dashboard/rates` | `Api/Dashboard/Rate/RateController@index` |
| S-048 | GET|HEAD | `/api/dashboard/rates/{rate}` | `Api/Dashboard/Rate/RateController@show` |
| S-048 | GET|HEAD | `/api/provider/my_rates` | `Api/Provider/Rate/RateController@index` |
| S-048 | POST | `/api/client/rates` | `Api/Client/Rate/RateController@store` |
| S-049 | GET|HEAD | `/api/client/all_transations` | `Api/Client/Wallet/WalletController@transactions` |
| S-049 | GET|HEAD | `/api/client/wallet_transations` | `Api/Client/Wallet/WalletController@index` |
| S-049 | GET|HEAD | `/api/dashboard/transactions/{user_id}` | `Api/Dashboard/Wallet/WalletController@transactions` |
| S-049 | GET|HEAD | `/api/provider/all_transations` | `Api/Provider/Wallet/WalletController@transactions` |
| S-049 | GET|HEAD | `/api/provider/wallet_transations` | `Api/Provider/Wallet/WalletController@index` |
| S-049 | POST | `/api/client/charge` | `Api/Client/Wallet/WalletController@charge` |
| S-049 | POST | `/api/client/withdrawals` | `Api/Client/Wallet/WalletController@cacheOutRequest` |
| S-049 | POST | `/api/dashboard/charge/{user_id}` | `Api/Dashboard/Wallet/WalletController@charge` |
| S-049 | POST | `/api/provider/charge` | `Api/Provider/Wallet/WalletController@charge` |
| S-049 | POST | `/api/provider/withdrawals` | `Api/Provider/Wallet/WalletController@cacheOutRequest` |
| S-050 | DELETE | `/api/dashboard/withdrawals/{withdrawal}` | `Api/Dashboard/Wallet/WithdrawalController@destroy` |
| S-050 | GET|HEAD | `/api/dashboard/withdrawals` | `Api/Dashboard/Wallet/WithdrawalController@index` |
| S-050 | GET|HEAD | `/api/dashboard/withdrawals/{withdrawal}` | `Api/Dashboard/Wallet/WithdrawalController@show` |
| S-050 | POST | `/api/dashboard/change_status/{Withdrawal_request_id}` | `Api/Dashboard/Wallet/WithdrawalController@changeStatus` |
| S-050 | POST | `/api/dashboard/withdrawals` | `Api/Dashboard/Wallet/WithdrawalController@store` |
| S-050 | PUT|PATCH | `/api/dashboard/withdrawals/{withdrawal}` | `Api/Dashboard/Wallet/WithdrawalController@update` |
| S-051 | DELETE | `/api/client/delete_all_notifications` | `Api/Client/Notification/NotificationController@delete_all_notifications` |
| S-051 | DELETE | `/api/client/notifications/{notification}` | `Api/Client/Notification/NotificationController@destroy` |
| S-051 | DELETE | `/api/provider/delete_all_notifications` | `Api/Provider/Notification/NotificationController@delete_all_notifications` |
| S-051 | DELETE | `/api/provider/notifications/{notification}` | `Api/Provider/Notification/NotificationController@destroy` |
| S-051 | GET|HEAD | `/api/client/notifications` | `Api/Client/Notification/NotificationController@index` |
| S-051 | GET|HEAD | `/api/client/notifications/unread_notifications_count` | `Api/Client/Notification/NotificationController@getUnreadNotificationsCount` |
| S-051 | GET|HEAD | `/api/client/notifications/{notification}` | `Api/Client/Notification/NotificationController@show` |
| S-051 | GET|HEAD | `/api/provider/notifications` | `Api/Provider/Notification/NotificationController@index` |
| S-051 | GET|HEAD | `/api/provider/notifications/{notification}` | `Api/Provider/Notification/NotificationController@show` |
| S-052 | DELETE | `/api/dashboard/notifications/{notification}` | `Api/Dashboard/Notification/NotificationController@destroy` |
| S-052 | GET|HEAD | `/api/dashboard/notifications` | `Api/Dashboard/Notification/NotificationController@index` |
| S-052 | GET|HEAD | `/api/dashboard/notifications/{notification}` | `Api/Dashboard/Notification/NotificationController@show` |
| S-052 | GET|HEAD | `/api/dashboard/unread-notification-count` | `Api/Dashboard/Notification/NotificationController@unreadNotificationCount` |
| S-052 | POST | `/api/dashboard/notifications` | `Api/Dashboard/Notification/NotificationController@store` |
| S-052 | POST | `/api/dashboard/{notification}/read_notification` | `Api/Dashboard/Notification/NotificationController@readNotification` |
| S-053 | GET|HEAD | `/api/dashboard/statistics` | `Api/Dashboard/Home/HomeController@index` |
| S-053 | GET|HEAD | `/api/provider/home` | `Api/Provider/Home/HomeController@index` |
| S-053 | GET|HEAD | `/api/provider/reject_reasons` | `Api/Provider/Home/HomeController@getRejectReason` |
| S-054 | GET|HEAD | `/` | `Illuminate/Routing/ViewController` |
| S-054 | GET|HEAD | `/activate/{confirmationCode}` | `Auth/LoginController@confirm` |
| S-054 | GET|HEAD | `/dashboard/login` | `Auth/LoginController@showLoginForm` |
| S-054 | GET|HEAD | `/password/reset` | `Auth/ForgotPasswordController@showLinkRequestForm` |
| S-054 | GET|HEAD | `/password/reset/{token}` | `Auth/ResetPasswordController@showResetForm` |
| S-054 | GET|HEAD | `/test` | `Closure` |
| S-054 | GET|POST|HEAD | `/broadcasting/auth` | `Illuminate/Broadcasting/BroadcastController@authenticate` |
| S-054 | POST | `/dashboard/login` | `Auth/LoginController@login` |
| S-054 | POST | `/logout` | `Auth/LoginController@logout` |
| S-054 | POST | `/password/email` | `Auth/ForgotPasswordController@sendResetLinkEmail` |
| S-054 | POST | `/password/reset` | `Auth/ResetPasswordController@reset` |
| S-054 | POST | `/setPassword` | `Auth/LoginController@storePassword` |
