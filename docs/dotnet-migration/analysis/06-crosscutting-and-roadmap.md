# 06 — Cross-cutting Behavior & Pending Roadmap (Laravel → .NET)

Scope: everything in the Laravel repo that is **not** controllers / requests / resources / models / migrations
(those are covered by other analysis files), plus the pending 2026 roadmap specs. Every statement below was
verified against the source on branch `chore/speckit-init` (Laravel framework **8.83.29**, PHP 8.2,
`tymon/jwt-auth` **dev-develop**). Secrets are written as `<redacted>`.

> Constraint driving this document: the Flutter app, Vue admin and Vue provider must keep working **unchanged**,
> so every observable behavior (status codes, JSON keys, message language, URL formats, push payloads) has to
> be reproduced byte-for-byte where the frontends depend on it.

---

## 1. Authentication

### 1.1 Guards & providers (`config/auth.php`)
| Guard | Driver | Provider | Used by |
|---|---|---|---|
| `web` (default guard) | session | `users` (Eloquent `App\Models\User`) | Legacy Blade dashboard only (routes are commented out — effectively dead) |
| `api` | `jwt` (tymon) | `users` | **All live API routes** (`auth:api`) |

- Single `users` table for every actor. Actor type = `users.user_type` ∈ `superadmin | admin | client | provider | driver`
  (`driver` has no working flow — see §9.2).
- Password hashing: `bcrypt`, rounds 10 (`config/hashing.php`). `User::setPasswordAttribute` bcrypt-hashes any
  non-empty value on assignment → hashes are `$2y$10$…` (BCrypt.Net-compatible; must accept `$2y$`).
- Password reset broker (`password_resets`, 60 min) exists but is only wired to dead web routes.
- `users.facebook_token / facebook_refresh_token / google_token / google_refresh_token` use Laravel's
  `encrypted` cast (AES-256-CBC + HMAC, keyed by `APP_KEY`, base64 JSON envelope `{iv,value,mac,tag}`).
  .NET must re-implement Laravel's `Encrypter` format if these columns are ever read/written.

### 1.2 JWT (`config/jwt.php` + `App\Models\User`)
| Setting | Value | Consequence |
|---|---|---|
| `secret` | `JWT_SECRET` (env, `<redacted>`) | HMAC key (raw string, not base64-decoded) |
| `algo` | `HS256` | |
| `ttl` | **`null`** (hard-coded; `env('JWT_TTL')` is commented out) | **Tokens never expire** — no `exp` claim is issued. `.env JWT_TTL=60` is ignored. |
| `refresh_ttl` | 20160 min (14 days) | Irrelevant: no refresh endpoint is exposed anywhere. |
| `required_claims` | `iss, iat, nbf, sub, jti` (`exp` deliberately removed) | Validation requires these 5. |
| `lock_subject` | `true` | Adds `prv` claim = `sha1('App\Models\User')`; checked on every request. |
| `leeway` | 0 | |
| `blacklist_enabled` | `true`, grace 0 | `logout` blacklists the `jti` in the **cache store** (`CACHE_DRIVER=file` locally). With `ttl=null` blacklist entries are stored "forever". |
| `persistent_claims` | none | |
| `getJWTCustomClaims()` | `[]` | No role/user_type claims — every request re-loads the user by `sub`. |

Claims issued: `iss` (= full URL of the request that minted the token, e.g. `http://host/api/client/login`),
`iat`, `nbf`, `jti` (random 16 chars), `sub` (user id as **string/int** of `users.id`), `prv`.
Token minting paths: `auth('api')->attempt($credentials)` (login) and `JWTAuth::fromUser($user)` (after OTP verify,
provider 2nd registration step, provider login with incomplete registration).

**Token transport** (tymon parser chain registered in `AbstractServiceProvider::registerTokenParser`, in order):
1. `Authorization: Bearer <token>` header (case-insensitive prefix `bearer`; falls back to `$_SERVER['HTTP_AUTHORIZATION']`
   / `REDIRECT_HTTP_AUTHORIZATION` — `public/.htaccess` re-injects the header for Apache).
2. Query string `?token=<token>`.
3. Request body/input field `token`.
(No cookie / route-param parsers.) .NET must accept all three.

**Migration requirement:** existing issued tokens must keep validating after cut-over (same secret, HS256, accept
missing `exp`, verify `prv == sha1("App\\Models\\User")`, check `jti` blacklist). Blacklist storage must be migrated or
logged-out tokens become valid again.

### 1.3 Login / registration flows (OTP over SMS, phone-or-email + password)
No social login is live (Socialite isn't even installed; `SocialController`/`SocialLoginController` and their routes are commented out).

**Client** (`/api/client/*`, `Api\Client\Auth\AuthController`):
- `register` → creates `user_type=client`, `is_active=0`, `verified_code` = `1111` unless setting `use_sms_service=enable`
  (then `mt_rand(1111,9999)`); SMS **not sent** on register (commented). Response includes `dev_message` = the OTP (leaks code).
- `verify` (code+phone+phone_code) → activates, stores device `{device_token,type}`, mints JWT, merges guest cart/favs
  (`guest_token`). Success 200 `{status:'success',message:'',data:SimpleUserResource(+token)}`.
- `login` → identifier field is **`phone`** (if it validates as email → email column, if numeric → phone column);
  `loginRequest` strips a leading `0` and converts Arabic-Indic digits (`filter_mobile_number`). Outcomes:
  - bad credentials → **HTTP 402** `{status:'fail',data:null,is_active:false,is_ban:false,message:api.auth.failed}`
  - `user_type != client` → 403 (+ `is_active`,`is_ban`)
  - not active & phone unverified → resend OTP via SMS, 403 with `is_verify:false`, `dev_message`
  - inactive → 403; banned → 403 `api.auth.account_banned_by_admin` (`:ban_reason`)
  - success → updates `users.locale` from request `locale`, upserts device, `profiles.last_login_at`, ensures wallet,
    merges guest data, returns `SimpleUserResource` + `{status:'success',message:''}` with `token` inside `data`.
- `forgot_password` → `reset_code` (1111 or random), SMS sent, **returns code in `data.code`**.
- `check_code`, `reset_password`, `resend_code`, `edit_number`, `logout` (deletes the device row matching
  `device_token`+`type`, nulls `last_login_at`, blacklists token).

**Provider** (`/api/provider/*`): same pattern; 2-step registration (`first_step_for_register` public,
`second_step_for_register` requires JWT). Login does **not** check `user_type == provider` (a client can log in here);
if `register_complete_step != 2` it returns **403 with a fresh `token` and `register_complete_step`**.

**Dashboard** (`/api/dashboard/login`, `Api\Dashboard\Auth\AuthController`): email+password; `LoginRequest` validates
`email exists in users where user_type in (superadmin, admin)` (422 otherwise). Responses use key **`messages`** (plural!):
`{status, data, messages}` — `credentials_not_found` 403, `not_active` 403, `is_ban` 403, `login_success` 200 with
`AdminResource` + `token`.

### 1.4 How user type / permissions are enforced (actual vs. intended)
- **Live API routes only use `auth:api` + `setLocale`.** No user-type middleware is attached to any live route:
  - `client_middleware` (`ClientMiddleware`), `normal_user` (`UserMiddleware`) are registered but only referenced from the
    fully-commented `routes/api.php`.
  - `driver_middleware` → `App\Http\Middleware\DriverMiddleware` **class does not exist**.
  - `ProviderMiddleware` exists but is **not registered** in `Kernel`.
  - `admin` (`AdminMiddleware`, route-name permission check for the Blade dashboard) is only referenced in commented routes.
- Therefore **any valid JWT (e.g. a client's) can call `/api/dashboard/*` and `/api/provider/*` endpoints** unless an
  individual controller checks. Role/permission (`User::hasPermissions($route,$method)`; superadmin bypass;
  `role->permissions.route_name` like `coupon.index`) is enforced only client-side by the Vue admin via
  `get_my_permissions` / `admin_side_bar`. A .NET rewrite can safely *add* server-side type checks for admin/provider
  areas without changing frontend behavior — but do it deliberately (document as an intentional change).
- The (unused) type middlewares' responses, for reference: deactivated → 403
  `{status:'fail',message:'تم حظر حسابك رجاء التواصل مع الادارة للتفعيل',data:null}`; otherwise 401
  `{status:'fail',message:'بيانات تسجيل الدخول غير صحيحة',data:null}` (column `is_user_deactive` does not exist on users).

### 1.5 Exact 401 / 403 responses produced today
| Situation | Condition | Response |
|---|---|---|
| Missing/invalid/blacklisted token on `auth:api` route | request `wantsJson()` (Accept contains `/json` or `+json`) | **401** `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}` (always Arabic, hard-coded) |
| Same, `X-Requested-With: XMLHttpRequest` but no JSON Accept | `expectsJson()` true, `wantsJson()` false | 401 Laravel default `{"message":"Unauthenticated."}` |
| Same, plain request (no JSON Accept, not ajax) | `Authenticate::redirectTo()` → `route('login')` — **no route named `login` exists** | **500** (`RouteNotFoundException: Route [login] not defined`; JSON trace if `APP_DEBUG=true`, else HTML). |
| Any `HttpException` 403 with JSON | | 403 `{"status":"fail","message":"ليس لديك صلاحيات الدخول","data":null}` |
| Controller-level 403s | login rules above | per controller |

---

## 2. Middleware pipeline, localization, CORS

### 2.1 Global middleware (every request, in order)
1. `TrustProxies` — `$proxies` unset (**no proxy trusted**); headers X-Forwarded-For/Host/Port/Proto/AWS_ELB would only
   be honored if proxies were set → behind a TLS-terminating proxy `asset()`/`url()` produce `http://` URLs.
2. `Fruitcake\Cors\HandleCors` (config below).
3. `PreventRequestsDuringMaintenance` (no exceptions list) → 503 Blade view `dashboard.error.503` during `artisan down`.
4. `ValidatePostSize` (PHP `post_max_size`).
5. `TrimStrings` (except `current_password, password, password_confirmation`).
6. `ConvertEmptyStringsToNull` — **`""` inputs become `null`** before validation (affects `nullable`/`required` semantics;
   .NET model binding must replicate).
(`TrustHosts`, `HttpsProtocol` exist but are disabled.)

### 2.2 Route groups (from `RouteServiceProvider`)
| File | Prefix | Groups/middleware | Controller namespace |
|---|---|---|---|
| `routes/api.php` | `/api` | `api` | **entire file is inside `/* … */` — zero routes** (legacy chat/wallet/driver/offers) |
| `routes/web.php` | none | `web` + mcamara (`localeSessionRedirect, localizationRedirect, localeViewPath`), prefix = `LaravelLocalization::setLocale()` | `App\Http\Controllers` |
| `routes/api/client.php` | `/api/client` | `api`, `setLocale`; `auth:api` on sub-groups | `Api\Client\*` |
| `routes/api/dashboard.php` | `/api/dashboard` | `api`, `setLocale`; `auth:api` on everything except `login` | `Api\Dashboard\*` |
| `routes/api/provider.php` | `/api/provider` | `api`, `setLocale`; `auth:api` on sub-groups | `Api\Provider\*` |
| `routes/api/v2/client.php` | `/api/v2/client` | `api`, `setLocale` (**no auth**: favourites by guest_token / optional JWT) | FQCN |
| `routes/api/v2/dashboard.php` | `/api/v2/dashboard` | `api`, **`auth:api` then `setLocale`** | FQCN (verification, products, slider) |
| `routes/api/v2/provider.php` | `/api/v2/provider` | `api`, `setLocale`, `auth:api` | FQCN (`own_products`) |
| `routes/dashboard/web.php` | — | fully commented | — |

`api` group = `throttle:api` + `SubstituteBindings`. Rate limiter `api` = **60 requests/minute keyed by user id, else IP**.
Over-limit throws `ThrottleRequestsException` (429) which the custom handler turns into **HTTP 403**
`{"status":"fail","message":"الصفحة غير موجودة","data":null}` for JSON requests (see §3). Successful responses carry
`X-RateLimit-Limit` / `X-RateLimit-Remaining` headers.

Web routes alive: `GET /test` → `"true"`; `/{locale}/dashboard/login` (Blade), `activate/{code}`, `setPassword`,
`password/*`, `logout`, `/{locale}/` → `view('site.index')` (**view doesn't exist** → 500). None are used by the SPAs.
`Broadcast::routes()` registers `/broadcasting/auth` (see §5).

### 2.3 Localization
- **API**: `setLocale` middleware: `Accept-Language` header present → `app()->setLocale(<raw header value>)`, else `ar`.
  The **raw** header is used: `ar` → Arabic; `en` → English; anything else (`ar-SA`, `en-US,en;q=0.9`, `fr`) is an
  unknown locale → translator falls back to `fallback_locale = en` → **English**. .NET: map exactly `"ar"` → ar,
  missing header → ar, everything else → en (lookup falls back to en).
- `config/app.php`: `locale=ar`, `fallback_locale=en`, `timezone=Asia/Riyadh`.
- `AppServiceProvider::boot` calls `Carbon::setLocale(LC_TIME, app()->getLocale())` at boot (before middleware) → Carbon
  human dates always use the boot locale.
- Model translations: `astrotomic/laravel-translatable`, locales `[ar,en]`, `use_fallback=false`,
  `use_property_fallback=true`, `fallback_locale=en`, `{model}_translations` tables with `locale` column; request
  payloads use the array format `ar[name]`, `en[name]` (`RuleFactory::FORMAT_ARRAY`).
- Per-user locale: `users.locale` (set at login from request `locale`) is used **only** to pick the FCM push language
  (`$notifiable->locale ?? 'en'`).
- Web (dead Blade): mcamara/laravel-localization, URL prefix `/en|/ar`, `useAcceptLanguageHeader=false`.
- Hard-coded Arabic messages ignore locale: exception handler messages, middleware messages, `SMSService` results,
  SMS OTP body (`"كود التحقق لمشروع ايوان القصيم هو " . $code`).

### 2.4 CORS (`config/cors.php`)
`paths: ['api/*','sanctum/csrf-cookie']`, all methods, **all origins `*`**, all headers, no exposed headers,
`max_age 0`, `supports_credentials false`. Note `/broadcasting/auth` and `/storage/*` are **not** CORS-enabled.

---

## 3. Exception handler (`app/Exceptions/Handler.php`) — exact output

Evaluation order in `render()`:
1. `HttpException` and **not** `wantsJson()`: 404 → Blade `dashboard.error.404_notauth` (404); 403 → Blade
   `dashboard.error.403` (403); any other code (405, 429, 401-as-HttpException, 500 abort) → `abort(404)` inside the
   handler → re-rendered as the HTML 404 page.
2. `HttpException` and `wantsJson()`:
   - 404 → **404** `{"status":"fail","message":"الصفحة غير موجودة","data":null}`
   - 403 → **403** `{"status":"fail","message":"ليس لديك صلاحيات الدخول","data":null}`
   - **any other code (405 Method Not Allowed, 429 throttle, 419, 413, 503 …) → HTTP 403**
     `{"status":"fail","message":"الصفحة غير موجودة","data":null}`
3. `ModelNotFoundException` (any request type, before parent conversion) → **404**
   `{"status":"fail","message":"لم يتم العثور علي بيانات","data":null}` (so `findOrFail`/`firstOrFail` always JSON).
4. `MaintenanceModeException` → Blade 503 view, `text/html; charset=utf-8` (status 200 as written).
5. `AuthenticationException` && `wantsJson()` → **401** `{"status":"fail","message":"قم بتسجيل الدخول أولا","data":null}`.
6. Everything else → Laravel default `parent::render`:
   - **ValidationException** (all FormRequests: `ApiMasterRequest`'s custom `failedValidation` is commented out):
     JSON when `expectsJson()` → **422**
     `{"message":"The given data was invalid.","errors":{"<field>":["<localized msg>", …]}}`
     (top-level `message` is always this English sentence in Laravel 8; per-field messages are localized by
     `resources/lang/{ar,en}/validation.php` with custom attribute names). **Not JSON** (no Accept json, not ajax) →
     **302 redirect back** with errors in session — the mobile app must send `Accept: application/json`.
   - Other exceptions (QueryException, TypeError…) → 500. `APP_DEBUG=true` (current `.env`):
     `{"message","exception","file","line","trace":[…]}` pretty-printed; debug off → `{"message":"Server Error"}`.
     Non-JSON → Ignition HTML page (debug) / generic 500 page.
- Many controllers additionally catch exceptions themselves and return `422 {status:'fail',data:null,message:api.messages.something_went_wrong_please_try_again}`;
  a couple call `dd($e)` in catch blocks (client `verify`, provider `secondStepForRegister`) → HTML dump with 500.
- `$dontFlash`: `current_password,password,password_confirmation`. Nothing in `$dontReport`. Reporting = default log.

---

## 4. Notifications

### 4.1 Channels in use
| Channel | Mechanism | Live usage |
|---|---|---|
| `database` | Laravel `notifications` table | All order/return/product-verification notifications; dashboard broadcast messages (`ManagementNotification`) |
| `fcm` (pseudo-channel) | **Not a real Laravel channel**: each notification's `via()` calls `$this->toFcm()` synchronously and then removes `'fcm'` from the channel list | Order status, return status, product verification |
| direct push | `pushFcmNotes($data, $userIds)` helper | Dashboard "send notification", withdrawal status, chat (dead routes) |
| `mail` | `ResetPassword`, `VerifyApiMail`, `MessageNotification` (all ShouldQueue) | **Dead** — referenced Blade views `dashboard.email.*` do not exist; not dispatched from live code |
| `broadcast` | `ContactNotification`, `GeneralNotification` | **Not dispatched from any live route** |
| SMS | `send_sms()` helper (OurSMS) | OTP / reset codes |

### 4.2 FCM push — exact payload the Flutter app receives
Implementation (`app/Http/helpers.php`): FCM **HTTP v1** via raw cURL, project hard-coded
`https://fcm.googleapis.com/v1/projects/ewanapp-119ff/messages:send`. OAuth2 access token minted on **every send**
(no caching) by signing an RS256 JWT with the service account from env **`FIREBASE_CREDENTIALS`** (base64 of the
service-account JSON; `client_email`, `private_key`), scope `https://www.googleapis.com/auth/firebase.messaging`,
exchanged at `https://oauth2.googleapis.com/token`. SSL verification disabled. One HTTP call per device token.
Device tokens: `devices` table, `distinct device_token` where `user_id IN (…)` and `type = 'android'` or `'ios'`
(**`huawei` devices — allowed by the login validator — are never pushed**).

Android message:
```json
{ "message": {
    "token": "<device_token>",
    "notification": { "title": "<title|''>", "body": "<body|''>" },
    "android": { "notification": { "sound": "res_audio.mp3", "channel_id": "home_food" } },
    "data": { "click_action": "FLUTTER_NOTIFICATION_CLICK" } } }
```
iOS message:
```json
{ "message": {
    "token": "<device_token>",
    "notification": { "title": "<title|''>", "body": "<body|''>" },
    "apns": { "payload": { "aps": { "sound": "notification_sound.mp3", "channel_id": "home_food" } } } } }
```
**Critical:** although callers build rich arrays (`notify_type`, `notify_status`, `notify_id`, `sender_data`,
`product_name`, `is_child_product`, `verification_message`), **only `title` and `body` are transmitted**; the `data`
block is always just `click_action` (Android) and absent on iOS. The Flutter app therefore receives no ids in the push
and must be getting details from the notifications API. Reproduce exactly (do not "fix" by adding data keys unless the
app is verified to tolerate it; `stringifyData()` exists but is unused).
Title/body language: `title[$notifiable->locale ?? 'en']` (per-recipient `users.locale`); dashboard broadcast and
withdrawal pushes send raw strings.
Return value = number of 200 responses; failures logged only on cURL error. `SendFCMNotification` job (chunks of 1000)
exists but is never dispatched; `config/fcm.php` + `apility/laravel-fcm` (legacy server-key API) are unused.

### 4.3 Database notifications (`notifications` table) — storage format
Standard Laravel: `id` = **UUID v4** (string PK), `type` = **notification FQCN** (e.g.
`App\Notifications\Order\Provider\ChangeOrderStatusNotification`), `notifiable_type` = `App\Models\User`,
`notifiable_id`, `data` = JSON text (PHP `json_encode` defaults: non-ASCII escaped as `\uXXXX`, `/` escaped as `\/`),
`read_at`, `created_at`, `updated_at`. The .NET writer must keep the same `type`/`notifiable_type` strings because
resources/filters may key on them, and must read both escaped and unescaped JSON.

`data` shapes written today:
| Notification class | `data` keys |
|---|---|
| `Order\Client\ChangeOrderStatusNotification` | `sender_data{id,full_name,avatar}`, `title{ar,en}`, `body{ar,en}`, `notify_type:"client"`, `notify_status:<order.status>`, `notify_id:<order.id>` |
| `Order\Provider\ChangeOrderStatusNotification` / `ChangeReturnOrderStatusNotification` | same keys, `notify_type:"provider"` (for return: `notify_status/notify_id` of the return item) |
| `Product\ProductVerificationApproved/RejectedNotification` | `sender_data` (or null), `title{en,ar}`, `body{en,ar}`, `notify_type:"product_verification"`, `notify_status:"approved"|"rejected"`, `notify_id:<product.id>`, `product_name`, `is_child_product`(bool), `verification_message` |
| `ManagementNotification` (data passed through verbatim) | dashboard send: `sender_data` (**JSON string** of `{phone,full_name,phone_code}`), `notify_type:"management"`, `title{en,ar}`, `body{en,ar}`; order placed/cancelled to admins: + `notify_type:"order"`, `notify_id`; withdrawal: `notify_type:"management"` |
| `GeneralNotification` (unused) | `sender`(json string), `title`, `notify_type` (default `management`), `body`, `route`, `message_type`, `driver_id` |
| `ContactNotification` (unused) | `sender`, `title`, `body`, `contact_id`, `notify_type:"contact"` |

Note `sender_data` is an object in order notifications but a **JSON-encoded string** in management notifications.
`avatar` inside `sender_data` is the computed absolute URL (§6). The `auth('api')->user()` inside `toDatabase()` means
the *acting* user is the sender; it will throw if no user is authenticated (dashboard v1 product flows guard with null).

Broadcast channel name for notifications: `User::receivesBroadcastNotificationsOn()` → `base8-notification.{id}` (but
`routes/channels.php` defines `ma7ta_mobile-notification.{id}` — mismatched template leftovers; unused).

### 4.4 SMS
Live: `send_sms($mobile, $msg)` → Guzzle `POST` form to `env('SMS_API_URL','https://api.oursms.com/api-a/msgs')`,
fields `token=env('SMS_TOKEN', <redacted default hard-coded in source>)`, `src=env('SMS_SRC','Ewan-Q')`,
`dests="966".$mobile` (**always Saudi prefix**, even for Egyptian numbers), `body`; timeout 10 s. Non-2xx throws
(Guzzle) → caught by caller (`forgotPassword`/`resendCode` → 422) or **uncaught** (`login`, `editNumber` inside a try →
422). Code is sent only when setting `use_sms_service == 'enable'`; otherwise OTP is fixed `1111` and still echoed in
`dev_message`. `App\Services\SMSService` (hisms.ws / gateway.sa / netpowers, credentials passed in) is **unused**.

---

## 5. Broadcasting, queues, scheduler, events, integrations

- **Broadcasting:** `BROADCAST_DRIVER` default `null`, `.env` = `log`; Pusher/Ably/Redis configs present but empty.
  `BroadcastServiceProvider` registers `/broadcasting/auth` with middleware `auth:api` if a JWT is present at **boot
  time**, else `web`. Channels (`routes/channels.php`, legacy "ma7ta" template): `ma7ta_mobile-notification.{id}`,
  `ma7ta_mobile-chat.{chat_id}`, `ma7ta_mobile-update-location.driver`, presence `ma7ta_mobile-online`
  (returns `{id,fullname,user_type,avatar}`), `ma7ta_mobile-share-link.{uuid}` (references non-existent
  `orders.order_status`/`share_link_uuid`). helpers `online_users()`/`channel_users()` call a laravel-echo-server REST API
  using settings `url_echo`, `echo_app_id`, `echo_auth_key`. **No live code path broadcasts anything** — realtime is
  effectively unused by the current frontends (verify in Flutter/Vue repos before dropping; SignalR is not needed for parity).
- **Queues:** default `sync` (`.env QUEUE_CONNECTION=sync`); `database`/`redis`/`sqs` configured; failed jobs
  `database-uuids` → `failed_jobs`. Queued classes: `LogActionListener`, `SendFCMNotification` (never dispatched), mail
  notifications (dead). With `sync`, everything runs inline. No worker/supervisor config in repo.
- **Scheduler:** `Console\Kernel::schedule()` is empty; no `app/Console/Commands` directory; `routes/console.php` only
  has `inspire`. **No cron jobs to port.**
- **Events/listeners:** `Registered → SendEmailVerificationNotification` (framework default; never fired by API);
  `LogActionEvent → LogActionListener` (writes `loging_actions` + translations `title` ar/en, `user_id`, `link`) — only
  fired by `log_actions` middleware, which is attached to no live route. **Model observers (live, important):** registered
  in each model's `boot()` via `::observe()` — they perform **file uploads as a side effect of `save()`** reading the
  current request (`image`, `{locale}.image`, `images[]`, `size_guide`, `avatar`, `health_certificate`) — see §6.
  `ReturnOrderObserver::created` also creates `return_order_items` from `request()->items` (`returned_price = item.price × qty`).
- **External integrations:**
  | Integration | How called | Notes |
  |---|---|---|
  | Firebase FCM v1 | cURL from helpers | §4.2 |
  | Google OAuth2 token | cURL | per send |
  | OurSMS | Guzzle | §4.4 |
  | Payment gateway | **none server-side** | Card/wallet charge: the app pays client-side and posts `transactionId`/`transaction_id`; server marks `is_payment='paid'` / credits wallet **without verifying** with any gateway. |
  | Maps | none server-side | distance via haversine helpers `distance()`/`point2point_distance()` (km = miles×1.609344); `grimzy/laravel-mysql-spatial` used by `City`/`Country`/`District` models (MySQL spatial columns → NetTopologySuite needed) |
  | AWS S3 | flysystem-aws-s3-v3 installed; disk `s3` configured | only if `FILESYSTEM_DRIVER=s3` in prod (unknown — confirm prod `.env`) |
  | Elm (Wasl) | `WaslElmService` trait referenced by `Dashboard\AjaxController` | **class doesn't exist** — dead |
- **Business helpers shared across controllers** (port as domain services): `Traits\Cart` (cart pricing:
  VAT = `setting('vat_percentage') ?? 1`% of subtotal; coupon value/percentage with `max_discount`; shipping by
  `shipping_on` = `distance` (km × `shipping_price`) or `city` (`city.shipping_price` if `is_shipping`); free shipping
  when coupon `addtion_options='free_shipping'` or subtotal ≥ `total_product_for_discount_shipping`) and
  `Traits\OrderOperation` (multi-provider checkout: one `orders` row per provider sharing `match_order_code`; city
  shipping = `city.shipping_price × distinctProviders × 75%`; `app_percentage` default **15** at order creation but
  `appPrice()` default 1; decrements `provider_product_details.quantity` and `product_details.quantity`; coupon
  `num_of_used++` and `order_coupons` row; deletes cart; `CheckCouponIsValide` rules). These traits contain bugs that
  current clients depend on (e.g. `$guestToken` undefined in `OrderOperation::shippingCalculation`, `$distance`
  undefined when `shipping_on=city` and city not shippable) — reproduce outputs, not intentions.
  `ProductVerificationService` (child-product "pending changes" workflow; trackable fields from
  `config/trackable_product_fields.php`; approve copies child → parent and deletes child; FCM+DB notifications to the
  provider) is live via v2 dashboard/provider routes.
  `Rules\PhoneNumberByCountry`: `966` → exactly 9 digits; `20` → exactly 10 digits not starting with 0; else 8–15
  digits; English-only messages.

---

## 6. File storage & image URL generation

- Default disk = `env('FILESYSTEM_DRIVER','local')`; **local `.env` = `public`** (`storage/app/public`, URL
  `APP_URL/storage`). `public/storage` is a symlink to `storage/app/public` (composer `post-install-cmd` runs
  `ln -sr`). Production value unknown (could be `s3`) — confirm.
- **Upload helpers** (`helpers.php`):
  - `uploadImg($file, $folder, …)` → GIFs stored as-is with name `{uuid}___{originalName}`; all other images are
    re-encoded by Intervention Image (GD), resized to their own dimensions (aspect kept) and stored at
    `images/{folder}/{hashName}` (Laravel `hashName()` = 40 random chars + guessed extension). DB stores **only the file
    name**.
  - `uploadFile($file, $folder)` → `files/{folder}/{time()}___file_{originalName}`.
- **Folder map** (relative to disk root): `images/user/` (avatar, health_certificate image; PDFs → `files/user/`),
  `images/categories/`, `images/colors/`, `images/country/`, `images/coupons/`, `images/providers/`, `images/sliders/`,
  `images/abouts/`, `images/privacies/`, `images/terms/`, `images/provider_product_rates/`, `images/return_orders/`,
  `images/products/{product_id}/` and `images/products/{product_id}/{product_details_id}/`, `images/setting/` (logo).
  Media rows live in `app_media` (polymorphic `app_mediaable_type` = FQCN like `App\Models\Category`,
  `media`, `media_type` image|file, `option` e.g. `avatar`, `ar`, `en`, `size_guide`, `product`) and `product_media`.
  Current local `storage/app/public` contains only empty `images/categories` and `images/sliders` folders.
- **URL rule** `public_storage_url($path)`: disk `local` → `asset('storage/'.$path)`; otherwise
  `Storage::disk($disk)->url($path)` (public → `{APP_URL}/storage/{path}`; s3 → `AWS_URL`/bucket URL). Models then wrap
  the result in `asset()`, which returns already-absolute URLs unchanged.
- **Fallback images** are relative paths passed to `asset()` → `{scheme://host of the current request}/dashboardAssets/…`
  (e.g. users → `dashboardAssets/images/backgrounds/avatar.jpg`; categories/coupons → `dashboardAssets/images/banner/banner-2.jpg`;
  products → `dashboardAssets/images/elements/apple-watch.png`; countries → `dashboardAssets/images/cover/cover_sm.png`;
  sliders/user cover → `dashboardAssets/global/images/cover/consult-cover2.jpg`). Order status icons →
  `{host}/dashboardAssets/order_icons/{pending|vuesax-linear-refresh-circle|shipping|vuesax-linear-bag-2|completed|cancel}.png`.
  **Two different bases:** uploaded files use `APP_URL`, defaults/icons use the *request host*. .NET must keep
  `public/dashboardAssets/**` served as static files at the same paths.
- `setting('logo')` → `public_storage_url("images/setting/{value}")` or `asset('dashboardAssets/images/icons/logo_sm.png')`.
- Model media accessors run a DB query per access (`media()->exists()` then `first()`) — N+1 heavy; not a contract.

---

## 7. Translations inventory (API-facing)

Files: `resources/lang/{ar,en}/{api,auth,dashboard,pagination,passwords,validation}.php`.

**`api.php`** (used for mobile/provider messages):
- `api.auth.*`: `reset_code_is`, `verified_code_is`, `failed`, `sign_with_not_active`, `sign_with_active`,
  `you_already_have_password`, `you_should_add_password`, `success_change_password`, `success_sign_up`,
  `not_registered_try_again`, `wrong_code_please_try_again`, `sent_code_successfully`, `user_not_found`, `code_true`
  (en only), `code_is_true` (**ar only** — English requests get the raw key `api.auth.code_is_true`), `code_not_true`,
  `account_is_not_activated`, `account_banned_by_admin` (`:ban_reason`), `Trying_to_sign_up_for_admin_account`,
  `phone_not_true_or_account_deactive`, `first_verify_account`, `signed_out_successfully`,
  `code_true_update_your_phone_success`, `verified_code_send_successfully`, `complete_your_register`,
  `phone_used_before` (en only), `the_old_password_is_incorrect`, `change_number_successfully`, `enter valid email`,
  `invalid credentials`.
- `api.messages.*`: `something_went_wrong_please_try_again`, `edited_successfully`, `added_successfully`,
  `deleted_successfully`, `send_successfully`, `phone_used_before`, `products`, `balance`, `EGP` (= "SAR"/"ر.س"),
  `finance_request`, `most_orders`, `charge_wallet_successfully`, `wait_withdrawal`, `no_balance_withdrawal`,
  `you_have_another_withdrawals_request_still_pending`, `quantity_bigger_that_order_quantity`,
  `cant_send_return_request_more_than_one_time`, `you_skipped_the_allowed_days_for_return`,
  `you_dont_have_permission_to_this_order`, `the_store_is_not_available_now`, `please_try_new_password`,
  `min_charge_value`, `max_charge_value` (`:max`), `product_not_available` (en only → ar falls back to en).
- `api.carts.*`: `check_the_quantity_of_the_products`, `cart_is_empty`, `needed_quantity_does_not_available`,
  `not_possible_order_one_store_same_time`.
- `api.orders.*`: `paid_successfully`, `the_order_has_been_prepaid`, `there_is_not_enough_balance`,
  `confirm_the_payment_method`, `not_paid`, `paid`, `status.{pending,canceled,preparing,exit_from_the_store,in_the_way,delivered,finished,provider_reject,client_cancel,provider_cancel,returned,accepted,rejected}`,
  `status.desc.{…}`, `pay_type.{cash,card,wallet}` (**ar only**).
- `api.coupons.*`: `not_active`, `not_found`, `coupon_is_expired`, `You_have_exceeded_number_of_times_you_used_coupon`, `expired_date`.
- `api.sort.*`: `top_rate`, `price_low_to_high`, `price_high_to_low`, `new_arrival`, `most_popular`, `recommended`.

**`dashboard.php`** (ar 684 lines — mostly legacy Blade labels; en only 140 lines). Keys used by live API code:
`dashboard.auth.{login_success,credentials_not_found,not_active,is_ban,logout_success}`,
`dashboard.messages.*` (`success_add`, `success_update`, `deleted_successfully`, `send_successfully` (ar only),
`user_wallet_less_than_requested_amount`, `you_cant_add_color_or_size_with_sub_category`,
`product_not_verified` (en only), `cannot_edit_verified_product_with_children`, …),
`dashboard.provider.order.{preparing,exit_from_the_store,in_the_way,provider_reject,provider_cancel,client_cancel,delivered,finished,reject_return,accept_return,messages.*}`,
`dashboard.provider.order.notifications.title.*` / `.body.*` (params `:order_id`, `:provider_name`, `:client_name`;
`accept_return` exists only in en, `reject_return` body only in ar),
`dashboard.wallet.{withdrawal,charge,accepted,rejected,pending}`, `dashboard.error.*`, `dashboard.statistics.*`,
`dashboard.verification.*` (en only), `dashboard.sms.response_code.*`, `dashboard.ar.*`/`dashboard.en.*` (ar only; used
for validation attribute names).

**Fallback behavior to reproduce:** missing key in `ar` → English value (fallback `en`); missing key in `en` → the
**key string itself** is returned (e.g. `"api.auth.code_is_true"`). Placeholders `:name` replaced case-sensitively
(`:Name`/`:NAME` variants are Laravel features).

**`validation.php`**: full Laravel rule message set (ar custom translation incl. a typo: `min.file` contains the
literal text `size_id`), ~180 custom attribute names (`attributes`) plus generated `{ar,en}.{name,title,…}` entries
(`"field " . trans('dashboard.en.name')` → in **English** this yields `"field dashboard.en.name"` because the en
dashboard file lacks those keys). `custom` is the template placeholder only.
`auth.php` (`failed`, `throttle`, en also `password`), `passwords.php`, `pagination.php` standard.
Gotcha: `resources/lang/ar/auth.php` starts with a space before `<?php` → when that group loads, a stray space is
emitted into the output buffer (can prefix response bodies).

---

## 8. Tests, build, run, deploy

- **Tests:** only Laravel skeleton examples — `tests/Unit/ExampleTest.php` (assertTrue) and
  `tests/Feature/ExampleTest.php` (`GET /` expects 200 — currently fails/500 because view `site.index` is missing).
  `phpunit.xml`: suites Unit+Feature, env testing, bcrypt rounds 4, cache/session array, mail array, queue sync,
  **DB = real MySQL** (sqlite lines commented). **There is no behavioral test coverage to port** — the .NET rewrite needs
  its own contract tests (recommend recording golden JSON from the Laravel app per endpoint).
- **Build/run:** `composer install` (post-install creates `public/storage` symlink); PHP ext gd, pdo_mysql, mbstring,
  exif, zip, intl, bcmath. `php artisan serve` on :8000 (Vue `.env`s point to `http://localhost:8000`).
  `package.json`/`webpack.mix.js` = default Laravel Mix (bootstrap/jquery) building `resources/js/app.js`,
  `resources/sass/app.scss` → `public/js`, `public/css` — irrelevant to the APIs.
- **Docker (local only):** `docker/Dockerfile` (php:8.2-cli; runs `composer install && artisan migrate --force --seed &&
  artisan serve`), `docker-compose.yml` (app :8000, mysql:8.0 on host 3307, redis:7 on 6380; dev creds in compose).
- **Deploy hints:** `Procfile` → `web: heroku-php-apache2 public/`; root `.htaccess` rewrites to `/public` and sets
  cPanel handler `ea-php82` (shared cPanel hosting); `public/web.config` for IIS. No CI config in repo.
- **`.env` keys present** (values non-secret only): `APP_NAME=Ewan`, `APP_ENV=local`, `APP_KEY=<redacted>`,
  `APP_DEBUG=true`, `APP_URL=http://localhost:8000`, `LOG_CHANNEL=stack`, `LOG_LEVEL=debug`, `DB_CONNECTION=mysql`,
  `DB_HOST=127.0.0.1`, `DB_PORT=3306`, `DB_DATABASE=ewan`, `DB_USERNAME=ewan`, `DB_PASSWORD=<redacted>`,
  `BROADCAST_DRIVER=log`, `CACHE_DRIVER=file`, `FILESYSTEM_DRIVER=public`, `QUEUE_CONNECTION=sync`,
  `SESSION_DRIVER=file`, `SESSION_LIFETIME=120`, `REDIS_CLIENT=predis`, `REDIS_HOST=127.0.0.1`,
  `REDIS_PASSWORD=<redacted>`, `REDIS_PORT=6379`, `MAIL_MAILER=log`, `MAIL_HOST=127.0.0.1`, `MAIL_PORT=1025`,
  `MAIL_USERNAME=null`, `MAIL_PASSWORD=<redacted>`, `MAIL_ENCRYPTION=null`, `MAIL_FROM_ADDRESS=no-reply@ewan.local`,
  `MAIL_FROM_NAME=${APP_NAME}`, `JWT_SECRET=<redacted>`, `JWT_TTL=60` (ignored), `JWT_REFRESH_TTL=20160`,
  `FCM_PROTOCOL=https`, `FCM_SERVER_KEY=`(empty), `FCM_SENDER_ID=`(empty), `AWS_ACCESS_KEY_ID=`, `AWS_SECRET_ACCESS_KEY=`,
  `AWS_DEFAULT_REGION=us-east-1`, `AWS_BUCKET=`, `AWS_USE_PATH_STYLE_ENDPOINT=false`, `PUSHER_APP_ID/KEY/SECRET=`,
  `PUSHER_APP_CLUSTER=mt1`. **No `.env.example` exists.** Env vars read by code but absent from `.env`:
  `FIREBASE_CREDENTIALS` (push silently fails without it), `SMS_API_URL`, `SMS_TOKEN`, `SMS_SRC`, `AWS_URL`,
  `AWS_ENDPOINT`, `ASSET_URL`.
- **Runtime settings (DB `settings` key/value, via `setting()` helper):** `vat_percentage`, `app_percentage`,
  `shipping_on`, `shipping_price`, `total_product_for_discount_shipping`, `use_sms_service`, `verification_type`,
  `allowed_days_for_return`, `max_charge`, `min_amount_charge_client`, `min_amount_charge_driver`,
  `min_limit_withdrawal`, `min_provider_wallet`, `amount_of_on_account_for_user`, `tax`, `sms_provider`,
  `register_in_elm`, `project_name` (default "Alamyia"), `logo`, `phones` (JSON array; `setting('phone')` returns first),
  `email`, social links (`facebook`, `instagram`, `twitter`, `snapchat`, `tik_tok`, `youtube`, `pinterest`,
  `whatsapp`), `android_link`, `ios_link`, `lat`, `lng`, `description_location`, `url_echo`, `echo_app_id`,
  `echo_auth_key`. `setting()` returns `false` when missing (truthiness checks depend on that) and calls
  `Schema::hasTable('settings')` on every invocation.
- **Composer packages & purpose:** `tymon/jwt-auth` (API auth), `astrotomic/laravel-translatable` (ar/en model
  translations), `mcamara/laravel-localization` (web URL locale — dead dashboard), `fruitcake/laravel-cors` (CORS),
  `fideloper/proxy` (TrustProxies), `intervention/image` + `ext-gd` (image re-encode on upload),
  `league/flysystem-aws-s3-v3` (s3 disk), `grimzy/laravel-mysql-spatial` (City/Country/District spatial columns),
  `doctrine/dbal` (migrations column changes), `guzzlehttp/guzzle` (SMS, echo server), `laravel/helpers`
  (`str_before`, `array_except`, `str_limit` used everywhere), `laravel/ui` (auth scaffolding traits for web
  controllers), `laravelcollective/html` (`Form::` in Blade), `apility/laravel-fcm` (unused legacy), `predis/predis`
  (redis client; unused by default drivers), `laravel/tinker`. Dev: ignition, faker, sail, mockery, collision, phpunit.
- **DB connection quirks:** MySQL `charset utf8` (3-byte!) / `utf8_unicode_ci`, `strict => false` (silent truncation,
  zero-dates and loose GROUP BY accepted — .NET/EF with strict SQL modes may fail where PHP succeeded), engine InnoDB.

---

## 9. Pending roadmap (must be accounted for by the .NET rewrite)

Sources: `docs/superpowers/specs/2026-06-28-ewan-client-requirements-design.md`, `docs/consent/*.md` (ar/en
plain-language approval doc with an unsigned sign-off table), `specs/001-*`, `specs/002-*`, `specs/003-*`,
`.speckit/project.yml` (stack `php-laravel`, test `php artisan test`, remote `AppGenesis-EG/Ewan-Laravel`),
`.specify/memory/constitution.md` (**uncustomized template — no project principles**), `CLAUDE.md` (points to
`specs/003-accountant-invoicing/plan.md` as active feature).

**Implementation status: NOT IMPLEMENTED (all three).** Evidence: branches `001-targeted-coupons`,
`002-courier-delivery`, `003-accountant-invoicing` all point at commit `c85b061` (docs only); `git diff` vs
`chore/speckit-init` under `app/ database/ routes/` is empty; no `2026_*` migrations, no `app/Enums`, no
`Services/Coupon|Delivery|Invoice`, no `audience_type`/`delivery_state`/`invoice_number` anywhere, `dompdf` not in
composer. Every `tasks.md` checkbox is unchecked; consent sign-off is blank. Specs were written for Laravel; the .NET
team should implement them natively in the new stack (or decide to land them in Laravel first and port).

### 9.1 S-CPN — Targeted Coupons (`specs/001-targeted-coupons`, EXTEND-ONLY)
- **Data:** `coupons.audience_type` string default `'all'` (`all|specific_users|segments`, mutually exclusive),
  `coupons.target_segments` JSON (keys `new_customers|clients|providers`); new pivot `coupon_user(coupon_id,user_id,
  timestamps)` unique pair, index user_id, cascade deletes.
- **Segments:** `new_customers` = no order with status in {delivered, finished}; `clients` = `user_type=client`;
  `providers` = `user_type=provider`; evaluated live (redeem, list, notify).
- **Rules:** eligibility added inside the shared `OrderOperation::CheckCouponIsValide()` (used by both
  `CheckCouponRequest` and `OrderRequest`) → check and checkout cannot diverge; guests ineligible for non-`all`; new
  message key `api.coupons.not_eligible` (ar+en). Existing active/date/global-cap/per-user-cap rules kept.
- **Endpoints changed:** `GET /api/client/coupons` filtered via `visibleTo(user)`; `POST /api/client/check_coupon`
  422 `{status:'fail',message:'You are not eligible for this coupon',data:null}`; `POST/PUT /api/dashboard/coupon` new
  fields `audience_type`, `user_ids[]` (required_if specific_users, exists), `target_segments[]` (required_if segments);
  `CouponResource` exposes `audience_type`, `target_segments`, `target_users_count`.
- **Notifications:** queued job `SendCouponTargetNotification` → `ManagementNotification` (DB) + `pushFcmNotes`; only
  **newly added** recipients on re-target; none for `all`; de-duplicated.

### 9.2 S-COUR — Courier Delivery & Live Tracking (`specs/002-courier-delivery`, effectively GREENFIELD + cleanup)
- **Context:** couriers = `users.user_type='driver'`, created by admin only. Existing driver/offer/package scaffold is
  dead (note: the spec says the old `/api/driver/*` routes "500", but in fact `routes/api.php` is entirely commented
  out, so those paths currently **404**; `DriverMiddleware`, `Api\Driver\*`, `Driver/Car/Package/Offer` models don't exist).
- **Data:** `orders` + `delivery_agent_id` (FK users, nullOnDelete), `delivery_assigned_by`, `delivery_state` default
  `'unassigned'` (`unassigned|assigned|accepted|picked_up|delivered|rejected`), `delivery_assigned_at/accepted_at/
  rejected_at/picked_up_at/delivered_at`, `delivery_reject_reason`; indexes. New `courier_profiles(user_id unique,
  is_available bool default false, current_lat, current_lng, located_at)`. No location history.
- **State machine** (`DeliveryAssignmentService`): assign (only when `order.status ∈ {preparing, exit_from_the_store}`)
  → assigned; reassign unlinks+notifies prior courier; accept; reject (from assigned/accepted) → back to unassigned,
  clears agent; pickup; deliver → **syncs `orders.status = delivered`** (only coupling); releaseOnCancel on client/provider
  cancel → unassigned + notify courier. A courier may hold many active orders. Out-of-order → 422.
- **Endpoints:** courier mobile `GET /api/driver/orders`, `POST /api/driver/orders/{order}/{accept|reject|pickup|deliver}`,
  `POST /api/driver/update_location`, `POST /api/driver/toggle_is_available` (auth:api + rebuilt `driver_middleware`);
  admin `POST/GET /api/dashboard/courier`, `GET /api/dashboard/courier/map`, `POST /api/dashboard/orders/{order}/assign`,
  `GET /api/dashboard/orders/{order}/delivery`; provider `POST /api/provider/orders/{order}/assign`,
  `GET /api/provider/orders/{order}/delivery` (own orders only, 403 otherwise).
- **Notifications:** new `Notifications/Order/Driver/*` (`['database','fcm']`): courier on assign/cancel; assigner on
  accept/reject/deliver. New courier-management permissions seeded. Cleanup of orphan code (FR-017).

### 9.3 S-ACCT — Accountant Role + Invoicing & Settlement (`specs/003-accountant-invoicing`, GREENFIELD)
- **Role:** seeded `Role` "Accountant" (ar "محاسب") + `Permission.route_name`s `invoice.index/show`,
  `settlement.index/store/show`, `finance_report.index`, `withdrawal.index/show/wallet`; user gets it via
  `users.role_id`. Requires adding **real server-side permission enforcement** (today none exists — §1.4).
- **Data:** `invoices` (`invoice_number` unique `ORD-YYYY-######`/`STL-YYYY-######`, `type order|settlement`,
  `order_id` (one per order), `provider_id`, `user_id`, `period_start/end`, `withdrawal_id`, `issue_date`,
  `status issued|paid|cancelled`, `currency`, `subtotal`, `discount`, `vat_percentage`, `vat_amount`, `app_fee`,
  `shipping`, `total`, soft deletes); `invoice_items(label snapshot, quantity, unit_price, line_total)`;
  `invoice_sequences(type, year, last_number)` unique — numbering under `SELECT … FOR UPDATE`, resets yearly per type.
- **Rules:** money copied from `order_prices` (subtotal=`total_item_price_after_discount`, discount=`discount_value`,
  vat=`vat_price`, app_fee=`app_price`, shipping=`shipping_price`, total=`total_price`) — never recomputed. Order invoice
  generated idempotently when `orders.status` becomes `delivered` (OrderObserver); status → `client_cancel|provider_cancel|
  provider_reject|returned` marks the invoice `cancelled`. Settlement net payable = Σ(`total_price − app_price`) over the
  provider's delivered/finished orders in range, excluding cancelled/returned. Report: sales=Σtotal_price,
  vat=Σvat_price, commission=Σapp_price, payouts_owed = Σnet payable − Σapproved withdrawals.
- **Endpoints:** `GET /api/dashboard/invoices`, `/invoices/{id}`, `/invoices/{id}/pdf` (Accept-Language ar = RTL),
  `/invoices/export` (CSV); `POST/GET /api/dashboard/settlements`, `/settlements/{id}`, `/settlements/{id}/pdf`,
  `POST /settlements/{id}/link-payout`; `GET /api/dashboard/finance/report?from&to&provider_id`; payouts reuse existing
  `WithdrawalController` (`withdrawals` index/show/changeStatus) under accountant permission. PDF via dompdf (in .NET:
  QuestPDF/etc. with Arabic shaping/RTL).

---

## 10. Migration gotchas

1. **JWTs never expire** (`ttl=null`, no `exp`) and carry `prv=sha1("App\Models\User")`; accept tokens from header,
   `?token=` and body `token`; keep the HS256 secret and migrate the `jti` blacklist, or every logged-out token revives.
2. **No server-side role/user-type enforcement** on `/api/dashboard/*` and `/api/provider/*` (only `auth:api`).
   Client tokens can call admin endpoints. Decide explicitly whether to close it (frontend-safe) — and record it.
3. **Provider login accepts any user_type**; client login rejects non-clients with 403; failed client/provider login is
   **HTTP 402**, not 401.
4. **Dashboard auth responses use `messages` (plural)**; most other endpoints use `message`.
5. Exception mapping: every non-404/403 `HttpException` (405, **429 rate limit**, 413…) returns **403** with
   "الصفحة غير موجودة" for JSON clients; `ModelNotFound` → 404 "لم يتم العثور علي بيانات"; unauthenticated → 401
   "قم بتسجيل الدخول أولا". All hard-coded **Arabic regardless of locale**.
6. Validation errors use Laravel's default 422 `{message:"The given data was invalid.", errors:{…}}` — not the app's
   `{status,message,data}` envelope. Without `Accept: application/json` validation failures are **302 redirects**, and
   unauthenticated non-JSON requests 500 (`Route [login] not defined`).
7. `setLocale` uses the raw `Accept-Language` value: only exact `ar` (or no header) is Arabic; `ar-SA` → English.
   Missing en keys return the key string; missing ar keys fall back to en.
8. `ConvertEmptyStringsToNull` + `TrimStrings` (except password fields) run before validation.
9. **FCM pushes contain only title/body** (+ `click_action` on Android); iOS sound `notification_sound.mp3`, Android
   sound `res_audio.mp3`, channel `home_food`; `huawei` tokens never pushed; title/body language from `users.locale`
   (default en); token-per-request OAuth; FCM project `ewanapp-119ff` hard-coded; credential via `FIREBASE_CREDENTIALS`.
10. The "fcm channel" fires inside `via()` — i.e. synchronously at `notify()` time, before the DB row is written, and is
    not affected by queues.
11. Database notifications must keep `type` = PHP FQCN, `notifiable_type` = `App\Models\User`, UUID ids, PHP-style
    escaped JSON; `sender_data` is an object in order notifications but a JSON **string** in management ones.
12. SMS always prefixes `966`; OTP is `1111` unless `use_sms_service=enable`; OTP/reset codes are returned in responses
    (`dev_message`, `data.code`) — the apps may rely on this in non-SMS mode.
13. Uploaded-file URLs use `APP_URL` (public disk) while default images/order icons use the **request host**; keep
    `public/dashboardAssets/**` and `/storage/**` paths. GIFs keep original name with `{uuid}___` prefix; other images
    are re-encoded with Laravel `hashName()`; files get `{unix}___file_{original}`.
14. Saving models triggers observers that **upload files from the current request** (`image`, `ar[image]`, `en[image]`,
    `images[]`, `size_guide`, `avatar`, `health_certificate`) and create return-order items — this side-effect behavior
    must move into explicit service code in .NET.
15. Polymorphic `app_media.app_mediaable_type` stores PHP class names (`App\Models\Category` …) — keep the strings.
16. `users.*_token` columns are Laravel-encrypted with `APP_KEY` (AES-256-CBC + HMAC JSON envelope).
17. MySQL connection is `utf8` (3-byte) + `strict=false`; EF Core with `utf8mb4`/strict modes can change truncation and
    zero-date behavior. Spatial columns (grimzy) on cities/countries/districts.
18. Dates: `timezone=Asia/Riyadh`; Eloquent `toJson()` (used for `sender`/`sender_data` strings, `coupon_data`) emits
    ISO-8601 UTC with microseconds (`2026-06-28T10:00:00.000000Z`); `order_status_times` use `date("Y-m-d H:i")` local.
19. Rate limit 60/min per user-or-IP on all API routes.
20. `setting()` returns `false` (not null) when absent; several pricing defaults differ between code paths
    (`app_percentage` 15 at order creation vs 1 in `appPrice()`, VAT default 1%).
21. Checkout/pricing traits contain latent bugs (undefined `$guestToken`, `$distance`, city shipping × providers × 75%,
    coupon percentage maths) — port observed outputs, verified with golden tests.
22. No payment verification: `transactionId` is trusted. No scheduler, no queue workers, no live realtime — nothing to
    port there, but confirm with the Flutter/Vue repos that no Echo/Pusher client is active.
23. Dead/broken code to drop, not port: `routes/api.php` (fully commented), `routes/dashboard/web.php`, Blade
    dashboard + `AdminMiddleware`, `Dashboard\AjaxController` (missing models/services), `RoleController` (web),
    mail notifications (missing views), `SMSService`, `SendFCMNotification`, `LogAction*` (unless audit logging is
    wanted), legacy `ma7ta_*` channels, `apility/laravel-fcm`.
24. `ar/auth.php` leading whitespace can inject a space into responses when that group loads.
25. Pending roadmap (§9) adds `orders` columns, coupon audience, invoices/sequences and a permission-enforcement layer —
    design the .NET schema/authorization to include them; their numbering must be concurrency-safe.

---

## Appendix — Files read (line counts)

**HTTP kernel / middleware / exceptions / providers / helpers**
`app/Http/Kernel.php` 82 · `app/Http/Middleware/AdminMiddleware.php` 54 · `Authenticate.php` 24 · `ClientMiddleware.php` 27 ·
`EncryptCookies.php` 17 · `HttpsProtocol.php` 29 · `LogingActionMiddleware.php` 32 · `PreventRequestsDuringMaintenance.php` 17 ·
`ProviderMiddleware.php` 27 · `RedirectIfAuthenticated.php` 36 · `TrimStrings.php` 19 · `TrustHosts.php` 20 ·
`TrustProxies.php` 23 · `UserMiddleware.php` 27 · `VerifyCsrfToken.php` 17 · `setLocale.php` 21 ·
`app/Exceptions/Handler.php` 110 · `app/Providers/AppServiceProvider.php` 41 · `AuthServiceProvider.php` 30 ·
`BroadcastServiceProvider.php` 29 · `EventServiceProvider.php` 36 · `RouteServiceProvider.php` 97 ·
`app/Http/helpers.php` 659 (composer autoload `files`)

**Console / events / listeners / jobs / notifications / services / traits / rules / observers**
`app/Console/Kernel.php` 41 · `app/Events/LogActionEvent.php` 34 · `app/Listeners/LogActionListener.php` 72 ·
`app/Jobs/SendFCMNotification.php` 45 · `app/Notifications/Auth/ResetPassword.php` 49 · `Auth/VerifyApiMail.php` 59 ·
`Contact/ContactNotification.php` 68 · `Contact/MessageNotification.php` 62 · `General/GeneralNotification.php` 96 ·
`ManagementNotification.php` 61 · `Order/Client/ChangeOrderStatusNotification.php` 76 ·
`Order/Provider/ChangeOrderStatusNotification.php` 77 · `Order/Provider/ChangeReturnOrderStatusNotification.php` 75 ·
`Product/ProductVerificationApprovedNotification.php` 74 · `Product/ProductVerificationRejectedNotification.php` 74 ·
`app/Services/ProductVerificationService.php` 714 · `app/Services/SMSService.php` 117 · `app/Traits/Cart.php` 250 ·
`app/Traits/OrderOperation.php` 378 · `app/Rules/PhoneNumberByCountry.php` 60 ·
`app/Observers/` About 48, Category 43, Color 42, Country 59, Coupon 43, Privacy 48, Product 76, Provider 43,
ProviderProductRate 26, ReturnOrder 36, Slider 48, Term 48, User 88

**Controllers in scope (+ auth controllers read for §1)**
`app/Http/Controllers/Controller.php` 13 · `Auth/ConfirmPasswordController.php` 40 · `Auth/ForgotPasswordController.php` 22 ·
`Auth/LoginController.php` 144 · `Auth/RegisterController.php` 73 · `Auth/ResetPasswordController.php` 30 ·
`Auth/VerificationController.php` 42 · `Dashboard/AjaxController.php` 197 · `Dashboard/RoleController.php` 153 ·
(context) `Api/Client/Auth/AuthController.php` 320 · `Api/Dashboard/Auth/AuthController.php` 47 ·
`Api/Provider/Auth/AuthController.php` (login/2nd-step sections) · `Api/Dashboard/Notification/NotificationController.php`
(store/index) · `app/Http/Requests/Api/ApiMasterRequest.php` 29 · `Api/Client/Auth/loginRequest.php` ·
`Api/Dashboard/Auth/LoginRequest.php` (rules)

**Routes**
`routes/api.php` 165 (all commented) · `routes/api/client.php` 155 · `routes/api/dashboard.php` 176 ·
`routes/api/provider.php` 134 · `routes/api/v2/client.php` 22 · `routes/api/v2/dashboard.php` 29 ·
`routes/api/v2/provider.php` 20 · `routes/web.php` 36 · `routes/dashboard/web.php` 72 (all commented) ·
`routes/channels.php` 41 · `routes/console.php` 18

**Config (20)**
`app.php` 233 · `auth.php` 117 · `broadcasting.php` 64 · `cache.php` 110 · `cors.php` 34 · `database.php` 148 ·
`fcm.php` 14 · `filesystems.php` 72 · `hashing.php` 52 · `image.php` 20 · `jwt.php` 304 · `laravellocalization.php` 346 ·
`logging.php` 105 · `mail.php` 110 · `queue.php` 93 · `services.php` 33 · `session.php` 201 ·
`trackable_product_fields.php` 113 · `translatable.php` 145 · `view.php` 36

**Lang / views**
`resources/lang/ar/` api 121, auth 16, dashboard 684, pagination 17, passwords 21, validation 359 ·
`resources/lang/en/` api 123, auth 20, dashboard 140, pagination 19, passwords 22, validation 362 ·
`resources/views/welcome.blade.php` 132 · `dashboard/auth/layout` 125, `login` 33 · `dashboard/error/403` 19,
`403_notauth` 97, `404` 22, `404_notauth` 99, `503` 117 · `dashboard/home/index` 5 · `dashboard/layout/ajax/search` 22,
`alert` 59, `customizer` 122, `delete_modal` 25, `footer` 7, `header` 221, `layout` 55, `meta` 7, `notify_modal` 56,
`scripts` 26, `sidebar` 409, `styles` 55 (legacy Blade; skimmed for routes/notification usage — no API contract)

**Build / deploy / tests / env**
`composer.json` 81 · `package.json` 24 · `webpack.mix.js` 16 · `Procfile` 1 · `phpunit.xml` 31 · `docker/Dockerfile` 21 ·
`docker-compose.yml` 63 · `.htaccess` 22 · `public/.htaccess` 21 · `public/index.php` 55 · `public/web.config` 28 ·
`server.php` 21 · `.env` 63 (keys only) · `tests/CreatesApplication.php` 22 · `tests/TestCase.php` 10 ·
`tests/Feature/ExampleTest.php` 21 · `tests/Unit/ExampleTest.php` 18 · `public/` asset dirs: `css`, `js`,
`dashboardAssets/{css,fonts,images,js,order_icons,scss,vendors}`, `storage` → symlink · `storage/` layout:
`app/public/images/{categories,sliders}`, `framework/{cache/data,sessions,testing,views}`, `logs`
(no `.env.example` in repo)

**Vendor checks (behavior verification only)**
`vendor/laravel/framework/.../Foundation/Application.php` (VERSION) · `.../Foundation/Exceptions/Handler.php`
(`invalidJson`, `convertExceptionToArray`) · `.../Validation/ValidationException.php` ·
`vendor/tymon/jwt-auth/src/Providers/AbstractServiceProvider.php` (parser chain) · `.../Http/Parser/AuthHeaders.php` ·
`.../JWT.php` (`prv`) · `.../JWTGuard.php`

**Roadmap / meta**
`docs/superpowers/specs/2026-06-28-ewan-client-requirements-design.md` 223 · `docs/consent/ewan-2026-features-consent.en.md` 109 ·
`docs/consent/ewan-2026-features-consent.ar.md` 109 · `specs/001-targeted-coupons/` spec 252, plan 177, data-model 102,
research 82, tasks 163, quickstart 54, contracts/client-coupon-api 50, contracts/dashboard-coupon-api 56,
checklists/requirements 40 · `specs/002-courier-delivery/` spec 294, plan 175, data-model 89, research 84, tasks 188,
quickstart 53, contracts/courier-mobile-api 40, contracts/dashboard-courier-api 32, contracts/provider-courier-api 23,
checklists/requirements 42 · `specs/003-accountant-invoicing/` spec 287, plan 176, data-model 109, research 73, tasks 177,
quickstart 54, contracts/finance-reports-api 28, contracts/invoices-api 27, contracts/payouts-api 22,
contracts/settlements-api 27, checklists/requirements 40 · `.speckit/project.yml` 49 · `.specify/memory/constitution.md` 50 ·
`.specify/feature.json` · `CLAUDE.md` 5 · `README.md` 62 (stock Laravel README)
