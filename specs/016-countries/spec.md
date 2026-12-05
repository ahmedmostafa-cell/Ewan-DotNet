# Feature Specification: Countries (S-016, Phase P first port)
**Branch**: `p01-countries` · **Created**: 2026-12-05 · **Input**: route manifest rows owned by S-016 (9 routes);
rev 4 §3 Phase P ("API contract golden, behaviour tests on the new schema, permission rules, frontend handoff if anything
visible changes"); R-03 catalog (`countries.*`); R-04 harness (exact / shape goldens).

## Context & ground-check (Laravel origin/release; .NET main @ a291413)
| Route | Laravel | .NET today |
|---|---|---|
| `GET /api/client/countries`, `GET /api/provider/countries` | `Country::latest()->get()` → `{id,name,nationality,phone_code,flag}` + `status/message` | missing |
| `GET /api/dashboard/countries` | keyword over translated name/currency/slug, `latest()->paginate()` (15) → SimpleCountryResource | missing |
| `GET /api/dashboard/countries_without_pagination` | `latest()->get()` → SimpleCountryResource | missing |
| `GET /api/dashboard/countries/{country}` | `findOrFail` → CountryResource (+ `ar`/`en` blocks, `area`) | missing |
| `GET /api/dashboard/country/{country}/cities` | route-model binding → SimpleCityResource list | missing |
| `POST /api/dashboard/countries` | CountryRequest (required), create, image via observer → CountryResource, `success_add` | missing |
| `PUT|PATCH /api/dashboard/countries/{country}` | CountryRequest (nullable), phone-code cascade to users/providers, update, image replace → `success_update` | missing |
| `DELETE /api/dashboard/countries/{country}` | hard delete (model does not apply `SoftDeletes`); MySQL **cascades** to cities, their districts/addresses and addresses, nulls profiles/providers; image removed → `{status,data:null,messages}` | missing |

Exists: new-schema `Country`/`CountryTranslation`/`City` (R-01), seeder countries (R-02), permission keys (R-03), Compat
output/paginator/input/errors/validation **messages**, upload pipeline (S-011), golden harness (R-04), 5 client goldens.
Missing: endpoints, a **Laravel rule evaluator** (only message formatting exists), a data-access port for Application
features, dashboard goldens. **Scope: hybrid.**

## User scenarios
- **US1 (P1)** The client and provider apps list countries exactly as today (same fields, order, flags, language).
- **US2 (P1)** The admin dashboard lists (paged + keyword), shows, and lists cities of countries with today's shapes.
- **US3 (P1)** The admin adds and edits countries with today's validation messages (422 body unchanged) and image
  upload; changing a phone code moves users with the old code to the new one.
- **US4 (P2)** The admin deletes an unused country; a country still referenced (cities, addresses, users, providers) is
  refused with Laravel's existing failure body (422 `something_went_wrong…`) instead of silently deleting its cities and
  customers' addresses through the cascade.
- **US5 (P1)** Every dashboard route requires its `countries.*` permission (R-03 gate).

## Requirements
- FR-001 Ordering `latest()` = `created_at` desc (ties by id desc). Names come from the request locale's translation
  only (`use_fallback=false`); a missing translation is `null` (dashboard) / `""` (apps).
- FR-002 Image URL: stored file → `{root}/storage/images/country/{file}`; none → `{root}/dashboardAssets/images/cover/cover_sm.png`.
- FR-003 Dashboard index: `keyword` matches any locale's name, currency or slug (`LIKE %k%`); Laravel paginator, 15 per
  page, `?page=`.
- FR-004 CountryResource: `area` = list of `{lat,lng}` (closing point included, as Laravel's accessor returns it) or `[]`.
- FR-005 Laravel rule evaluator (Application/Validation): `required`, `nullable`, `string`, `numeric`,
  `digits_between`, `in`, `file`, `array`, `min`, `between`, `unique` (port), wildcard attributes; Laravel's implicit /
  optional semantics (`isValidatable`, `shouldStopValidating`); messages via the existing formatter; failure =
  `LaravelValidationException` (existing 422 renderer).
- FR-006 Store/update: translations for `ar`/`en`; `area` ≥ 4 points stored as a closed polygon; image stored with the
  upload pipeline under `images/country/` (update replaces and deletes the old file).
- FR-007 Phone-code cascade on update: when `phone_code` is given and differs from the stored code, users **and
  providers** whose `phone_code` equals the old code get the new one, in one transaction with the country update
  (Laravel compared a non-existent attribute and always cascaded — same outcome when the code changes). A cascade that
  would break the new schema's live-account uniqueness rolls everything back → 422 `{status:"fail",data:null,message:
  <dashboard/api.update.fail>}` (CountryRequest's own failure body).
- FR-007a Explicit `null` on update (rules are `nullable`): nullable columns (`short_name`, `phone_number_limit`,
  `slug`, `area`) are cleared as Laravel does; non-nullable ones in the new schema (`phone_code`, `continent`, translation
  `name`/`nationality`/`currency`) keep their stored value. `phone_number_limit` accepts any numeric and is stored rounded
  half away from zero (MySQL's integer conversion).
- FR-007b Image sequencing (commit boundary): the new file is stored first; the transaction commits; only then is the
  old file deleted. Any failure before or during commit (validation of the cascade, save, commit, rollback) deletes the
  new file. Destroy deletes the stored image only after the delete commits. A file deletion failing after commit is
  logged and ignored (an orphan file, never a row pointing at a missing file).
- FR-008 Destroy: delete the country and its translations, then its stored image; if the database refuses (FK
  restrict: country in use) → 422 `{status:"fail",data:null,messages:<something_went_wrong…>}` and nothing is removed;
  missing id → existing 404 body. Only the FK-restrict error is mapped; other failures stay 500.
- FR-009 Goldens: the 4 `minimal` client goldens replay exactly; `list-en-full` (full seed) in `shape` mode. New
  dashboard goldens (full seed, fixed superadmin token): reads in `shape` mode with `status`, `message`, `meta.per_page`,
  `meta.current_page` pinned; **validation failures exact** (message text and order); store/update/destroy success
  envelopes pinned. Unauthenticated / unpermitted cases are behaviour tests, not goldens.
- FR-011 Every consumer-visible delta is listed in FE-3 with a regression test: (1) in-use delete refused (422);
  (2) phone-code cascade collision refused (422 `update.fail`); (3) explicit `null` for a non-nullable field keeps the
  stored value (Laravel stored null); (4) fractional `phone_number_limit` rounded.
- FR-010 Seeder data fix: phone codes stored as Laravel does (`966`, `20`), `show_phone_code` `+966`/`+20`;
  nationalities and continents filled.

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: Where do feature handlers get data (Application cannot reference Infrastructure)? → A: Application defines
  `IAppDb` (the DbSets features use + `SaveChangesAsync`); `AppDbContext` implements it; Application references
  `Microsoft.EntityFrameworkCore` (DbSet) — provider configuration and error classification stay in Infrastructure. Feature folders `Application/Features/{Consumer}/{Module}/{UseCase}` (design D6).
- Q: Validation through FluentValidation or a Laravel rule evaluator? → A: rule evaluator — each feature declares the
  FormRequest's rule strings verbatim, so messages and order match Laravel without translation; FluentValidation stays
  unused.
- Q: Delete semantics? → A: hard delete as Laravel, but the new schema restricts instead of cascading, so deleting an
  in-use country is refused (US4) instead of wiping its cities and customers' addresses — a bug fix, FE-3.
- Q: `unique` rule (`Rule::unique('countries')->ignore($country)`)? → A: an explicit `UniqueCheck` per feature (the
  ignore id comes from the route), not a verbatim string; the evaluator is also checked against Laravel through the
  recorded validation-failure goldens.
- Q: Application cannot see `PhpMap`. → A: `IValidationData` (Application) with an API adapter over
  `LaravelInput.All` (files merged), preserving presence, scalar types, key order, arrays and upload validity; handlers
  receive only the validated fields they use (`safe()->except('image')`).
- Q: How does replay authenticate dashboard goldens before dashboard login is ported? → A: a fixed token for user 1
  (superadmin in both seeds) minted with the recording secret; it never expires (Ewan tokens have no `exp`).
- Q: Legacy `minimal` seed = two countries; the new-schema `minimal` was empty. → A: replay `minimal` inserts the same
  two countries (ids, codes, translations, times) so client goldens stay exact.

## Success criteria
SC-001 5 client goldens + all new dashboard goldens replay. SC-002 rule evaluator unit tests per rule incl. implicit /
nullable / wildcard semantics. SC-003 behaviour tests on MySQL: keyword, paging, create/update/delete effects, cascade,
in-use refusal, image replace. SC-004 permission refusal on every dashboard route for a non-permitted staff. SC-005
route-table gate lists S-016 as delivered. SC-006 red demos; coverage gate; build 0 warnings.

## Out of scope
Cities CRUD (S-017), dashboard login (identity stories).
