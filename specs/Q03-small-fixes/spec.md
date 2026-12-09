# Feature Specification: Q-03 — small backend fixes

**Story:** Q-03 · **Branch:** `q03-small-fixes` (from `origin/main` a9ef5cd) · **Scope:** extend-only (no migration)
**Input:** `docs/open-points.md` rows F107, F406, F412, F122, F308, F403, F503, F404, F413, F414 (manual QC, `docs/qc/`);
rev 4 §2 ("fix bugs; keep URLs, request fields and response shapes").

## Ground check (exists vs missing)
Laravel read with `git show origin/release:<path>`; .NET with `grep`/reads on a9ef5cd; consumers: Vue Admin and Vue
Provider `feature/ui-unified-shell` (`git show`), Flutter `release` (`origin/release`).

| Row | Laravel (origin/release) | .NET before | Consumer |
|---|---|---|---|
| F107 | Every list calls `->paginate(n)` without `->withQueryString()`, so `links.*` and `meta.links[*].url` carry only `?page=N` (`Client/Product/ProductController.php:114` and every other `paginate`). | `LaravelPaginator.ResourceCollection(…, string path, …)` printed `path?page=N` for all 28 paginated endpoints. | Flutter follows `links.next` (products, search, notifications, orders, reviews, vouchers), so page 2 of a filtered list lost its filters. Vue builds its own `?page=` and ignores links. |
| F406 | `SettingRequest.php:42` `min_provider_wallet => required|numeric|max:0`; read in `Client/Order/OrderController.php:126` (`balance <= min` stops ordering). | Same rule (`SettingFeatures.cs`). | Vue Admin `web-settings/index.vue:22` shows a warning (`minWalletApiBug`) that positive values are refused. |
| F412 | `Dashboard/Category/CategoryController.php:100` deletes without checks (sub-categories become main, product links stay). | Same (`DestroyCategory`). | Vue Admin `Deleter.vue` (success toast; on failure reads `message`). |
| F122 | No `contributor/fcm_update` route (`routes/api/*.php`); analysis 10 FN-2. | Not mapped. | Flutter `lib/config/firebase_notifications.dart:38` posts `type` + `device_token` on token refresh and reads only status 200. |
| F503 / F308 | `app/Exceptions/Handler.php:87,101,105` (and the 403/404 page branch) answer Arabic literals in every language. | `LaravelErrors` had the same Arabic constants. | Every consumer shows `message`. |
| F403 / F308 | `resources/lang/en/dashboard.php` `messages` block copied from Arabic (24 lines, e.g. `something_went_wrong_please_try_again`); `lang/en/validation.php` `attributes` copied from Arabic (146 names). | Same lang JSON (ported). | Toasts and validation lists in the English UI show Arabic. |
| F404 / F308 | Keys missing in one or both locales print the raw key: `dashboard/api.update.fail`, `app/driver.auth.personal_info_added_successfully` (settings save), `dashboard/api.delete.city`, `dashboard/admin.*`, `dashboard.incorrect_password`, `dashboard.messages.{delete_successfully,this_user_not_store,send_successfully}`, `dashboard.update.success`, `api.auth.code_is_true` (en), `api.orders.pay_type.*` (en; Tabby/Tamara in both), `dashboard.user.password_regex` (en). Arabic falling back to English: `api.messages.product_not_available`, `dashboard.messages.product_not_verified`, `dashboard.verification.changes_*`, `accept_return` push, `api.auth.phone_used_before`, `auth.password`, `validation.{multiple_of,prohibited,prohibited_if,prohibited_unless}`. | Same keys. | Vue Admin/Provider work around `pay_type_trans` (`components/ew/order.js:69`, `views/company/orders/index.vue`); other raw keys are shown as toasts. |
| F413 | `CategoryController.php:36-37`: `where(level)->whereTranslationLike(name)->orWhereTranslationLike(desc)` = `(level AND name) OR desc`. | Same (`CategoryFeatures` search). | Vue Admin `CategoryList.vue:43` labels keyword results from other levels. |
| F414 | `Dashboard/Feature/FeatureController.php:21` `whereTranslationLike('name', $keyword)` (no `%`). | Same (`FeatureFeatures`). | Vue Admin feature list search. |

Classification: extend-only — no schema change, no new response shape (one new route, approved addition).

### Localization instances found (F308 / F403 / F404 / F503)
Found by a structural scan of every translation-key literal in `src/**/*.cs` plus the dynamic key families
(`dashboard.auth.*`, `dashboard.statistics.*`, `api.orders.*`, `dashboard.provider.order.*`, `api.sort.*`,
`dashboard.wallet.*`, `validation.*`) against both lang files (`LocalizationCoverageTests`):
- **Handler texts (F503):** not-found, unauthenticated, forbidden, page-not-found — Arabic literals → keys `api.errors.*` (ar = Laravel's text).
- **English lines in Arabic (F403):** 24 `dashboard.messages.*` lines translated.
- **English attribute names in Arabic (F308):** 146 `validation.attributes.*` entries removed from en (listed in
  `tests/Ewan.UnitTests/Localization/q03-removed-english-attribute-names.json`); Laravel then prints the field name.
- **Raw keys (F404):** 40 lines added to en, 47 to ar (the list above; `git diff` of the lang files).
- **English-only literals:** product verification answers (`dashboard.verification.{product_verified, product_rejected,
  update_verified, update_rejected, apply_failed}`, QC F513) and the "pending changes" refusal
  (`dashboard.verification.pending_changes_first`, QC F213) are now keys with Arabic lines.

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (F107, one declaration):** the shared paginator keeps the request's query on **every** paginated list
  (Laravel's `withQueryString()` semantics: `page` replaces its own value in place or is appended, nulls skipped,
  RFC 3986 encoding, nested keys `a[b]`). One record, `PageUrl`, built from the request by `PageUrl.Of(http)` and passed
  to `LaravelPaginator.ResourceCollection`. Reason: a per-endpoint opt-in would leave the next list broken the same way;
  no consumer relies on links without the query, and a request without a query still prints `?page=N` byte-for-byte.
- **Decision 2 (F406):** `min_provider_wallet` is `required|numeric|between:-1000000,1000000`. Negative keeps Laravel's
  meaning (debt a store may run), positive is a required balance, and the bound stops a typo from blocking every store.
  The ordering check (`balance <= min`) is unchanged. FE-35: the Vue Admin warning goes.
- **Decision 3 (F412):** a category is refused when it has a sub-category or is linked to a product (soft-deleted rows do
  not count). Answer 422 `{status: "fail", data: null, messages}` — the shape the country/city/district refusals already
  use (FE-3/4/5) — with the new message `dashboard.messages.category_in_use`. Other links (store categories, features,
  sizes, sliders) keep Laravel's behaviour: they do not orphan anything visible. FE-35: `Deleter.vue` reads `messages` too.
- **Decision 4 (F122, approved route addition):** `POST /api/contributor/fcm_update` (auth:api) validates
  `device_token: required|string|max:255` and `type: required|in:ios,android,huawei` and records the token for the
  signed-in account the way login does (first-or-create, S-026 decision 2); answers `{status: "success", data: null,
  message: ""}` (analysis 10 FN-2). Owner S-027 (client account routes) in `approved-route-additions.md`.
- **Decision 5 (localization):** every instance above is fixed in the lang files or by turning a literal into a key; Arabic
  answers keep Laravel's Arabic text where it existed; English answers get English. English validation attribute names
  are dropped rather than translated, so Laravel's own fallback (field name, underscores as spaces) applies — the same
  text Laravel's English pages print for every field it never named. F213 and F513 (English-only literals in Arabic,
  registered to Q-05) are the same class and are closed here.
- **Decision 6 (F413):** search is `level AND (name OR description)`; the main list searches main categories only, a
  sub-list only its parent's children.
- **Decision 7 (F414):** the feature keyword is a substring match (`%keyword%`), as the category, product and staff
  searches already are.
- **Decision 8 (goldens):** no recorded response is edited. The measured differences (English messages where Laravel
  answered Arabic or raw keys, English validation field names, the positive `min_provider_wallet` now valid) are
  registered in `tests/Ewan.ContractTests/deltas/Q-03.json`; existing deltas whose `.NET` side was a raw key or Arabic
  text were updated to the new text.
- **Decision 9 (traceability):** as Q-01/Q-02, the `branch:Q-03:*` rows are owned by the route stories (S-008 errors and
  language, S-020 settings, S-022 categories, S-024 features, S-027 `fcm_update`, S-039 paginated lists, S-038
  verification messages); Q-03 is marked delivered in `docs/open-points.md`.

## Requirements
- FR-1 page links carry the request query on every paginated list (decision 1).
- FR-2 a positive `min_provider_wallet` saves; values outside ±1,000,000 are refused (decision 2).
- FR-3 a category with sub-categories or products is not deleted (422, decision 3); an unused one is.
- FR-4 `POST contributor/fcm_update` records the device token (decision 4); route-table gate passes.
- FR-5 each language answers in its own words: handler texts, dashboard messages, validation names, missing keys (decision 5).
- FR-6 category search stays in its level (decision 6); feature search matches substrings (decision 7).
- FR-7 integration tests Trait `Q03` per fix (bug case + legitimate case); red-first demo per fix; goldens replay; FE-35.

## Success criteria
- SC-1 F107: following `links.next` of a filtered product list returns page 2 of the same filtered list.
- SC-2 F406: an admin can save a positive minimum store wallet.
- SC-3 F412: deleting a category in use is refused with a message and changes nothing; an unused one is deleted.
- SC-4 F122: the app's token refresh is answered 200 and the token is stored for the signed-in account.
- SC-5 F308/F403/F404/F503: no Arabic text in English answers, no raw keys in either language.
- SC-6 F413/F414: category search returns only its level; feature search finds part of a name.
