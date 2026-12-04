# 09 — Flutter client app (`ewan_client`): consumer-side API contract

> Source analysed: `D:\Ewan-Flutter\Ewan-Flutter` (git HEAD `15ae214`, branch with commit "implement api v2 for backend endpoints").
> Purpose: the .NET rewrite of the Laravel backend must stay **byte/shape-compatible** with this app because installed copies cannot be force-updated.
> Read-only analysis. No file in the Flutter repo was modified.
> Secrets found in source are **redacted** here (marked `<REDACTED>`); see §8 for the security note.

---

## 0. TL;DR — the 15 rules the .NET backend must follow or installed apps break

1. **Base path** is `{host}/api/` + the relative URL. Product details goes to `{host}/api/v2/client/products/{id}`. Every other call uses `{host}/api/client/...`, except the FCM call, which uses `{host}/api/contributor/fcm_update`.
2. **Every POST/PUT/DELETE body is `multipart/form-data`** (Dio `FormData.fromMap`, Dio 5.8.0+1 replaces the `contentType: application/json` option with `multipart/form-data; boundary=…`). JSON request bodies are **never** sent. All scalars arrive as **strings** (`1`, `0`, `true`, `31.01`). Keys with `null` or `""` values are **removed before sending**. The server must treat a missing key as empty.
3. **Laravel method spoofing is used**: cart calls are always HTTP `POST` with a form field `_method` = `GET` / `POST` / `PUT` / `DELETE`, and address edits are `POST …/addresses/{id}` with `_method=put`. **`POST` + `_method=GET` must be routed to the "get cart" handler.** ASP.NET's `UseHttpMethodOverride(FormFieldName="_method")` can do this, but GET-override and the case-insensitive `put` both need checking.
4. **Success means HTTP 2xx only.** No `status`/`success` body flag is read on success. Any non-2xx is an error.
5. **Every response body must be a JSON object**. For GET a non-object body is turned into a 500 error. For PUT/DELETE a non-object body throws outside the error handler. So 204 No Content on DELETE is not allowed: return `{"message": "..."}`.
6. **`message` must be a JSON string or absent/null** (on success it is assigned to a Dart `String` without cast for POST/PUT/DELETE).
7. **Payload is under `data`** (default `attribute="data"`). Exceptions read the whole root object: cart (`client/carts*`), coupon (`client/check_coupon`) and product reviews (`client/rates/{id}`).
8. **Validation errors use Laravel 422 shape**: `{"message": "...", "errors": {"field": ["msg", ...]}}`. The app shows `errors.values.first.first`, else `message`. On a non-401 error, **at least one of `errors` (map of string arrays) or `message` (string) must be present**, or the app throws a TypeError.
9. **401 means "unauthenticated"** (errType 3), and the app shows a "Login" button. The body must still be a JSON object, and its `message` must be a string or absent.
10. An error body containing a top-level key **`exception`** (Laravel debug output) or HTML is treated as a generic server error. The .NET side must **never** emit an `exception` key in normal 4xx responses.
11. **Integers must be serialised as integers** (`5`, or the string `"5"`). `5.0` or `"5.0"` silently becomes `0` (`int.tryParse`). This matters for ids such as `id`, `user_id`, `category_id`, `order_id` and `key_id`.
12. **Nested objects must be JSON objects or `null`, never `[]`.** PHP's empty-array-as-`[]` would crash many models because `Map<String,dynamic>` is passed. Affected keys include `country`, `city`, `provider`, `store`, `product_detail`, `address`, `price_details`, `return_order`, `details_of_return_item`, `product`, `size`, `color`, `feature`, `value`, `user`, `object`, `data` (cart) and `provider_product.media`. Conversely, **lists must be JSON arrays**, never objects.
13. **Booleans that are read raw must be real JSON `true`/`false`**: `is_verify` (login failure), `data.is_fav` (toggle favourite), `data.is_reminder` (flash-sale remind-me) and `data.is_allow_notification` (toggle). Elsewhere `boolFromJson` accepts `true` / `1` / `"1"` / `"true"`.
14. **The auth token** is a bare string in `data.token` of the user object, and the client sends `Authorization: Bearer <token>`. **Every endpoint that returns a user object (`client/verify`, `client/login`, `client/social-login`, `client/profile`) must include `token`.** The app overwrites its stored user (including the token) with the response, so a missing `token` silently logs the user out.
15. **Guest identity is a `guest_token`** (device id: Android `ANDROID_ID`, iOS `identifierForVendor`). It is sent as a query and/or form field on cart, home, favourites, products and search calls, and on login, register and verify so the guest cart can be merged.

---

## 1. Tech stack, packages, state management, DI, routing, flavors, base URL

### 1.1 Stack
| Item | Value |
|---|---|
| App id | Android `com.ewanapp.ewan` (versionCode 8, versionName 1.0.5, minSdk 24, target/compile 35); iOS bundle `com.ewanapp.ewan` |
| Dart SDK | `>=3.2.0 <4.0.0` (`.fvmrc` pins Flutter via FVM) |
| HTTP | **dio 5.8.0+1** (pubspec `^5.5.0+1`) via singleton `ServerGate.i` (`lib/config/server_gate.dart`) |
| State mgmt | **flutter_bloc 8** (`Bloc<Event,State>`; 1 bloc per feature) |
| DI | **kiwi 5** (`lib/injection_container.dart`): every bloc is `registerFactory` except `WalletBloc`, `CountOfValuesBloc` and `ThemeBloc`, which are singletons |
| Localization | easy_localization 3 (`assets/langs/en-USA.json`, `ar-SA.json`; 296 keys; `LocaleKeys.lang.tr()` gives `en`/`ar`); start locale `en_USA`, fallback `ar_SA` |
| Storage | shared_preferences (global `Prefs`) |
| Push | firebase_core 3, firebase_messaging 15, flutter_local_notifications 18 |
| Maps/location | google_maps_flutter, location 7, geocoding 3 |
| Payment | **go_sell_sdk_flutter 2.4.11 (Tap Payments)**. PayTabs (`flutter_paytabs_bridge`) and Paymob code exist but are fully commented out |
| Other | image_picker, url_launcher, share_plus, package_info_plus, device_info_plus, flutter_html, lottie, shimmer, flutter_slidable, flutter_rating_bar, photo_view, pin_code_fields, custom_timer, google_mlkit_text_recognition (only an unused demo screen in `main.dart`) |
| Commented-out | firebase_crashlytics, firebase_dynamic_links, google_sign_in / facebook / apple sign-in, local_auth, webview_flutter, video_player |
| Dev | flutter_lints 4, flutter_launcher_icons, flutter_native_splash, flutter_gen_runner (generates `lib/gen/assets.gen.dart`, `fonts.gen.dart`), easy_localization generator (`locale_keys.g.dart`) |
| Tests | `test/widget_test.dart` is the default counter template (it would fail; no real tests). `test/json.json` is empty |

### 1.2 Flavors / environments
- **No active flavors.** `lib/helper/flavor_environment.dart` (93 lines) is entirely commented out. It used to switch on package names `com.alalmiyalhura.ewan.online` and `com.alalmiyalhura.ecommerce.multi.vendor` and read `config/config.json`.
- There is no `--dart-define` and no build-time environment. The environment is chosen by **editing `ServerGate._getBeaseUrl()`**.

### 1.3 Base URL resolution (`server_gate.dart:469-506`)
```dart
BASE_URL = "https://ewan-stg-0fe5245bfb95.herokuapp.com/api";   // committed HEAD
// working copy (uncommitted local edit): BASE_URL = "http://10.0.2.2:8000/api";
// BASE_URL = "https://phpv8.aait-d.com/gomla/public/api";
String url = "https://aywan-alqasim-default-rtdb.firebaseio.com/base_url_client.json";
if (BASE_URL != null) return BASE_URL;          // <- always returns here today
final result = await _dio.get(url);             // dead path while line above is active
if (result.data != null) BASE_URL = "https://ewan-backend-3zlrn.ondigitalocean.app/api";
```
- `BASE_URL` is assigned unconditionally on **every** call, so the Firebase RTDB lookup never runs. In the dead path, the RTDB value is fetched but **ignored**; only its non-nullness matters, and the DigitalOcean URL is hard-coded.
- **Migration implication:** a build already on phones talks to whatever host is compiled in (the herokuapp stg host for HEAD builds, or the DO host for builds where the first line was commented). The .NET API must be deployed **behind the same host name(s) and the `/api` prefix**, or DNS/reverse-proxy must be cut over. Nothing is runtime-configurable for the backend URL.
- `_buildUrl` (GET only): if `apiVersion` is given and the URL does not already contain `/v2/`, the first `client/` is replaced with `v2/client/`. This is used only for product details.
- Absolute URLs (`http…`) pass through unchanged. Pagination `links.next` values must therefore be **absolute URLs**.
- `main.dart` installs `HttpOverrides` with `badCertificateCallback => true`, so **TLS certificates are not validated** and a self-signed certificate would still work.

### 1.4 Routing map (`lib/routes/routes.dart` + `app_routes.dart`; navigation via `push/replacement/pushAndRemoveUntil` in `lib/helper/route.dart`)
| Route name | Path string | Screen widget (file) | Args |
|---|---|---|---|
| splash (initial) | `/splash` | `SplashView` (view/intro/splash_view.dart) | – |
| stepperPages | `/stepper_pages` | `StepperView` (view/intro/stepper_view.dart) | – |
| login | `/login` | `LoginView` (view/auth/login/view.dart) | `back: bool` |
| register | `/register` | `RegisterView` | – |
| checkCode | `/check_code` | `CheckCodeView` | `type, country, phone` |
| resetPassword | `/reset_password` | `ResetPasswordView` | `code, country, phone` |
| recoveryPass | `/recovery_pass` | `RecoveryPassView` | – |
| successflyPage | `/successfly_age` | `SuccessflyPage` (common) | `msg, subTitle, onTap, textBtn, image, on_lottie_finished` |
| navBar | `/nav_barw` | `NavBarView` (view/nav_bar/view.dart): tabs Home / Providers / Categories / Notifications / Profile | `index` |
| notification | `/notification` | `NotificationView` | – |
| cart | `/cart` | `CartView` | – |
| productDetails | `/product_details` | `ProductDetailsView` | `id, product_details` |
| galleryImages | `/product_details/gallery_images` | `GalleryImagesView` | `images, index` |
| sizeGuide | `/product_details/size_guide` | `SizeGuide` | `image` |
| productReviews | `/product_details/product_reviews` | `ProductReviewsView` | `id` |
| createRate | `/product_details/create_rate` | `AddReviewView` | `data, order_id` |
| updateProfile | `/profile/update_profile` | `UpdateProfileView` | – |
| updatePassword | `/profile/update_password` | `UpdatePasswordView` | – |
| settings | `/profile/settings` | `SettingsView` | – |
| aboutPages | `/profile/about_pages` | `AboutAppPages` | – |
| staticPage | `/profile/about_pages/static_page` | `StaticPage` | `url, title` |
| contactUs | `/profile/contact_us` | `ContactUs` | – |
| addresses | `/profile/addresses` | `AddressesView` | – |
| addAddresse | `/profile/addresses/add_addresse` | `AddresseView` | `address` |
| pickLocation | `/profile/addresses/add_addresse/pick_location` | `PickLocationView` (common) | `modified_address, on_selecte` |
| shipping | `/cart/shipping` | `ShippingView` | `addressess, cart_bloc` |
| bill | `/cart/shipping/bill` | `BillView` | `address_model, cart_bloc` |
| paymentMethod | `/cart/shipping/bill/payment_method` | `PaymentMethodView` | `cart_bloc, address_model, notes` |
| paymentInstallemet | `/cart/installment_payment` | `InstallmentPayment` | map |
| confirmation | `/cart/shipping/bill/payment_method/confirmation` | `ConfirmationView` | `data` |
| products | `/products` | `ProductsView` | `id, title` |
| wallet | `/profile/wallet` | `WalletView` | – |
| withdrawWallet | `/profile/wallet/withdraw_wallet` | `WithdrawWallet` | `current_balance, currency` |
| allTransactions | `/wallet/all_transactions` | `TransactionsView` | – |
| myOrders | `/profile/my_orders` | `MyOrders` | – |
| singleOrder | `/profile/my_orders/single_order` | `SingleOrder` | `id` |
| returnOrder | `/profile/my_orders/single_order/return_order` | `ReturnOrderView` | `data` |
| wishlist | `/profile/wishlist` | `Wishlist` | – |
| voucher | `/profile/voucher` | `VoucherView` | – |
| myReviews | `/profile/my_reviews` | `MyReviewsView` | – |
| search | `/home/search` | `SearchView` | – |
| payIframe | `/pay_iframe` | (registration commented out; Paymob iframe disabled) | – |

Unnamed pushes: `ProviderScreen(id, model, providersBloc)` (view/provider_screen/view.dart) is pushed with `MaterialPageRoute` from the providers grid and home sliders. `FlashSaleView` exists in `view/products/view/flash_sale.dart`, but its route is commented out.

**Server-relevant routing:** a notification's `key` field is compared **literally against these route-name strings** (e.g. `/product_details`) to deep-navigate (§4.2).

### 1.5 SharedPreferences keys (client-side state, for completeness)
| Key | Content |
|---|---|
| `user_data` | JSON of `UserModel.toJson()` = `{id, full_name, phone_code, phone, email, avatar, country{id,name,phone_code,flag}, is_allow_notification, token}` |
| `device_token` | last FCM token sent to the server |
| `country` | JSON of the first country from `client/countries` (`{id,name,phone_code,flag}`); used as the default phone country |
| `category` | JSON of the main category picked on the stepper (`CategoryModel.toJson`) |
| `is_dark` | bool theme |
| `location_data` | cached GPS `{locationData_time, locationData_latitude, locationData_longitude, locationData_desc}` |
| easy_localization saved locale | – |

---

## 2. HTTP layer (`lib/config/server_gate.dart`, 625 lines)

### 2.1 Client & interceptors
- One `Dio()` instance with **no `BaseOptions`**: no timeouts are set, and `validateStatus` is the default (2xx only = success).
- Interceptor `CustomApiInterceptor` only logs (request, response, cURL). It has no auth refresh, retry or header injection.
- A second `Dio()` (`_imageDio`) does a raw GET of image URLs for base64 caching (`imageBase64`, used by `common/asset_image.dart`). Image URLs must be publicly reachable with no auth.
- The go_sell payment-mode lookup uses its own `Dio()` (§4.3).

### 2.2 Headers (`_header()`, line 28)
```
Authorization: Bearer <token>        // only if UserModel.instance.isAuth (token != "")
Accept: application/json
Accept-Language: en | ar             // LocaleKeys.lang.tr() → "en" (en-USA.json) / "ar" (ar-SA.json)
```
- There are **no** custom headers: no device token, platform or app-version header. Platform and device token travel **in the body** (`type`, `device_token`).
- POST passes `Options(contentType: "application/json")`, but Dio overrides it to `multipart/form-data; boundary=…` (verified in dio 5.8.0+1 `dio_mixin.dart:642-646`).
- `sendToServer(withoutHeader: true)` would send a raw map with no headers at all, but **no call site uses it**.

### 2.3 Request encoding per method
| Wrapper | HTTP verb | Body | Query | Notes |
|---|---|---|---|---|
| `sendToServer` | POST | `FormData.fromMap(body)` (multipart) | `params` | null/"" keys stripped from body & params; `onSendProgress` streamed to `onSingleReceive` (review upload progress) |
| `getFromServer` | GET | none | `params` | null/"" params stripped; response must be a `LinkedHashMap` (JSON object) |
| `putToServer` | PUT | FormData | – | **no call site uses it** (PUT is done through `_method`) |
| `deleteFromServer` | DELETE | `FormData.fromMap({})` (empty multipart body) | `params` | must still answer with a JSON object |
| `downloadFromServer` | GET download | – | – | no call site |

FormData value encoding:
- `int` 5 becomes `"5"`.
- `double` becomes Dart `toString()`: `31.0181981`, and `100.0` becomes `"100.0"`.
- `bool` becomes `"true"`/`"false"`. It is never sent as a bool; the app always maps flags to `1`/`0`.
- `MultipartFile` becomes a file part.
- Indexed keys such as `items[0][id]` and `images[0]` are built **manually by the app** as flat keys.

### 2.4 Response handling
- On success, `CustomResponse.msg = data["message"] ?? "Your request completed succesfully"`. GET calls `.toString()` on it; POST/PUT/DELETE do not.
- `callback` receives:
  - `data["data"]` (default `attribute="data"`);
  - the **whole body** when `attribute: ''`;
  - `{}` when `data` is missing or null. A `List`-typed callback receiving `{}` throws inside `objectFromJson`, which becomes errType 2 "Something went wrong".
- Exceptions inside a callback (parse errors) are converted to a 500-style error with message "sorry_Something_went_wrong" (in debug, the exception text).
- **The `status` key is never read**. Neither is `code`, nor any other envelope field besides `message`, `data`, `errors`, `exception`, `links`/`linkss`, plus the endpoint-specific root keys listed in §3.

### 2.5 Error handling (`handleServerError`, line 363)
| Condition | errType | statusCode | msg shown |
|---|---|---|---|
| bad response whose body contains `DOCTYPE`/`<script>` or has key `exception` | 1 | real | generic "server error" (debug: raw body) |
| HTTP **401** | **3** | 401 | `data["message"] ?? ''` |
| other non-2xx (400/403/404/409/422/500…) | 2 | real | `(data["errors"] as Map).values.first.first`, else `data["message"]` |
| receive/send timeout | 0 | – | "poor connection" |
| no response (DNS / refused) | 0 | **402** (synthetic) | "no connection" |
| other Dio error with response | 1 | 402 | generic |

- errType 3 lets UI widgets (`ErrorStatusWidget`) show a **Login** button. Token refresh and automatic logout **do not exist**; the token lives until the user logs out.
- Screens only use `errType` and `msg`. **No screen branches on a specific HTTP status code**, except in the `login` failure path, which reads `is_verify` from the error body.

### 2.6 Model parsing helpers (`lib/models/base.dart`); the tolerance matrix
| Helper | Accepts | On mismatch |
|---|---|---|
| `intFromJson` | int, numeric string (`"5"`) | `5.0`, `"5.0"`, `"abc"` → **default 0** (no crash) |
| `doubleFromJson(fix?)` | int, double, numeric string | default 0.0 (no crash); `fix` rounds via `toStringAsFixed` |
| `stringFromJson` | anything (`toString()`) | null → `''`; a number becomes `"5"`, a map becomes `"{...}"` |
| `boolFromJson` | `true`, `1`, `"1"`, `"true"` → true | everything else → false |
| `dateFromJson` | ISO-8601 string (`DateTime.parse`) | default `DateTime.now()` |
| `colorFromJson` | `"#RRGGBB"` / `"#AARRGGBB"` | default black |
| `listFromJson` | List of Maps | [] |

The helpers are tolerant. **Crashes come from code outside the helpers**:
- `X.fromJson(json["k"] ?? {})` where `json["k"]` is a **List or scalar** (TypeError, because the parameter is `Map<String,dynamic>`).
- `List<T>.from((json["k"] ?? []).map(...))` where `k` is a **Map** (iterates map entries, so a TypeError).
- Direct raw reads (`json["id"]` assigned to `int`) in `RejectReasonModel`.
- Raw bool reads (rule 13).
- `response.response!.data["data"].map(...)` with no null-guard (providers).

---

## 3. API call inventory: every call the app makes

Conventions:
- `F:` = multipart form field. All form fields arrive as strings.
- `Q:` = query parameter.
- **G?** = sent only when the user is a guest (`!isAuth`).
- **A?** = sent only when the user is authenticated.
- `guest_token` is always the device id.

Response types:
- **int~** = an int or a numeric string; tolerant, but never send `x.0`.
- **dbl~** = a number or a numeric string.
- **str~** = any value, run through `toString()`.
- **bool~** = `true`, `1`, `"1"` or `"true"`.
- **RAW-…** = a direct cast, so a wrong type crashes.
- **obj|null** = must be a JSON object or `null`, never `[]`.
- `data` means `body.data` unless the row says **ROOT**.

### 3.1 Bootstrap / reference data
| # | Call site | Method & URL | Request | Response consumed |
|---|---|---|---|---|
| R1 | blocs/country/bloc.dart:33 (main.dart:47 when the `country` pref is missing; common/app_field country picker; address form) | GET `client/countries` | – | `data`: **array** of Country |
| R2 | blocs/city/bloc.dart:24 | GET `client/all_cities` when countryId==0, otherwise GET `client/country/{countryId}/cities` | – | `data`: array `{id:int~, name:str~}` |
| R3 | blocs/categories/bloc.dart:28 | GET `client/main_category` (stepper_view:29) · GET `client/get_categories` (categories tab) · GET `client/categories/{id}` (products screen: sub-categories of {id}) · GET `client/get_categories?provider_id={id}` (provider screen; the query string is baked into the path) | – | `data`: array of Category (recursive `sub_categories`). **ProviderScreen indexes `sub_categories[0]` with no check**, so every category returned for a provider must have at least one sub-category |
| R4 | blocs/count_of_values/bloc.dart:34 (nav_bar/view.dart init) | GET `client/count_of_values` | Q: `guest_token` **A?** (the condition is inverted in the app, so guests send no token) | `data`: `{count_of_cart:int~, count_of_notification:int~, default_address: Address obj\|null}` |
| R5 | config/server_gate.dart:453 (common/asset_image.dart:179) | GET `<any image URL>` (bytes, no headers) | – | Images must be **absolute http(s) URLs, publicly readable**. A string that does not start with `http` is treated as a local asset or a placeholder |

### 3.2 Auth & account
| # | Call site | Method & URL | Request (multipart) | Response consumed |
|---|---|---|---|---|
| A1 | view/auth/register/bloc/bloc.dart:27 | POST `client/register` | F: `full_name`, `password`, `email`, `country_id`, `guest_token`, `device_token` (FCM; dropped if empty), `phone` | `message` only. The next step is OTP, then A2 |
| A2 | view/auth/check_code/bloc/bloc.dart:64 (type=register) | POST `client/verify` | F: `country_id`, `phone`, `code` (4-digit string), `type` (`ios`\|`android`), `guest_token`, `device_token` | `data` → **User** (must contain `token`), stored as `user_data` |
| A3 | same, type=reset_password | POST `client/check_code` | same fields as A2 | success/`message` only. The code is reused in A7 |
| A4 | check_code/bloc/bloc.dart:70 | POST `client/resend_code` (both flows) | F: `country_id`, `phone` | `message` |
| A5 | check_code/bloc/bloc.dart:76 | POST `client/edit_number` (unauthenticated, in the register flow) | F: `old_country_id`, `old_phone`, `country_id`, `phone` | success only. The app then re-opens OTP for the new number, so the backend must send a new OTP |
| A6 | view/auth/recovery_pass/bloc/bloc.dart:26 | POST `client/forgot_password` | F: `phone`, `country_id` | success opens the OTP screen |
| A7 | view/auth/reset_password/bloc/bloc.dart:26 | POST `client/reset_password` | F: `country_id`, `phone`, `code`, `password` | `message` |
| A8 | view/auth/login/bloc/bloc.dart:55 | POST `client/login` | F: `country_id`+`phone` (only when `with_email=0`), `with_email` (`1`/`0`), `password`, `device_token`, `type`, `guest_token`, `locale` (`en`/`ar`). **App bug: email mode sends no `email` field** | success: `data` → **User** (with `token`). **Failure: the error body's `is_verify` is read as RAW `bool?`.** `false` routes to OTP (the backend should resend it); `true` or absent shows the message; an int causes an uncaught TypeError |
| A9 | login/bloc/bloc.dart:61 | POST `client/social-login` (**not triggered by any UI today**) | F: `provider_type`, `provider_id`, `locale`, `full_name`, `email`, `device_token`, `type`, `guest_token` | same as A8 |
| A10 | view/settings/bloc/bloc.dart:61 | POST `client/logout` | F: `type`, `device_token` | **ignored**; the app logs out locally regardless |
| A11 | settings/bloc/bloc.dart:67 | POST `client/is_allow_notification` (toggle, no body) | – | `data.is_allow_notification` is checked as **RAW `== true`** (JSON bool required) |
| A12 | settings/bloc/bloc.dart:73 | POST `client/update_lang` (authenticated only) | F: `locale` = `ar`\|`en` | success only |
| A13 | settings/bloc/bloc.dart:79 | DELETE `client/delete_my_account` (empty multipart) | – | success only; the body must be a JSON object |
| A14 | view/update_profile/bloc/bloc.dart:70 | POST `client/profile` | F: `full_name`, `email`, `country_id`, `phone_code`, `phone`, `avatar` (**file**, only when a new image was picked) | `data` → **User, replacing the stored user. `token` MUST be present** or the user is silently logged out. The app then restarts (Phoenix) |
| A15 | update_profile/bloc/bloc.dart:76 | POST `client/add_phone` (OTP to the new phone) | F: `phone`, `phone_code` | `message` |
| A16 | update_profile/bloc/bloc.dart:82 | POST `client/verify_phone` | F: `code`, `phone_code`, `phone` | success only |
| A17 | update_profile/bloc/bloc.dart:88 | POST `client/edit_password` | F: `old_password`, `password` (no `password_confirmation`) | `message` |
| A18 | config/firebase_notifications.dart:38 | POST **`contributor/fcm_update`** (note the prefix) | F: `type` (`android`\|`ios`), `device_token` | statusCode only. Fired at startup when authenticated and the FCM token has changed |

### 3.3 Addresses
| # | Call site | Method & URL | Request | Response |
|---|---|---|---|---|
| D1 | view/address/bloc/bloc.dart:66 | POST `client/addresses` (create) / POST `client/addresses/{id}` + F `_method=put` (update) | F: `name`, `is_default` (`1`/`0`), `full_name`, `country_id` (may be `0`), `city_id`, `postal_code` (optional), `phone_code`, `phone`, `lat` (double), `lng` (double), `location_description` | `data` → Address |
| D2 | bloc.dart:78 | GET `client/addresses` | – | `data`: array of Address (no pagination) |
| D3 | bloc.dart:88 | POST `client/addresses/{id}/is_default` | F: `is_default=1` | success only |
| D4 | bloc.dart:97 | DELETE `client/addresses/{id}` | – | success only; the body must be a JSON object |

### 3.4 Home, catalogue, providers, search
| # | Call site | Method & URL | Request | Response |
|---|---|---|---|---|
| C1 | view/nav_bar/home/bloc/bloc.dart:84 | GET `client/home` | Q: `guest_token` **G?** | `data`: array of HomeItem `{type:str, text:str, data}`, rendered by `type` (see the cell below). **UI quirk: exactly 2 sliders crashes (hard-coded `itemCount: 3`). Send 1 or at least 3.** |
| C2 | view/nav_bar/all_provider/bloc/bloc.dart:19 | GET `client/providers` | Q: `keyword`, `city_id` (both optional) | `data` **RAW array** (`.map` with no null guard) of Provider. No pagination |
| C3 | view/provider_screen/controller/bloc.dart:35 | GET `client/providers/{id}` | – | `data` → Provider. **The id may be `provider.id` (product chip) or `user_id` (provider grid; home slider `provider.user_id`).** The backend must resolve both consistently (Laravel keys on user id today; verify in the backend analysis) |
| C4 | view/products/bloc/bloc.dart:168 | GET `client/category/{categoryId}/products` (`client/category/null/products` if no category was ever set) | Q: `color_ids[i]`, `size_ids[i]` (indexed by hand), `features[i][feature_id]`, `features[i][value_id]` (empty today), `from_price`, `to_price` (Dart doubles such as `0.0` and `10000.0`), `sorted` (a `sort[].key` from C7), `provider_id` (provider screen). Empty lists and nulls are removed. **No guest_token** on page 1 | `data`: array of Product. `links.next` must be an **absolute URL that already embeds all the filters**: pages 2+ only re-add `category_id` and `guest_token` (G?) |
| C5 | products/bloc/bloc.dart:117 | GET `<links.next>` | Q: `category_id`, `guest_token` G? | same as C4. On failure the app keeps the URL and retries |
| C6 | products/bloc/bloc.dart:66 (from search/view.dart) | GET `client/products/search` | Q: `name`, `guest_token` (**always**), `type` = `product`\|`provider` | `data` is an array parsed as **Product even when type=provider** (provider results render as a list from name/image/user_id). `links.next`. Pagination is GET `<next>` with Q `name`, `type`, `guest_token` G? |
| C7 | products/bloc/bloc.dart:189 | GET `client/category/{id}/filter` | – | `data` → FilterFeatures: `max_price:dbl~` (0 → 10000), `colors:[ItemData]`, `sizes:[ItemData]`, `sort:[{key:str, value:str}]`, `features:[{id, name, is_active, ordering, values:[ItemData]}]`. Failure is silent |
| C8 | products/bloc/bloc.dart:178 (**not dispatched by any live UI**) | GET `client/flash_sale` (type=flash_sale) or GET `client/offer/{id}/products` | Q: `type`, `guest_token` G? | `data`: array of ProductDetail. **ROOT** `additionData.end_at` / `start_at` (ISO strings, parsed in a try) |
| C9 | products/bloc/bloc.dart:197 (**not dispatched**) | POST `client/flash_sale_products/{id}/remind_me` | – | `data.is_reminder` **RAW bool** (`?? false`) |
| C10 | view/product_details/bloc/bloc.dart:91 | GET **`v2/client/products/{id}`** | Q: `guest_token` **G?** | `data` → Product (with `product_details[]`). **ROOT** `products`: array of Product (related). Latent crash: re-selecting a colour reads a cached `body["product"]`, which does not exist today. `product_details` must be **non-empty** (`.first` with no check on the colour-switch path) |
| C11 | product_details/bloc/bloc.dart:106 | GET `client/rates/{productDetailId}` | – | **ROOT**: `data` array of Review; `num_of_reviews:int~`; `avg_rate:dbl~`; `five_stars`, `four_stars`, `three_stars`, `two_stars`, `one_star` as dbl~ **percentages 0–100** (the UI divides by 100) |
| C12 | view/search/controller/bloc.dart:17 | GET `client/get_search_history` | Q: `guest_token` (always) | `data`: array `{id:int~, name:str~}`. **ROOT** `popular`: array `{id, name}` |
| C13 | search/controller/bloc.dart:36 | GET `client/clear_search_history` (clearing is a **GET**) | Q: `guest_token`, `search_id` (never sent in practice) | `message` only |

C1 `type` values:
- `"sliders"`: `data` is an array of Slider.
- `"slider"`: `data` is a single Slider **object**.
- `"sub_category"`: `data` is an array of Category; a category is shown only if its `sub_categories` is non-empty.
- `"products"`: `data` is an array of Product.

### 3.5 Wishlist
| # | Call site | Method & URL | Request | Response |
|---|---|---|---|---|
| W1 | view/wishlist/bloc/bloc.dart:42 | GET `client/favourites` | Q: `guest_token` G? | `data`: array of Fav `{id:int~, price:dbl~, price_after:dbl~, is_offer:bool~, currency:str~, rate:dbl~, product: obj{id, name, media:[{id, image}]}}`. **`product.media[0]` is read with no check**, so it must be non-empty |
| W2 | wishlist/bloc/bloc.dart:56 (also common/fav_icon.dart, products list item) | POST `client/products/{id}/fav` (toggle, no body) | Q: `guest_token` G? | `data.is_fav` **RAW bool**; an int makes the call fail. `{id}` is a **product-detail id** (`ProductDetailsModel.id` / `FavModel.id`) |

### 3.6 Cart, coupon, checkout, payment
All cart calls go through `CartBloc._repo` (view/nav_bar/cart/bloc/bloc.dart:75):
- The wire request is **always HTTP POST** to `client/<path>`.
- The logical verb is sent as F `_method`.
- `guest_token` G? is sent in the body **and** the query.
- `attribute:''` means the response is parsed from the **ROOT** as Cart.

| # | Trigger | Logical call | Wire request | Response |
|---|---|---|---|---|
| K1 | cart.dart:43,66,477,509; shipping.dart:47,60,73; add_coupon_item.dart:63 | get cart | POST `client/carts`, F `_method=GET` | ROOT → Cart |
| K2 | product_details/components/add_cart_btn.dart:249 | add to cart | POST `client/carts`, F `_method=POST`, `provider_product_detail_id`, `quantity` | ROOT → Cart (the success popup shows `total_price`) |
| K3 | cart/components/update_cart_widget.dart:27 | change qty | POST `client/carts/update_count`, F `_method=PUT`, `cart_product_id` (**cart item id**), `count` | ROOT → Cart |
| K4 | cart.dart:144 | remove item | POST `client/carts/{cartItemId}`, F `_method=DELETE` | ROOT → Cart |
| K5 | cart/bloc/bloc.dart:99 | apply coupon | POST `client/check_coupon`, F `code` (**lower-cased**), `guest_token` G?; Q `guest_token` G? | ROOT → Cart. Acceptance is decided on 2xx alone. On error, `errors`/`message` is shown under the field |
| K6 | orders/bloc/repository.dart:56 | reorder | POST `client/carts/reorder/{orderId}` (empty) | success only, then the app pushes the cart |
| K7 | cart/bloc/bloc.dart:90 (payment.dart confirm) | create order | POST `client/orders`, F: `address_id`, `pay_type` = **`cash` (default) \| `card` \| `wallet`** (`installment` is dead code), `code` (only if `invoice.coupon_price > 0`), `note` (optional). No guest_token (login is enforced before checkout) | `data` → Order. **`data.pay_type` must echo `"card"`** for the Tap SDK to launch |
| K8 | payment.dart:86 and single_order.dart:301 → orders/bloc/repository.dart:29 | confirm card payment | POST `client/orders/{id}/is_payment`, F: **`transactionId`** (camelCase; the Tap `source_id`) | `data` → Order. The checkout flow fires it without waiting and ignores the response |

Cart (ROOT) shape, built by `CartModel.fromJson(root)` and `InvoiceModel.fromJson(root)`:
```jsonc
{
  "message": "…",
  "data": {                          // obj|null — NEVER [] (crash)
    "id": 12,                         // int~ (0 ⇒ no cart)
    "offer_status": "…", "offer_id": 0,
    "items": [ CartItem, … ]
  },
  "count_of_cart": 3,                 // int~ (badge)
  "coupon_price": 0, "offer_price": 0, "discount": 0,     // dbl~
  "currency": "SAR",
  "vat_percentage": 15,               // int~ (NOT 15.0 → would read 0)
  "vat_price": 0, "shipping_price": 0,                    // dbl~ (shipping 0 ⇒ "free")
  "total_item_price_before_discount": 0,                  // dbl~ (fallback key "total_product" if 0)
  "total_item_price_after_discount": 0,
  "total_price": 0                    // dbl~ (rounded 3 dp)
}
```

### 3.7 Orders, returns, reviews
| # | Call site | Method & URL | Request | Response |
|---|---|---|---|---|
| O1 | orders/bloc/repository.dart:10 (bloc:51) | GET `client/orders` | Q: `status` = an `available_status[].key` (omitted for "All") | `data`: array of Order. **ROOT** `available_status`: array `{id:int~, key:str~, value:str~ (tab label), status:[any→toString]}`. Next page is read from **ROOT `linkss.next`** (app typo); Laravel sends none today, so only page 1 loads |
| O2 | repository:10 (bloc:73) | GET `<linkss.next>` | Q: `status` | same |
| O3 | repository:20 (bloc:86) | POST `client/orders/cancel_order/{id}` | F: `reject_reason_id` (int), `rejected_reason` (free text, optional), `status=client_cancel` | `data` → Order (replaces the card) |
| O4 | repository:38 | GET `client/orders/{id}` | – | `data` → Order |
| O5 | repository:46 | POST `client/return_orders` | F: `order_id`, `text`, `emoji` (1–5, optional), `items[i][id]` (**order item id**), `items[i][quantity]`, `images[i]` (**files**, at least one) | `data` → Order |
| O6 | repository:62 | GET `client/reject_reasons` | – | `data`: array **`{id: RAW int, name: RAW non-null String}`**. A string id or a null name fails the call |
| V1 | view/reviews/bloc/bloc.dart:66 | POST `client/rates` | F: `rate` (int; **may be `0`**), `order_id`, `provider_product_detail_id`, `emoji` (1–5, optional), `review` (optional), `images[i]` (files). `rate_title_id` is NOT sent | `message` only |
| V2 | reviews/bloc/bloc.dart:74 | GET `client/my_rates` | – | `data`: array of Rate `{id, review, rate:dbl~, provider_product: obj{name, media: obj{image}}}`. **`provider_product.media` must be an OBJECT; an array crashes the parse.** Pagination is effectively unused |
| V3 | reviews/bloc/bloc.dart:84 | GET `client/rate_titles` | – | `data`: array `{id, title}` |

### 3.8 Notifications, static pages, contact, vouchers, wallet
| # | Call site | Method & URL | Request | Response |
|---|---|---|---|---|
| N1 | view/notifications/bloc/bloc.dart:78 | GET `client/notifications` | – | `data`: array of Notification. First page reads its next link from **ROOT `linkss.next`** (typo), so pagination never starts while the backend sends `links` |
| N2 | same (pagination) | GET `<next>` | – | `data`; next is read from `links.next` |
| N3 | bloc.dart:94 | GET `client/notifications/{id}` (**marks as read via GET**) | – | JSON object |
| N4 | bloc.dart:88 | DELETE `client/notifications/{id}` (string/UUID id) | – | JSON object |
| S1 | view/static_pages/bloc/bloc.dart:30 | GET `client/about` \| `client/policy` \| `client/terms` | – | `data`: **array** `{id, title, desc (HTML), image (URL or "")}` |
| S2 | static_pages/contact_us_bloc/bloc.dart:51 | GET `client/contact` | – | `data` object (fields below) |
| S3 | contact_us_bloc/bloc.dart:60 | POST `client/contact` | F: `full_name`, `phone`, `content`, `email` | `message` |
| S4 | view/voucher/bloc/bloc.dart:53 | GET `client/coupons` (+ `<links.next>`) | – | `data`: array `{id, image, code (shown upper-cased), discount_amount:str~}`; `links.next` |
| P1 | view/wallet/bloc/bloc.dart:117 | GET `client/wallet_transations` (sic) | – | `data`: array of WalletTx. **ROOT `balance`** goes through `double.parse(x.toString())`, so a non-numeric value crashes. **ROOT `currency`** is read as **RAW String or null** |
| P2 | wallet/bloc/bloc.dart:57 | GET `client/all_transations` (sic) | – | `data`: array of WalletTx |
| P3 | wallet/bloc/bloc.dart:126 | POST `client/charge` | F: `amount` (Dart double, e.g. `"150.0"`), `transaction_id` (Tap `source_id`) | `message`; the balance is incremented locally |
| P4 | wallet/bloc/bloc.dart:107 | POST `client/withdrawals` | F: `amount` (raw text), `bank_name`, `account_number` (**contains spaces**), `iban` | `message` |

S2 `client/contact` response fields:
- `lat:dbl~` and `lng:dbl~`. When both are 0 the map is hidden.
- `description_location`, `phone`, `email`, `whatsapp`, `ios_link`, `android_link`, `website_link`.
- `social`: an object with `facebook`, `twitter`, `instagram`, `youtube`, `pinterest`. Each is shown only if it starts with `http`.

### 3.9 Non-backend network calls
| Call | Purpose |
|---|---|
| GET `https://aywan-alqasim-default-rtdb.firebaseio.com/base_url_client.json` (server_gate.dart:478) | Base-URL bootstrap. **Dead while the hard-coded line is active** |
| GET `https://ewanapp-119ff-default-rtdb.firebaseio.com/payment_mode.json` (go_sell_service.dart:167) | Tap SDK mode: `"sandbox"` → Sandbox; `"none"` → null, so the session fails on `mode!` and shows an error toast; anything else → Production. This works as a remote kill-switch and must stay reachable |
| Tap goSell SDK | card capture (§4.3) |
| Google Maps tiles; on-device geocoding | §4.4 |

### 3.10 Endpoints referenced only in commented-out code (NOT required)
`client/generate_token/{id}` (Paymob), `client/cart`, `client/cart/update_count`, `client/delete_item/{id}`, `client/get_category`, `app/order/{id}/is_payment`.

---

## 4. Push notifications, deep links, payments, maps

### 4.1 FCM
- **Firebase project:** `ewanapp-119ff` (sender `878773819343`).
  - Android app id: `1:878773819343:android:daa6240ca7d0067a58a4ba`.
  - iOS app id: `1:878773819343:ios:b0d9eb25c98e294158a4ba`.
  - API keys are redacted.
- **iOS setup:** entitlement `aps-environment = development`; `UIBackgroundModes` are fetch and remote-notification.
- **No topic subscriptions.** Pushes target device tokens only.
- **How the device token reaches the backend:**
  1. As F `device_token` plus `type` (`android`/`ios`) on `client/register`, `client/verify`, `client/check_code`, `client/login`, `client/social-login` and `client/logout`.
  2. Through POST `contributor/fcm_update {type, device_token}` at startup, when the user is authenticated and the token differs from the cached `device_token` pref.
  - There is no `onTokenRefresh` listener.
- **Payload keys read:**
  - `notification.title` and `notification.body` are shown as an Android foreground local notification.
  - `notification.android.channelId` is used as the channel (default `Ewan`).
  - `notification.android.sound` is used as `https://www{sound}`.
  - `data.notify_type == "provider"` on a foreground message refreshes the orders list and the open single order (`orders.dart:41`, `single_order.dart:54`).
- **Notification tap:** `onMessageOpenedApp` and local taps **always** open `navBar` at index 3, without looking at `data`. The stepper screen routes taps to index 2.
- **Background handler:** does nothing.
- **Data-only messages show nothing on Android** (the display requires a `notification` block), so the backend must send `notification`.
- **In-app list (N1) tap:**
  - If `key` equals a registered route name (e.g. `/product_details`), the app pushes that route with `{"id": key_id}`.
  - Otherwise, if `order_id != 0`, it opens the single order.
  - `is_readed` drives the read styling.

### 4.2 Deep links / dynamic links
- **None are active.**
  - `firebase_dynamic_links` is commented out (`config/dynamic_link.dart`; it used the old `ewanclient.page.link` domain and package `com.ewan.ewanclient`).
  - There are no http/app-link intent filters and no associated domains.
- **Server-driven navigation** comes only from:
  - the notification `key`, `key_id` and `order_id` fields;
  - the home slider `category_id`, which opens products;
  - the home slider `provider.user_id`, which opens the provider screen.
- **Store links** for rate/share are hard-coded: Play `com.ewan.ewanclient`, App Store `id6475346826`.

### 4.3 Payments (`lib/payments`)
- **Active gateway: Tap Payments via `go_sell_sdk_flutter`** (`payments/go_sell/go_sell_service.dart`).
  - `configureApp(bundleId 'com.ewanapp.ewan', production/sandbox secret keys <REDACTED, hard-coded per platform>, lang 'ar')`.
  - Session settings:
    - mode PURCHASE, **currency `SAR`**;
    - amount = order `total_price` or the wallet top-up amount;
    - customer = stored user (email, phone code, phone, first and last name);
    - merchantID `52149141`;
    - 3DS required;
    - `postURL "https://tap.company"` (a placeholder);
    - Apple Pay merchant `merchant.lawerApp`.
  - **No backend webhook or callback URL is set by the app.**
  - On `sdk_result == "SUCCESS"`, the app sends Tap's **`source_id`** to the backend:
    - order payment: POST `client/orders/{id}/is_payment`, F `transactionId=<source_id>` (K8);
    - wallet top-up: POST `client/charge`, F `transaction_id=<source_id>`, `amount` (P3).
  - The backend therefore has to create or verify the Tap charge from `source_id`. Whether today's Laravel does this must be checked in the backend analysis.
  - The SDK mode comes from Firebase RTDB `payment_mode.json` (§3.9).
- **Paymob** (`payments/paymob/*`: iframe, `client/generate_token/{id}`, EGP) is fully commented out.
- **PayTabs** (`payments/paytaps/paytaps_service.dart`, STC Pay) is fully commented out. Its keys are still present in the comments and are redacted here.
- **Backend contract:**
  - `pay_type` values the backend must accept: `cash`, `card`, `wallet`.
  - "Unpaid" is detected as `is_payment == "not_paid"`, and the label comes from `is_payment_trans`.
  - The "Pay" button on a single order needs `status=='pending'`, the order unpaid, and `pay_type=='card'`.

### 4.4 Maps / location
- **Google Maps SDK.** The API key is hard-coded in `AndroidManifest.xml` and `AppDelegate.swift` (redacted).
- **Where it is used:** the address form and location picker (`common/pick_location.dart`, default centre 31.0181981, 31.3884665), and Contact Us (company `lat`/`lng`).
- **Reverse geocoding happens on the device** (`geocoding`). The resulting text is posted as `location_description`; there is no backend geo call.
- **GPS** comes from the `location` plugin and is cached for 25 hours in `location_data`.
- **"Open in maps"** uses `https://www.google.com/maps/search/?api=1&query=lat,lng`.

---

## 5. Per-screen business function & calls
| Screen | Business function | Calls |
|---|---|---|
| SplashView | 4 s splash; loads `user_data`; always goes to navBar index 0 | (R1 at app start if no `country` pref; A18 at startup) |
| StepperView | "what are you looking for" main-category picker; stores the `category` pref | R3 `client/main_category` |
| LoginView | phone+country or email, plus password; guest entry | A8 (→ OTP if `is_verify=false`) |
| RegisterView | sign-up: name (regex), email, phone, password | A1 → CheckCode |
| CheckCodeView | 4-digit OTP for register or reset; resend after 60 s; change number | A2/A3, A4, A5 |
| RecoveryPassView / ResetPasswordView | forgot password → OTP → new password | A6 → A3 → A7 |
| NavBarView | 5 tabs: Home, Providers, Categories, Notifications, Profile | R4 |
| HomeView | server-driven sections: sliders, sub-category rows, product rails | C1 |
| AllProvidersView | store grid with keyword search (700 ms debounce) and city filter | C2, R2 |
| CategoriesView | category grid → products | R3 `client/get_categories` |
| ProductsView | sub-category tabs, sort, price filter, grid/list toggle, infinite scroll | R3 `client/categories/{id}`, C7, C4, C5, W2 |
| ProviderScreen | single store: categories → sub-categories → products | C3, R3 `?provider_id`, C4/C5 with `provider_id` |
| SearchView | product or provider search; history and popular searches; camera OCR | C6, C12, C13 |
| ProductDetailsView | images; colour/size variant; quantity; reviews preview; related products; size guide; return policy (HTML); add to cart; favourite | C10, K2, W2 |
| ProductReviewsView | rating distribution and reviews | C11 |
| CartView | items, quantity stepper, delete, coupon, invoice, checkout gate (`cantCheckout` if any `product_detail.quantity < quantity`) | K1, K3, K4, K5, D2 |
| ShippingView | choose or add the default address; cart is re-fetched for the shipping price | D1–D3, K1 |
| BillView | review items, address, coupon, notes | K5 |
| PaymentMethodView | card / cash / wallet → create order → Tap SDK for card | K7, Tap, K8 |
| ConfirmationView | success screen; "track" opens the single order | – |
| InstallmentPayment | static form, **no server call** (dead feature) | – |
| MyOrders | status tabs from `available_status`; cancel with reason; reorder | O1/O2, O6, O3, K6 |
| SingleOrder | tracking (`order_status[]`), address, invoice, cancel, pay by card, return, rate items | O4, O6, O3, Tap + K8 |
| ReturnOrderView | choose items and quantities, photos, reason, emoji | O5 |
| AddReviewView | stars, emoji, photos, comment for an order item | V3, V1 |
| MyReviewsView | list of the user's reviews | V2 |
| NotificationView | list; swipe to delete; tap = mark read + navigate | N1–N4 |
| ProfileView | menu (orders, wishlist, settings, vouchers, reviews, addresses, share, wallet, about, contact, rate app) | – |
| UpdateProfileView | edit name, email, avatar; phone change with OTP | A15, A16, A14 |
| UpdatePasswordView | change password | A17 |
| SettingsView | notifications toggle, dark mode, language, delete account, logout | A11, A12, A13, A10 |
| AboutAppPages / StaticPage | about, return policy, terms (HTML) | S1 |
| ContactUs | company contacts, map, social links; contact form | S2, S3 |
| AddressesView / AddresseView / PickLocationView | address CRUD, map pin, default flag | D1–D4, R1, R2 |
| VoucherView | coupon list; tap copies the code | S4 |
| WalletView / TransactionsView / WithdrawWallet | balance, transactions, Tap top-up, withdrawal request | P1, P2, Tap + P3, P4 |
| Wishlist | favourites; remove; open product | W1, W2 |
| SuccessflyPage, GalleryImagesView, SizeGuide | UI only | – |

---

## 6. Consolidated contract expectations (entity → field → Dart type)

Notation is the same as §3. Keys the app does not read are ignored, so extra keys are safe.

**User** (A2, A8, A9, A14; persisted locally):
```
id:int~  full_name:str~  phone_code:str~ (e.g. "966", no "+")  phone:str~  email:str~
avatar:str~ (absolute URL; missing → logo asset)  country: Country obj|null
is_allow_notification:bool~  token:str~ (bare; REQUIRED on every user-returning response)
```
**Country**: `id:int~, name:str~, phone_code:str~, flag:str~ (URL)`
**City**: `id:int~, name:str~`
**Category**: `id:int~, name:str~, name_ar:str~, name_en:str~, image:str~, have_layers:bool~, sub_categories: array<Category>|null`
**Address**: `id:int~, name, full_name, phone_code, phone, postal_code:str~, is_default:bool~, country: Country obj|null, city: City obj|null, lat:dbl~ (default 31.0181981), lng:dbl~ (default 31.3884665), location_description:str~`. Note that lat, lng and description sit at the **address root**.
**Slider**: `id:int~, image:str~, type:str~, category_name:str~, category_id:int~, provider: obj|null {user_id:int~}`
**HomeItem**: `type: "sliders"|"slider"|"sub_category"|"products", text:str~, data: array|object (by type)`
**Provider**: `id:int~, user_id:int~, store_name:str~, image:str~ (missing → logo), email, phone_code, phone, location_instruction, location_description:str~, country: obj|null, city: obj|null, category: Category obj|null, lat:dbl~, lng:dbl~, is_open:bool~`
**Product (ProductsModel)**:
```
id:int~  name:str~ (overridden by product_details[0].name when non-empty)  user_id:int~
provider: obj|null {id:int~}   store: obj|null {store_name:str~, image:str~}
store_name:str~  image:str~  size_guide:str~ (image URL)  desc:str~  return_policy:str~ (HTML)
color: array<ItemData>  media: array<{image:str~}>  reviews: array<Review>
product_details: array<ProductDetail> (keep non-empty)
```
**ProductDetail**:
```
id:int~ (cart add / favourite / reviews key)  product_id:int~  name:str~
price:dbl~ (2dp)  price_after:dbl~ (2dp; >0 ⇒ on sale)  currency:str~
quantity:int~ (stock; <=0 ⇒ sold out; also the max qty)  image:str~ (fallback media[0].image)
media: array<{image: RAW String|null}>  is_fav:bool~  rate:dbl~ (2dp)  num_of_reviews:int~
size: ItemData obj|null  color: ItemData obj|null
features: array<{feature: ItemData obj, value: ItemData obj}>  reviews: array<Review>
```
**ItemData**: `id:int~, name:str~ (falls back to key "value", which must then be a String), desc:str~ (HTML), hex:str~ "#RRGGBB" (its presence marks a colour), image:str~`
**Review**: `id:int~, rate:dbl~, review:str~, created_at:str~ (displayed raw), images: array<{url:str~}>, user: obj|null {full_name:str~}`
**CartItem** (also Order `items[]`): `id:int~ (cart item or order item id), name:str~, price:dbl~, quantity:int~, total_price:dbl~, comment:str~, rate:dbl~ (0 ⇒ not rated yet), status:str~ (return status, used as a translation key), details_of_return_item: obj|null {id, status, note, price, quantity, status_trans}, product_detail: ProductDetail obj|null`
**Invoice** (Cart ROOT; Order `price_details`): see §3.6.
**Order**:
```
id:int~  status:str~  status_trans:str~  desc_status_trans:str~  icon:str~
pay_type:str~ ("cash"|"card"|"wallet")  is_payment: string compared RAW (== "not_paid" ⇒ unpaid)
is_payment_trans:str~  currency:str~ (fallback items[0].product_detail.currency)
note:str~  created_at:str~ (displayed raw)  distance:dbl~  item_returned:bool~
total_price:dbl~ (default price_details.total_price)  price_details: Invoice obj|null
address: Address obj|null  media: array<{image}> (fallback = item images)  items: array<CartItem>
return_order: obj|null {id:int~ (≠0 ⇒ has a return), status, note, price, quantity, status_trans}
return_order_items: array<{status:str, item: CartItem obj (REQUIRED non-null)}>
order_status: array<{key, value, desc, status ("in_progress"|"done"|other), icon}>
```
Order-status literals used by the client:
- `pending`: cancel is allowed; pay is allowed if `pay_type` is card and the order is unpaid.
- `finished`: return is allowed only when there is no existing return and `return_order_items` is empty. Rating is allowed.
- Reorder is allowed for: `provider_rejected`, `provider_cancel`, `client_cancel`, `delivered`, `finished`.
- Cancel sends `client_cancel`.
- `available_status[].key` values are echoed back verbatim as `?status=`.

**Order-status tab** (O1 ROOT `available_status[]`): `id:int~, key:str~, value:str~, status: array<any>`
**RejectReason**: `id: RAW int, name: RAW non-null String`
**Notification**:
- `id:str~`: a **string id (UUID)** used in the read and delete URLs.
- Strings (str~): `title`, `body`, `created_time` (displayed raw), `created_at`, `status`, `notify_type`.
- `key:str~`: a route name, or empty.
- `key_id:int~`, `order_id:int~`.
- `read_at`: an ISO string or null.
- `is_readed:bool~`.

**Rate** (my reviews): `id:int~, review:str~, rate:dbl~, provider_product: obj|null {name:str~, media: obj|null {image:str~}}` (here `media` is an **object**)
**RateTitle**: `id:int~, title:str~`
**Static page**: `id:int~, title:str~, desc:str~ (HTML), image:str~`
**Contacts**: see §3.8 (S2).
**Voucher**: `id:int~, image:str~, code:str~, discount_amount:str~`
**WalletTx**: `id:int~, amount:dbl~, currency:str~, create_at:str~ (sic; displayed raw), type:str~ ("charge" ⇒ deposit/green, anything else ⇒ outgoing/red), object: obj|null {key:str~}`
**Fav**: see W1. **FilterFeatures**: see C7. **SearchHistory**: `id:int~, name:str~`. **CountOfValues**: see R4.

**Pagination contract:**
- The app never reads `meta`, `current_page` or `last_page`. It only reads the next link as an **absolute URL string or null**.
- `links` must be an object or absent; `next` must be a string or null.
- Endpoints that read `links.next`: C4/C5, C6, S4, N2 (page 2 and later), V2 page 1.
- Endpoints that read the misspelt `linkss.next`: O1/O2, N1, V2 (page 2 and later).
  - Sending `linkss` from the backend would *enable* pagination on these screens.
  - Omitting it keeps today's single-page behaviour.

---

## 7. Known client defects that constrain the backend (do not "fix" them server-side by changing shapes)
1. The `linkss` typo (orders, notifications page 1, reviews page 2+).
2. Email login sends no `email` field.
3. `count_of_values` sends `guest_token` only when the user is authenticated (inverted condition).
4. Home crashes on exactly 2 sliders.
5. The product colour cache reads `body["product"]`, a latent crash.
6. ProviderScreen needs `sub_categories[0]` on every provider category.
7. Wishlist needs `product.media[0]`.
8. `client/providers/{id}` is called with both the provider id and the user id.
9. `RejectReasonModel` uses raw casts.
10. `is_verify`, `is_fav`, `is_reminder` and `is_allow_notification` are read as raw bools.
11. A review with `rate=0` can be submitted.
12. The withdrawal `account_number` contains spaces.
13. The error widget crashes for errType > 4. Only 0–4 are ever produced.
14. A failed wallet charge emits no state.
15. Both card-payment `is_payment` calls ignore the response.
16. The PUT/DELETE wrappers read `response.data["message"]` with no type check, so a non-object body crashes.

## 8. Security observations (values redacted)
- Hard-coded in the client and therefore extractable from installed apps:
  - **Tap live and sandbox secret keys** (`go_sell_service.dart`). These should be rotated. The backend must verify Tap charges server-side and must not trust the client.
  - PayTabs server and client keys (in commented-out code).
  - The Google Maps API key.
  - The Firebase API keys.
- TLS certificate validation is disabled globally (`MyHttpOverrides.badCertificateCallback => true`).
- Guest identity is just the device id (`guest_token`), which is spoofable.
- The base URL and the payment mode are controlled by public Firebase RTDB JSON files. Their write rules should be locked down.

---

## 9. Assets (by folder)
| Folder | Files | Content |
|---|---|---|
| `assets/fonts` | 10 | Inter (5 weights, .ttf), Montserrat (5 weights, .otf) |
| `assets/images` | 24 | flags (egypt, sa, united_states), empty-state PNGs, `rate_index_1..5.png` emoji ratings, sold-out overlays (ar/en), success images |
| `assets/langs` | 2 | `en-USA.json`, `ar-SA.json` (296 keys; `lang` = `en`/`ar` → `Accept-Language`) |
| `assets/loattie` | 8 | Lottie JSONs (error, favourite, info, internet, loading_btn, loading_cart, loading_cart_ecommerce) + `path_lottie.text` |
| `assets/svg` | 68 | UI icons, logos (`logo.png`, `Logo-rect.png`), social icons, order-status icons |

---

## 10. Appendix: files read
How the files were read:
- **Core files, read in full directly:** `lib/config/*`, `lib/models/*`, `lib/blocs/*`, every `lib/view/**/bloc|controller|repository` file, `lib/payments/*`, `lib/routes/*`, `lib/helper/*`, `main.dart`, `injection_container.dart`, `firebase_options.dart`, plus the platform configs.
- **View, UI, common and testing files:** read in full by four parallel read-only passes:
  - address / auth / cards / intro / notifications;
  - nav_bar/**;
  - orders / product_details / products / provider_screen;
  - reviews / search / settings / static_pages / update_profile / voucher / wallet / wishlist / common / testing.
- **Cross-check:** every `ServerGate`, `Dio()` and `StartXxxEvent(` call site was confirmed with grep.
- **Generated files:** `lib/gen/*` (FlutterGen asset/font accessors and easy_localization keys) were scanned; they contain no network logic.
- **Skipped:** `build/` and `.dart_tool/`.
- **Uncommitted local edits in the Flutter repo** (not present in builds on phones):
  - `lib/config/server_gate.dart`: BASE_URL changed to `http://10.0.2.2:8000/api`.
  - `android/app/src/debug/AndroidManifest.xml`: cleartext traffic enabled.

| File | Lines |
|---|---|
| `lib/blocs/categories/bloc.dart` | 36 |
| `lib/blocs/categories/events.dart` | 7 |
| `lib/blocs/categories/states.dart` | 17 |
| `lib/blocs/city/bloc.dart` | 31 |
| `lib/blocs/city/events.dart` | 8 |
| `lib/blocs/city/states.dart` | 17 |
| `lib/blocs/count_of_values/bloc.dart` | 44 |
| `lib/blocs/count_of_values/events.dart` | 8 |
| `lib/blocs/count_of_values/states.dart` | 14 |
| `lib/blocs/country/bloc.dart` | 40 |
| `lib/blocs/country/events.dart` | 7 |
| `lib/blocs/country/states.dart` | 17 |
| `lib/blocs/theme/bloc.dart` | 26 |
| `lib/blocs/theme/events.dart` | 7 |
| `lib/blocs/theme/state.dart` | 11 |
| `lib/cmd.txt` | 30 |
| `lib/common/app_alerts.dart` | 791 |
| `lib/common/app_bar.dart` | 75 |
| `lib/common/app_field.dart` | 249 |
| `lib/common/asset_image.dart` | 354 |
| `lib/common/border_app_field.dart` | 129 |
| `lib/common/btn.dart` | 212 |
| `lib/common/cart_icon.dart` | 70 |
| `lib/common/categories_list.dart` | 72 |
| `lib/common/empty_widget.dart` | 35 |
| `lib/common/error_status_widget.dart` | 95 |
| `lib/common/fav_icon.dart` | 80 |
| `lib/common/gallery_images_view.dart` | 97 |
| `lib/common/loading_app.dart` | 136 |
| `lib/common/loading_shimmer.dart` | 307 |
| `lib/common/map_utils.dart` | 17 |
| `lib/common/multi_image_picker.dart` | 1 |
| `lib/common/nav_bar.dart` | 187 |
| `lib/common/phoneix.dart` | 32 |
| `lib/common/pick_location.dart` | 240 |
| `lib/common/pin_code.dart` | 169 |
| `lib/common/rating_bar.dart` | 32 |
| `lib/common/selected_item.dart` | 53 |
| `lib/common/selection_list.dart` | 81 |
| `lib/common/social_widget.dart` | 85 |
| `lib/common/successfly_page.dart` | 63 |
| `lib/common/vedio_pleyer.dart` | 86 |
| `lib/config/dynamic_link.dart` | 72 |
| `lib/config/firebase_crashlytics.dart` | 48 |
| `lib/config/firebase_notifications.dart` | 216 |
| `lib/config/local_auth.dart` | 66 |
| `lib/config/server_gate.dart` | 625 |
| `lib/config/social_auth_services.dart` | 128 |
| `lib/firebase_options.dart` | 70 |
| `lib/gen/assets.gen.dart` | 596 |
| `lib/gen/fonts.gen.dart` | 42 |
| `lib/gen/locale_keys.g.dart` | 347 |
| `lib/helper/extintions.dart` | 156 |
| `lib/helper/fake.dart` | 104 |
| `lib/helper/flash_helper.dart` | 146 |
| `lib/helper/flavor_environment.dart` | 93 |
| `lib/helper/location_helper.dart` | 156 |
| `lib/helper/loger.dart` | 81 |
| `lib/helper/route.dart` | 70 |
| `lib/helper/text_formatter.dart` | 26 |
| `lib/helper/theme.dart` | 304 |
| `lib/injection_container.dart` | 64 |
| `lib/main.dart` | 283 |
| `lib/models/address.dart` | 30 |
| `lib/models/base.dart` | 173 |
| `lib/models/cart.dart` | 64 |
| `lib/models/category.dart` | 41 |
| `lib/models/city.dart` | 12 |
| `lib/models/contacts.dart` | 58 |
| `lib/models/count_of_values.dart` | 13 |
| `lib/models/country.dart` | 23 |
| `lib/models/filter_features.dart` | 33 |
| `lib/models/flash_sale.dart` | 30 |
| `lib/models/geo_location.dart` | 22 |
| `lib/models/histroy_search.dart` | 11 |
| `lib/models/home.dart` | 28 |
| `lib/models/invoice.dart` | 31 |
| `lib/models/notification.dart` | 40 |
| `lib/models/order.dart` | 99 |
| `lib/models/order_status.dart` | 16 |
| `lib/models/paymob.dart` | 18 |
| `lib/models/product.dart` | 151 |
| `lib/models/product_attributes.dart` | 46 |
| `lib/models/product_detail_reviews.dart` | 95 |
| `lib/models/provider.dart` | 288 |
| `lib/models/rate.dart` | 36 |
| `lib/models/rate_titles.dart` | 14 |
| `lib/models/reject_reasons.dart` | 13 |
| `lib/models/slider.dart` | 16 |
| `lib/models/static.dart` | 14 |
| `lib/models/user.dart` | 77 |
| `lib/models/voucher.dart` | 14 |
| `lib/models/wallet.dart` | 16 |
| `lib/payments/go_sell/go_sell_service.dart` | 182 |
| `lib/payments/paymob/bloc.dart` | 36 |
| `lib/payments/paymob/events.dart` | 37 |
| `lib/payments/paymob/iframe.dart` | 113 |
| `lib/payments/paymob/states.dart` | 14 |
| `lib/payments/paytaps/paytaps_service.dart` | 103 |
| `lib/routes/app_routes.dart` | 125 |
| `lib/routes/navigator_m.dart` | 1 |
| `lib/routes/routes.dart` | 49 |
| `lib/testing/save_state_handler.dart` | 151 |
| `lib/testing/timer_counter.dart` | 87 |
| `lib/testing/view.dart` | 113 |
| `lib/view/address/add_and_edit_view.dart` | 357 |
| `lib/view/address/addresses_view.dart` | 266 |
| `lib/view/address/bloc/bloc.dart` | 100 |
| `lib/view/address/bloc/events.dart` | 69 |
| `lib/view/address/bloc/states.dart` | 36 |
| `lib/view/auth/check_code/bloc/bloc.dart` | 79 |
| `lib/view/auth/check_code/bloc/events.dart` | 77 |
| `lib/view/auth/check_code/bloc/states.dart` | 35 |
| `lib/view/auth/check_code/view.dart` | 254 |
| `lib/view/auth/login/bloc/bloc.dart` | 64 |
| `lib/view/auth/login/bloc/events.dart` | 56 |
| `lib/view/auth/login/bloc/states.dart` | 20 |
| `lib/view/auth/login/view.dart` | 193 |
| `lib/view/auth/recovery_pass/bloc/bloc.dart` | 29 |
| `lib/view/auth/recovery_pass/bloc/events.dart` | 18 |
| `lib/view/auth/recovery_pass/bloc/states.dart` | 14 |
| `lib/view/auth/recovery_pass/view.dart` | 118 |
| `lib/view/auth/register/bloc/bloc.dart` | 30 |
| `lib/view/auth/register/bloc/events.dart` | 29 |
| `lib/view/auth/register/bloc/states.dart` | 14 |
| `lib/view/auth/register/view.dart` | 168 |
| `lib/view/auth/reset_password/bloc/bloc.dart` | 29 |
| `lib/view/auth/reset_password/bloc/events.dart` | 20 |
| `lib/view/auth/reset_password/bloc/states.dart` | 14 |
| `lib/view/auth/reset_password/reset_password.dart` | 124 |
| `lib/view/cards/address_item.dart` | 129 |
| `lib/view/cards/flash_sale_product_item.dart` | 269 |
| `lib/view/cards/order_detail_info.dart` | 64 |
| `lib/view/cards/order_product_item.dart` | 259 |
| `lib/view/cards/order_status_widget.dart` | 72 |
| `lib/view/cards/profile_item.dart` | 68 |
| `lib/view/cards/shimmer/grid_product_list.dart` | 25 |
| `lib/view/cards/shimmer/list_products.dart` | 84 |
| `lib/view/cards/shimmer/voucher_item.dart` | 60 |
| `lib/view/intro/components/item_category.dart` | 68 |
| `lib/view/intro/register_or_signin_view.dart` | 117 |
| `lib/view/intro/splash_view.dart` | 66 |
| `lib/view/intro/steper_pages_view.dart` | 127 |
| `lib/view/intro/stepper_view.dart` | 95 |
| `lib/view/nav_bar/all_provider/bloc/bloc.dart` | 33 |
| `lib/view/nav_bar/all_provider/bloc/events.dart` | 10 |
| `lib/view/nav_bar/all_provider/bloc/states.dart` | 13 |
| `lib/view/nav_bar/all_provider/view.dart` | 209 |
| `lib/view/nav_bar/cart/bloc/bloc.dart` | 212 |
| `lib/view/nav_bar/cart/bloc/events.dart` | 104 |
| `lib/view/nav_bar/cart/bloc/states.dart` | 105 |
| `lib/view/nav_bar/cart/components/add_coupon_item.dart` | 99 |
| `lib/view/nav_bar/cart/components/get_offers.dart` | 97 |
| `lib/view/nav_bar/cart/components/invoice_widget.dart` | 113 |
| `lib/view/nav_bar/cart/components/update_cart_widget.dart` | 119 |
| `lib/view/nav_bar/cart/view/bill.dart` | 229 |
| `lib/view/nav_bar/cart/view/cart.dart` | 526 |
| `lib/view/nav_bar/cart/view/confirmation.dart` | 117 |
| `lib/view/nav_bar/cart/view/installment_payment.dart` | 199 |
| `lib/view/nav_bar/cart/view/payment.dart` | 205 |
| `lib/view/nav_bar/cart/view/shipping.dart` | 130 |
| `lib/view/nav_bar/categories/bloc/bloc.dart` | 48 |
| `lib/view/nav_bar/categories/bloc/events.dart` | 7 |
| `lib/view/nav_bar/categories/bloc/states.dart` | 19 |
| `lib/view/nav_bar/categories/components/categories_loading.dart` | 26 |
| `lib/view/nav_bar/categories/components/products.dart` | 78 |
| `lib/view/nav_bar/categories/components/slider_item.dart` | 65 |
| `lib/view/nav_bar/categories/components/sub_level_3.dart` | 82 |
| `lib/view/nav_bar/categories/view.dart` | 451 |
| `lib/view/nav_bar/home/bloc/bloc.dart` | 117 |
| `lib/view/nav_bar/home/bloc/events.dart` | 14 |
| `lib/view/nav_bar/home/bloc/states.dart` | 23 |
| `lib/view/nav_bar/home/components/flash_sale.dart` | 161 |
| `lib/view/nav_bar/home/components/home_app_bar.dart` | 71 |
| `lib/view/nav_bar/home/components/home_loading.dart` | 25 |
| `lib/view/nav_bar/home/components/item_product_shimmer.dart` | 88 |
| `lib/view/nav_bar/home/components/products.dart` | 44 |
| `lib/view/nav_bar/home/components/select_category.dart` | 84 |
| `lib/view/nav_bar/home/components/selecte_address.dart` | 90 |
| `lib/view/nav_bar/home/components/sliders.dart` | 93 |
| `lib/view/nav_bar/home/components/sub_categories.dart` | 90 |
| `lib/view/nav_bar/home/view.dart` | 145 |
| `lib/view/nav_bar/profile/components/user_data_widget.dart` | 111 |
| `lib/view/nav_bar/profile/view.dart` | 138 |
| `lib/view/nav_bar/view.dart` | 160 |
| `lib/view/notifications/bloc/bloc.dart` | 97 |
| `lib/view/notifications/bloc/events.dart` | 23 |
| `lib/view/notifications/bloc/states.dart` | 25 |
| `lib/view/notifications/components/notification_item.dart` | 238 |
| `lib/view/notifications/view.dart` | 91 |
| `lib/view/orders/bloc/bloc.dart` | 150 |
| `lib/view/orders/bloc/events.dart` | 83 |
| `lib/view/orders/bloc/repository.dart` | 69 |
| `lib/view/orders/bloc/states.dart` | 50 |
| `lib/view/orders/common/item_return_product.dart` | 102 |
| `lib/view/orders/common/order_item.dart` | 236 |
| `lib/view/orders/common/pick_return_imgs.dart` | 86 |
| `lib/view/orders/common/reject_order_bottom_sheet.dart` | 96 |
| `lib/view/orders/view/orders.dart` | 182 |
| `lib/view/orders/view/return_order.dart` | 160 |
| `lib/view/orders/view/single_order.dart` | 465 |
| `lib/view/product_details/bloc/bloc.dart` | 113 |
| `lib/view/product_details/bloc/events.dart` | 16 |
| `lib/view/product_details/bloc/states.dart` | 22 |
| `lib/view/product_details/components/add_cart_btn.dart` | 330 |
| `lib/view/product_details/components/app_bar.dart` | 107 |
| `lib/view/product_details/components/loading_product.dart` | 216 |
| `lib/view/product_details/components/offer_timer.dart` | 105 |
| `lib/view/product_details/components/product_details_row.dart` | 52 |
| `lib/view/product_details/components/selecte_color.dart` | 75 |
| `lib/view/product_details/components/size_guide.dart` | 80 |
| `lib/view/product_details/components/slider_product_image.dart` | 90 |
| `lib/view/product_details/views/product_detail.dart` | 515 |
| `lib/view/product_details/views/product_reviews.dart` | 185 |
| `lib/view/products/bloc/bloc.dart` | 201 |
| `lib/view/products/bloc/events.dart` | 82 |
| `lib/view/products/bloc/states.dart` | 43 |
| `lib/view/products/common/app_bar.dart` | 124 |
| `lib/view/products/common/drawer_widget.dart` | 96 |
| `lib/view/products/common/drop_down_menu.dart` | 196 |
| `lib/view/products/common/feature_item.dart` | 314 |
| `lib/view/products/common/filtter_tool_bar.dart` | 435 |
| `lib/view/products/common/flash_sale_taps.dart` | 147 |
| `lib/view/products/common/product_grid_item.dart` | 218 |
| `lib/view/products/common/product_list_item.dart` | 164 |
| `lib/view/products/common/selecte_color.dart` | 75 |
| `lib/view/products/view/flash_sale.dart` | 119 |
| `lib/view/products/view/products.dart` | 205 |
| `lib/view/provider_screen/components/provider_data.dart` | 160 |
| `lib/view/provider_screen/controller/bloc.dart` | 41 |
| `lib/view/provider_screen/controller/event.dart` | 8 |
| `lib/view/provider_screen/controller/state.dart` | 17 |
| `lib/view/provider_screen/view.dart` | 382 |
| `lib/view/reviews/bloc/bloc.dart` | 91 |
| `lib/view/reviews/bloc/events.dart` | 46 |
| `lib/view/reviews/bloc/states.dart` | 32 |
| `lib/view/reviews/components/rate_title_widget.dart` | 72 |
| `lib/view/reviews/views/add_review.dart` | 253 |
| `lib/view/reviews/views/my_reviews.dart` | 110 |
| `lib/view/search/components/choose_type.dart` | 113 |
| `lib/view/search/components/search_history_widget.dart` | 148 |
| `lib/view/search/controller/bloc.dart` | 56 |
| `lib/view/search/controller/events.dart` | 21 |
| `lib/view/search/controller/states.dart` | 14 |
| `lib/view/search/view.dart` | 262 |
| `lib/view/settings/bloc/bloc.dart` | 82 |
| `lib/view/settings/bloc/events.dart` | 26 |
| `lib/view/settings/bloc/states.dart` | 23 |
| `lib/view/settings/view.dart` | 237 |
| `lib/view/static_pages/bloc/bloc.dart` | 37 |
| `lib/view/static_pages/bloc/events.dart` | 6 |
| `lib/view/static_pages/bloc/states.dart` | 17 |
| `lib/view/static_pages/contact_us_bloc/bloc.dart` | 63 |
| `lib/view/static_pages/contact_us_bloc/events.dart` | 34 |
| `lib/view/static_pages/contact_us_bloc/states.dart` | 31 |
| `lib/view/static_pages/pages/contact_us.dart` | 232 |
| `lib/view/static_pages/pages/static.dart` | 102 |
| `lib/view/static_pages/view.dart` | 56 |
| `lib/view/update_profile/bloc/bloc.dart` | 91 |
| `lib/view/update_profile/bloc/events.dart` | 78 |
| `lib/view/update_profile/bloc/states.dart` | 44 |
| `lib/view/update_profile/components/update_image_widget.dart` | 53 |
| `lib/view/update_profile/update_password_view.dart` | 96 |
| `lib/view/update_profile/update_profile_view.dart` | 328 |
| `lib/view/voucher/bloc/bloc.dart` | 60 |
| `lib/view/voucher/bloc/events.dart` | 11 |
| `lib/view/voucher/bloc/states.dart` | 15 |
| `lib/view/voucher/view.dart` | 153 |
| `lib/view/wallet/bloc/bloc.dart` | 128 |
| `lib/view/wallet/bloc/events.dart` | 37 |
| `lib/view/wallet/bloc/states.dart` | 38 |
| `lib/view/wallet/components/alert.dart` | 79 |
| `lib/view/wallet/components/btns_control_widget.dart` | 87 |
| `lib/view/wallet/components/list_item_widget.dart` | 88 |
| `lib/view/wallet/transactions_view.dart` | 75 |
| `lib/view/wallet/wallet.dart` | 162 |
| `lib/view/wallet/withdraw_wallet.dart` | 139 |
| `lib/view/wishlist/bloc/bloc.dart` | 65 |
| `lib/view/wishlist/bloc/events.dart` | 10 |
| `lib/view/wishlist/bloc/model.dart` | 37 |
| `lib/view/wishlist/bloc/states.dart` | 26 |
| `lib/view/wishlist/view.dart` | 280 |
| `pubspec.yaml` | 135 |
| `analysis_options.yaml` | 29 |
| `firebase.json` | 0 |
| `README.md` | 16 |
| `test/widget_test.dart` | 30 |
| `test/json.json` | 0 |
| `android/app/build.gradle` | 100 |
| `android/app/src/main/AndroidManifest.xml` | 38 |
| `android/app/src/debug/AndroidManifest.xml` | 13 |
| `ios/Runner/Info.plist` | 70 |
| `ios/Runner/AppDelegate.swift` | 15 |
| `ios/Runner/Runner.entitlements` | 8 |
| `android/app/google-services.json` | 29 |
| `ios/Runner/GoogleService-Info.plist` | 31 |
| **Total `lib/`** (281 .dart + cmd.txt) | **30,190** |
