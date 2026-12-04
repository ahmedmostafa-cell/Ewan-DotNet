# 11 — Independent coverage audit of reports 02–09 (and gap closure)

**Date:** 2026-12-04. **Auditor:** independent pass, not anchored on the original readers' conclusions.
**Question:** was every line of every in-scope source file in the four Ewan repos read, and do the gap files change anything in reports 02–09?

**Short answer:**
- Coverage is now complete. The only exceptions are generated, vendored or dead-data files, listed in §7 with a reason for each.
- The gaps held no new **live** API endpoint.
- The audit found **one large finding that adds to reports 07 and 08** (§5.1). Most of the endpoints that the Vue Admin and Vue Provider SPAs call from **live** screens have **no route in Laravel at all**. Reports 07 and 08 document these endpoints as contract that .NET must honour, but nothing in Laravel implements them today.
- It also found **one live Flutter call with no backend**, `POST contributor/fcm_update` (§5.2).

---

## 0. Method

1. **Enumeration.** In each repo I ran `git ls-files -co --exclude-standard`, so untracked files are included.
   - **Excluded:** `vendor/`, `node_modules/`, `.git/`, `build/`, `.dart_tool/`, `storage/`, `dist/`, `docs/dotnet-migration/**`, lock files, and binary assets (images, fonts, audio, video, `.ico`, `.jar`, `.jks`).
   - **Also excluded, as generated build output:** Flutter `ios/build/**`, which is committed to git (86 files).
2. **Parsing the appendices.** I parsed the "Files read" appendices of 02–09 and matched every repo file against them by path suffix.
   - Ambiguous suffix hits were re-checked by hand. For example, `Dashboard/City/CityRequest.php` matched `Api/Dashboard/City/CityRequest.php`, but `app/Http/Requests/Dashboard/**` itself was never read.
   - Files named only by basename, folder or glob were checked against each report's own scope statement.
3. **Body-mention check for the Vue repos.** Each Vue repo has a single report, so I also listed the files that appear **only** in the appendix and are never discussed in the report body.
   - 07: 9 such files. I read them myself.
   - 08: 188 such files. I swept them for HTTP calls, URL props and storage access (§4).
4. **Mechanical cross-checks of the reports against the code:**
   - Every literal axios URL in both Vue `src/` trees: 242 in Admin, 208 in Provider. Every URL-prop literal: 120 in Admin, 103 in Provider. Every `url:` literal in Flutter `lib/`: 50.
   - All of them were looked up in the matching report. **0 were missing from the reports.**
   - Every route in `routes/api/{client,provider,dashboard}.php` and `v2/*` was looked up in 02, 03 and 04. **0 were missing.**
5. **Reconciliation against the real route table.** I ran `php artisan route:list --json`, which is read-only and returned 362 routes. I then reconciled it with the LIVE endpoint tables in 07 §6.1–6.8 and 08 §6.a, and with the Flutter call sites (§5).
6. **Gap closure.** I read every gap file in full, with the exceptions in §7.

No project file was modified. Only this report was written.

---

## 1. Per-repo totals

| Repo | Files enumerated | Excluded (reason) | **In scope** | Covered by 02–09 | **Gaps found → closed here** | Remaining exceptions (§7) |
|---|---|---|---|---|---|---|
| Ewan-Laravel | 1,667 | 866 `public/dashboardAssets/**` (Vuexy theme + vendor JS/CSS); 50 `.claude/**` + `.specify/**` (Spec Kit tooling, not app code) | **751** | 641 | **108 files / 5,609 lines read in full** + 2 generated bundles verified | 2 generated bundles; theme folder |
| Ewan-Flutter | 430 | 86 `ios/build/**` (committed build output); 7 Lottie animation JSONs (binary-like asset data); `ios/Podfile.lock` (lock file) | **336** | 293 | **43 files / 3,017 lines** (40 read in full, 3 generated verified mechanically) | `project.pbxproj` object graph; `assets.gen.dart` accessor bodies |
| Ewan-Vue-Admin | 560 | — | **560** | 556 (07 states its own exceptions) | **4**: `ar1.json`, `en1.json`, `urd.json` (07 checked keys only), plus FontAwesome `all.min.css` (07 sampled it). Also read the 9 files the report body never mentions | values of `ar1`/`urd`; vendor CSS |
| Ewan-Vue-Provider | 497 | — | **497** | 497 (08 claims all were read in full) | 0 true gaps. The 188 files the body never mentions were swept for API calls: none found that 08 lacks. The same 4 dead/vendor files are byte-identical to Admin (same md5) | same as Admin |

Line totals for the gap groups are listed in §2.

---

## 2. Gap files — Laravel (108 + 2)

### 2.1 `resources/views/**`: 21 files, 1,713 lines. Report 06 only skimmed these.

**Files:**
- `welcome.blade.php` (132) is the stock Laravel splash page. It is never routed.
- `dashboard/auth/layout` (125) and `login` (33) make up the Vuexy login page. The form posts to `dashboard.post_login` with a `username` field (email or phone), `password` and `remember`.
- `dashboard/error/`:
  - `403` (19) and `404` (22) extend the admin layout.
  - `403_notauth` (97) is the stock Vuexy "403 - Forbidden!" page.
  - `404_notauth` (99) is a standalone page showing the logo and `setting('project_name')`.
  - `503` (117) is a "We are launching soon" countdown, hard-coded to 2020-06-20.
- `dashboard/home/index` (5) is empty.
- `dashboard/layout/*`:
  - `layout` (55), `meta` (7), `styles` (55), `scripts` (26) and `footer` (7). The footer falls back to the app name "العالمية الحرة" and the year 2022.
  - `header` (221): bell notifications, a locale switcher and the profile menu. It also contains Vuexy demo search data.
  - `sidebar` (409): only Home, Settings, Managers and Roles are uncommented. Everything else (district, selender, car_type, available_day …) is commented out.
  - `customizer` (122), `alert` (59) and `delete_modal` (25).
  - `notify_modal` (56) uses laravelcollective `Form::`.
  - `ajax/search` (22).

**Are any server-rendered pages used by real users? No.** Using `routes/web.php` plus the real route table:

| Web route | What actually happens | Port to .NET? |
|---|---|---|
| `GET /test` (outside the locale group, no auth) | Returns the plain string `true`. | Only if someone uses it as an uptime probe. Check hosting monitors. |
| `GET /{locale?}/dashboard/login` | Renders the Vuexy login page. This works. | No. |
| `POST dashboard/login` | Session login with `is_active=1`. `username` is matched against email or phone. Super-admins and admins are redirected to `dashboard/`, but `routes/dashboard/web.php` is fully commented out, so this ends at an HTML 404. | No. Dead end. |
| `GET activate/{code}` | `view('dashboard.auth.getPassword')`. **That view does not exist**, so the request returns 500. | No. |
| `POST setPassword` | `LoginController` calls `User::where(...)` without importing `App\Models\User`, so it fails with **Class not found** (500) on every call. | No. |
| `GET password/reset`, `GET password/reset/{token}` | The stock traits render `auth.passwords.email` and `auth.passwords.reset`. **Neither view exists**, so both return 500. | No. |
| `POST password/email` | Would send Laravel's default reset mail, but its link leads to the broken page above. | No. |
| `POST logout` | Session logout. It redirects to route `login`, which does not exist (only `dashboard.login` exists). | No. |
| `GET /` | `view('site.index')` does not exist, so it returns 500. This matches 06. | No. |

**Other findings in the views:**
- There is **no payment-callback, activation or reset page that works**. Laravel also has no web route for a payment return. The only payment-related route is the API `POST api/client/orders/{id}/is_payment`.
- **Error views can reach API clients.** `app/Exceptions/Handler.php` renders `dashboard.error.404_notauth` (HTML) for any HttpException when the request is not `wantsJson()`. This is already in 06 §2.
  - Clarification: the Vue apps send axios's default `Accept: application/json, text/plain, */*`, which counts as `wantsJson()`, so they get JSON.
  - An API client that sends no `Accept: …json` header gets the Vuexy HTML 404.
- `AppServiceProvider` view composers (`dashboard.layout.sidebar` and `dashboard.layout.header`) only affect these dead pages.
- The header and the Dashboard resources (§2.3) call `route('dashboard.notification.index')`, `route('dashboard.client.show')` and similar. Those route names no longer exist, so any render of a full-layout page would throw.

### 2.2 FormRequests that nothing read: 41 files, 2,003 lines (all dead)

**`Api/Auth/*` (9 files):**
- ChangeRequest (53), CheckRequest (51), CodeApiRequest (49), DriverRegisterSecondStepRequest (72), LoginRequest (48), LogoutRequest (32), PasswordRequest (32), SendRequest (42), SignUpRequest (64).
- Legacy ride-hailing ("ma7ta") template: driver car images, `brand_id`, `car_model_id`, `plate_number size:7`, `health_certificate`.
- **`SignUpRequest::rules()` starts with `dd($this->all())`.**

**Other `Api/*` (3 files):**
- `Api/Chat/ChatRequest` (42): message_type `text|image|order|location|file|sound`.
- `Api/Contact/ContactRequest` (40).
- `Api/Profile/UpdatePasswordRequest` (40): closure error text "كلمة المرور القديمة غير صحيحة".

**`Dashboard/**` (29 files). Report 04 excluded these on purpose, and that was correct, because none is used by an API route:**
- **Driver/ride-hailing template:**
  - Brand (35), CancelReason (35), Car (78; plate letters joined into `plate_number`), CarModel (35).
  - Package ×6: DriverPackage (72), PointOffer (49), PointPackage (43), SubscribeAllDrivers (45), Subscribe (48), UpdateSubscribtion (41).
  - User ×7: AcceptDriverData (33), ChangeDriverType (32), Client (66; uses `PhoneNumberByCountry`), Driver (76), Manager (58), Notification (42; status filters like `wait_accept_drivers`, `with_special_needs`).
  - Order/OrderStatus (30; ride statuses).
  - Store (41), Faq (38).
- **Generic CRUD:**
  - Category ×2 (35 each), City (36), Country (37; `unique:country_translations`), Contact (32).
  - Product (50; `store_id exists:stores`, but that table does not exist).
  - Profile ×2 (37, 39), Role (38; `permissions.*.*` arrays).
- **`Setting/SettingRequest` (202)** is a large legacy settings key list: `app_commission`, `tax`, `min_limit_withdrawal` (min 10), `sms_provider in:hisms,net_powers,sms_gateway`, `register_in_elm`, `salfni` and mail-server keys. Arabic digits go through `convertArabicNumber`. **It is not the live settings contract.** Report 04 documents `Api/Dashboard/Setting`.

**Who uses them:** only unrouted controllers (`Api/User/*`, `Api/Help/HomeController`, `Dashboard/AjaxController`, `Dashboard/RoleController`). `AjaxController` also imports `Requests\Dashboard\WalletTransaction\WalletTransactionRequest`, **which does not exist**.

### 2.3 API resources that nothing read: 27 files, 866 lines (all dead)

**`Api/Help/*` (14 files):**
- Brand (23), CancelReason (22), CarModel (22), CarType (23).
- `Categories/{Main(28),SecondSub(24),Sub(27)}`: fuel-litre pricing template.
- City (22), Country (25; `key`=phonecode, `flag`=image), District (22).
- FavoriteTime (22), Selender (22), SimpleUser (26), Slider (23).
- **Note:** `Api/Help/RejectReasonResource` (in the same folder) **is** live, and 02/03 cover it.

**`Api/Notification/*`:**
- `NotificationCollection` (25) and `NotificationResource` (154).
- They reference models `Chat` and `OrderOffer`, **which do not exist**, and contain a duplicated `case 'new_order'`.
- The live notification shapes are in 02, 03 and 04.

**`Api/User/*`:**
- Chat (61), Messages (41), MoneyTransferCollection (24), UserProfile (34), Wallet (31; `can_borrow`/`salfni` logic), WalletTransaction (24).
- MoneyTransfer (27) imports `App\Http\Resources\Help\SimpleUserResource`, **which does not exist**.

**`Dashboard/*`:**
- Client/ClientResource (25) and User/UserResource (25) are DataTables envelopes (`draw`, `recordsTotal`).
- SingleClient (33) and SingleUser (31) use dead route names.

**Consumers:** only unrouted `Api/User/*`, `Api/Help/*` and the Blade-era controllers. **Nothing here affects the API contract.**

### 2.4 Validation language files: 2 files, 721 lines

Report 03 only sampled these. Report 06 listed them. Now read in full. Reports 02, 03 and 04 already record that the `en` attribute map is mostly Arabic. The quirks below are new; keep them in mind if .NET wants byte-identical messages:
- **`ar` `'amount' => ' '`** (a single blank). Messages for `amount` therefore render as `" مطلوب."`. **`en` `'amount'`** is `'مقدار المال '`.
- The per-locale loop sets **`{locale}.desccategory_ids`**, a typo for `.desc`. As a result, `ar.desc` and `en.desc` have **no** friendly attribute name and fall back to Laravel's default key rendering.
- **`ar` `min.file`** contains the stray text `size_id` ("يجب أن size_idيكون …").
- **`ar` `in`** says ":attribute غير موجود" ("does not exist"), not "invalid".
- **`en` has keys that `ar` lacks:** `multiple_of`, `prohibited`, `prohibited_if` and `prohibited_unless`. With locale `ar`, those rules fall back through the configured fallback locale.
- **Duplicate keys inside `$attributes`, where PHP keeps the last one:** `car_model_id` (ar → "موديل السيارة"), `title`, `date`, `order_status`, `car_number` and `car_part_id` (en).
- **Locale-name entries** in both files: `ar.name` = "field " + `dashboard.ar.name` in en, and " " + … in ar. The leading-space and double-space artefacts that 04 noted come from here.
- `auth.php`: `ar` lacks the `password` key. `passwords.php`: `en` lacks the `password` key.

### 2.5 Misc root and build files: 17 files, 306 lines

| File | Lines | Content / relevance |
|---|---|---|
| `artisan` | 53 | Stock. |
| `bootstrap/app.php` | 55 | Stock. It binds `App\Http\Kernel`, `App\Console\Kernel` and `App\Exceptions\Handler`. |
| `bootstrap/cache/.gitignore`, `database/.gitignore` | 2, 1 | Ignore rules. |
| `.editorconfig`, `.styleci.yml`, `.gitignore` | 15, 13, 29 | Tooling. `.env` is git-ignored, consistent with 06. |
| `error_log` | 0 | Empty cPanel log, committed. |
| `public/robots.txt` | 2 | Allows everything. |
| `public/mix-manifest.json` | 4 | Laravel Mix outputs `/js/app.js` and `/css/app.css`. |
| `resources/js/app.js`, `resources/js/bootstrap.js` | 1, 41 | Stock Mix entry: lodash, popper, jquery, bootstrap, axios with `X-Requested-With`. Echo is commented out. |
| `resources/css/app.css`, `resources/sass/_variables.scss`, `resources/sass/app.scss` | 0, 19, 8 | Stock Bootstrap 4 theme. |
| `.vscode/launch.json`, `.vscode/tasks.json` (untracked) | 35, 28 | Local dev: Xdebug on 9003, `php artisan serve` on 127.0.0.1:8000, and `migrate:fresh --seed`. |

**Generated bundles, verified but not read line by line:**
- `public/css/app.css` (10,006 lines) is a compiled Bootstrap v4.6.0.
- `public/js/app.js` (589 lines) is a Mix **dev** build, using `eval-source-map`. Its module list contains only `node_modules/{axios,bootstrap,jquery,lodash,popper.js,process}` and `resources/{js/app.js,js/bootstrap.js,sass/app.scss}`. **No app logic and no endpoints.** No Blade view loads either file.

**`public/dashboardAssets/**` (866 text files):** the third-party Vuexy theme plus vendor libraries.
- I inspected the project-custom parts.
- `js/custom/scripts.js` (162 lines, read in full) holds generic jQuery helpers: `deleteModal` (AJAX DELETE to a route passed in), `editModal` (POST notification), print, image preview and a duplicated `countDown`.
- The rest of `js/custom` and `css/custom` is libraries (autocomplete, moment locales, Hijri date) or styling.
- None of it contains API URLs. Only the dead Blade layout uses it.

**Already covered elsewhere (no gap):**
- `db-scripts/…/remove_children_and_verify_all.sql` is covered by 05 §2/§7.
- `database/factories/UserFactory.php` is covered by 05.
- `docs/consent/**`, `docs/superpowers/**` and `specs/**` are covered by 06.
- `.htaccess`, `public/.htaccess`, `public/index.php` and `public/web.config` are covered by 06. Re-checked: the root `.htaccess` rewrites to `public/` and registers `ea-php82`, and `web.config` holds IIS rewrite rules. There is no other `public/*.php`.

---

## 3. Gap files — Flutter (43 files, 3,017 lines)

| Group | Files (lines) | Findings |
|---|---|---|
| Toolchain | `.fvmrc` (3), `.metadata` (45), `devtools_options.yaml` (1), `.gitignore` (55), `android/.gitignore` (13), `ios/.gitignore` (34) | FVM pins **Flutter 3.27.1**. `.metadata` records Flutter revision `ba39319…` on stable. **In `android/.gitignore` the keystore and `key.properties` ignore rules are commented out** (see below). |
| Android build | `android/build.gradle` (35), `settings.gradle` (11), `gradle.properties` (6), `key.properties` (3) | AGP 8.1.0, Kotlin 1.9.22, google-services 4.3.15. The Crashlytics gradle plugin is commented out. **`key.properties` (storePassword, keyPassword, keyAlias, storeFile) and `android/app/upload-keystore.jks` are committed to git.** That is a release-signing secret in the repo, so rotate it or move it out. Values are deliberately not reproduced here. |
| Android app | `MainActivity.kt` (6), `src/profile/AndroidManifest.xml` (7), 9 `res/**` XML files (112 total) | `MainActivity` is in package `com.ewanapp.ewan`, but the file lives under the directory `com/ewanelqassim/ewan`. That is harmless in Kotlin but confusing. The profile manifest has only the INTERNET permission. The rest is the splash/launch theme (`@drawable/background` + `@drawable/splash`) and an adaptive icon. |
| iOS project | `Podfile` (44), `Debug.xcconfig`/`Release.xcconfig` (2/2), `AppFrameworkInfo.plist` (26), `project.pbxproj` (784), `Runner.xcscheme` (98), 6 workspace/settings files (49), 2 storyboards (70), `Runner-Bridging-Header.h` (1), `RunnerTests.swift` (12) | Bundle id is `com.ewanapp.ewan` and the product is `ewanelqassim.app`. **`MARKETING_VERSION` is 1.0.4, but Android `versionName` is 1.0.5 (versionCode 8) and `pubspec` says `1.0.0+1`.** **The iOS deployment target is 12.0 in the pbxproj but `platform :ios, '15.5'` in the Podfile.** Code signing is Automatic with entitlements `Runner/Runner.entitlements`, and `CFBundleDisplayName = $(APP_NAME)`. The build phases are the stock CocoaPods ones plus `xcode_backend.sh`. There is no Crashlytics dSYM upload phase. `RunnerTests` is the empty template. |
| Translations | `assets/langs/en-USA.json` (297), `ar-SA.json` (297) | 09 counted 296 keys. Read in full now: **UI strings only; no backend error keys and no URLs.** The keys `currency` = "EGP"/"ج.م" and `shipping_to_egypt` are left over from a template and **never used** (no `LocaleKeys.currency` reference). The app shows the currency string that the API returns (SAR, see 03/09). |
| Lottie notes | `assets/loattie/path_lottie.text` (19) | Source URLs on lottiefiles.com for the animations. Design notes only. |
| Generated | `lib/gen/locale_keys.g.dart` (347), `fonts.gen.dart` (42), `assets.gen.dart` (596) | Verified mechanically: `locale_keys` holds exactly the same 296 keys as the JSON. `fonts.gen` lists Inter and Montserrat. `assets.gen` contains only asset-path accessors. **No network logic**, confirming 09. |

**`lib/testing/*` and `test/*`** (09 listed them; I re-read them in full):
- `save_state_handler.dart` (151) is a Flutter `RestorableRouteFuture` sample with its own `main()`.
- `timer_counter.dart` (87) and `view.dart` (113; a camera "BPM calculator") are **entirely commented out**.
- None of them is imported from `lib/`, so all three are dead.
- `test/widget_test.dart` is the default counter test, which would fail against `MyApp`. `test/json.json` is empty.

**Committed build output:** `ios/build/**` holds 86 tracked files (XCBuildData PIF cache). This is repo hygiene only and contains no source.

---

## 4. Vue repos — gap closure and verification

**Admin (07):**
- The 9 files that only the appendix mentions are now read in full:
  - `src/mixins/mixins.ts` (25): `imgError` fallback to `/logo.png`.
  - `plugins/veeValidate.ts` (8) and `plugins/webfontloader.ts` (15): Roboto.
  - `plugins/vuetify.ts` (43): theme colours `primary #335099`, `error #FF445B`, `success #0FB015`, plus the vue-i18n adapter.
  - `store/index.ts` (4): Pinia.
  - `src/types.d.ts` (311): POS template types such as `CartType`, `TableType` and `orderSummaryType`, used only by the dead POS store.
  - `src/vite-env.d.ts` (9).
  - `products/show1/Items.vue` (54): a dead tab wrapper that imports missing `./ItemsDetails/*`.
  - `tsconfig.json` (37) and `tsconfig.node.json` (11).
  - No HTTP in any of them.
- **`en1.json` (1,660 lines) is read in full.** It is the vocabulary of a restaurant POS product ("MEA Telecome"): tables, KOT, loyalty, aggregators (talabat, deliveroo, noon), HR. That matches 07.
- For `ar1.json` and `urd.json`, I read the values of every key that is not in `en1`: 41 keys in `ar1` and 206 in `urd`. The `urd` extras use marketplace vocabulary (banks, stories, deals, retailers).
- A grep of all three files for URLs, `api/` and `.php` returns **0** hits.
- Nothing imports them. Only `ar.json` and `en.json` are imported, in `plugins/i18n.ts`.

**Provider (08):**
- 188 files are never mentioned in the report body. They are mostly presentational components, styles, the dead locales and dead `menu-setup`/`store-setup` steps.
- In those files:
  - **No axios call sites.** Five files `import axios` but never call it: `deals/show/Form.vue` and four `menu-setup/*` steps.
  - No URL-prop literals.
  - `localStorage` is touched only by `utils/createBills.ts` (`order_bill`) and `utils/createCart.ts` (`cart`). Both are POS template code.
- The provider's `ar1`, `en1`, `urd` and `all.min.css` are byte-identical (same md5) to Admin's.

**Both repos:** the axios URL and URL-prop literals found in code were all present in 07 and 08 (§0 step 4). Report 08's appendix claim is therefore consistent with the code.

---

## 5. Findings that contradict or add to reports 02–09

### 5.1 [HIGH — adds to 07/08] Most "LIVE" Vue endpoints do not exist in Laravel

Reports 07 and 08 document the consumer contract: what the SPAs call and must keep working with zero FE change. Neither report checks those calls against Laravel's route table. 07 §6.10 says "verify the rest in the backend cross-check doc", and that document does not exist. I did the check against `php artisan route:list` (362 routes). A POST with `_method` spoofing was accepted as a match for PUT, PATCH or DELETE.

| SPA | LIVE method+path combinations parsed | Match a Laravel route | **No Laravel route** |
|---|---|---|---|
| Admin (07 §6.1–6.8, base `/api/dashboard`, `/api/v2/dashboard`, `/api/general`) | 309 | 141 | **168** |
| Provider (08 §6.a rows not marked DEAD, unrouted, [U], [D] or menu-setup; base `/api/provider`) | 218 | ≈25 | **≈193** |

**Resource families the Admin SPA calls that have no route at all under `/api/dashboard` (54):**
- **Auth/registration:** `first_step_for_register`, `verify`, `resend_code`, `edit_number`, `second_step_for_register`, `forgot_password`, `check_code`, `reset_password`, `provider_data`. These are copies of the provider portal's auth flow.
- **Reports:** `reports`.
- **Catalogue:** `brands`, `categories` (plural), `categories-without-paginated`, `features` (plural), `facility-types`.
- **Reference data:** `banks`, `shipping_companies`, `story_themes`, `review_questions`, `zones`, `ticket-types`.
- **Website CMS:** `home-hero-section`, `home-hero-point`, `home-united-nations-goals-content`, `about-hero-content`, `about-content`, `about-values`, `blog-hero-content`, `event-hero-content`, `our-service-hero-content`, `governance-*` (2), `blogs`, `events`, `goals-and-service`, `services`, `united-nations-goals`, `members`, `organizational-structure`, `list/organizational_structure`.
- **Content moderation:** `stories`, `deals`.
- **People:** `providers` (Laravel has `provider`), `providers-without-paginated`, `change-provider-status`, `change-user-status`, `join-request`.
- **Finance:** `all_transations`, `delete_return_order` (07 §6.10 already flagged these two).
- **Support:** `contacts`, `tickets`, `close-ticket`.
- **Uploads: the whole `/api/general/*` family.** `attachments` and `multi-attachments` are the upload step that **every** Admin and Provider form uses before it saves. **Laravel has no `general` routes at all.**

**Pure naming mismatches that 404 today:**
- `cities-without-paginated` vs Laravel `cities_without_pagination`.
- `districts-without-paginated` vs `districts_without_pagination`.
- `providers…` vs `provider…`.

**The Provider SPA** calls 65 resource families that are absent under `/api/provider`. They include the same CMS, catalogue, support, story and deal families as Admin, plus `admins`, `role`, `role-names`, `permission_not_paginated`, `users`, `providers`, `cities`, `districts`, `countries` CRUD, `sizes`, `sliders`, `pages`, `settings`, `cancel_reasons`, `features`, `is_active`, `delete_ids`, `restore_ids` and `test`. **Only the provider order, product, wallet, profile and auth endpoints, and a few lookups, exist in Laravel.**

**What this means for the migration:**
1. These screens return 404 today, so the SPAs show their NotFound/BackError components. For these families **there is no Laravel behaviour to preserve**. They are a **new-build backlog**, or out of scope, and the product owner has to decide which.
2. If .NET implements them so the SPAs "keep working with zero FE change", the contract must come from the FE notes in 07 and 08, not from Laravel.
3. `/api/general/attachments` and `/api/general/multi-attachments` are blockers for **any** working create/edit form that uploads images. Decide early who owns them.
4. Caveat: the reconciliation is automated. A few bracket-notation rows (`about[/{id}]`, `terms[/{id}]`, `permission_category[/{id}]`) were treated as matches, not misses. The family lists above were re-checked against the route table at resource level.

### 5.2 [MEDIUM — adds to 02/06/09] Flutter calls `POST /api/contributor/fcm_update` at startup, and Laravel has no such route

- 09 (A18) documents the call. It fires at startup when the user is authenticated and the FCM token has changed.
- Laravel has no `contributor` prefix anywhere, so every call returns **404**. The app checks only the status code, so the failure is silent.
- Effect: device tokens are refreshed only through the `device_token` fields on login, register, verify, check_code and logout.
- **Recommendation:** in .NET, either implement `contributor/fcm_update` (`type`, `device_token`) or return 2xx, and preserve the current FCM fan-out semantics.
- The other Flutter calls without a route (`client/social-login`, `client/cart`, `client/delete_item/{id}`, `client/get_category`, `client/generate_token/{id}`, `flash_sale_products/{id}/remind_me`) are not triggered or are commented out, as 09 already says.

### 5.3 [LOW — adds detail to 06 §2] Web routes are all broken or dead

See §2.1. This confirms 06's conclusion "none are used by the SPAs" and adds the exact failure modes:
- missing views: `dashboard.auth.getPassword`, `auth.passwords.*` and `site.index`;
- the unimported `User` class in `storePassword`;
- dead route names in the header and resources;
- a login that redirects into an HTML 404.

Only `GET /test → "true"` works. Check whether any uptime monitor hits it before you drop it.

### 5.4 [LOW — adds to 03/04] Validation message quirks

See §2.4. These matter only if .NET aims for byte-identical 422 messages.

### 5.5 [SECURITY — adds to 09] Flutter release signing material is committed

See §3: `android/key.properties` and `android/app/upload-keystore.jks` are tracked. The version numbers also differ between Android, iOS and pubspec.

### 5.6 No contradictions found

Every gap file I read was either dead code or already consistent with 02–09:
- the Laravel dead requests and resources match 02's statement that `Api/User/**` and `Api/Help/**` are unrouted;
- the Flutter `lib/testing` files are dead;
- the Vue dead locales and POS types match the reports.

---

## 6. Coverage statement

**All in-scope files in all four repos are now covered.** Each was read in full by a report or by this audit, or verified mechanically where it is generated, with the exceptions below.

## 7. Still not read line by line (with reason)

| File(s) | Repo | Reason | What was verified instead |
|---|---|---|---|
| `public/dashboardAssets/**` (866 text files) | Laravel | Third-party Vuexy theme and vendor libraries. Only dead Blade pages use it. | Custom folders inspected. `js/custom/scripts.js` read in full. No API URLs. |
| `public/css/app.css` (10,006), `public/js/app.js` (589) | Laravel | Generated Laravel Mix bundles. | Header and module list: Bootstrap 4.6 and stock `resources/js`. No app code. |
| `.claude/**`, `.specify/**` (50) | Laravel | Spec Kit / Claude tooling added in commit `670db00`. Not application code. | Not relevant to the API. |
| `ios/Runner.xcodeproj/project.pbxproj` (784) | Flutter | Generated Xcode object graph. | Every build setting and every script build phase extracted (§3). |
| `lib/gen/assets.gen.dart` accessor bodies (596) | Flutter | FlutterGen output. | Non-accessor lines read. Asset list cross-checked. |
| `ios/build/**` (86), Lottie JSONs (7), `Podfile.lock` | Flutter | Build output, animation data, lock file. | — |
| `src/locales/ar1.json`, `urd.json`: values of keys shared with `en1` | Vue Admin + Provider (identical files) | Dead (never imported). They are Arabic and Urdu translations of the `en1` keys, which were read in full. | Extra keys read. URL grep returned 0 hits. Not imported (only `ar`/`en` are). |
| `src/styles/css/all.min.css` (FontAwesome Free 6.4.2, 102 KB) | Vue Admin + Provider (identical) | Vendor CSS. | md5 identical across repos. Header confirms the vendor. |

**Artefacts used by this audit** are in the session scratchpad and were not committed: file lists, match tables, `routes.json` and the reconciliation scripts.
