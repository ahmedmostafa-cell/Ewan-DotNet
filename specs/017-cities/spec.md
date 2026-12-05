# Feature Specification: Cities (S-017)
**Branch**: `p02-cities` · **Created**: 2026-12-05 · **Input**: route manifest S-017 (10 routes); S-016 patterns
(rule evaluator, `IAppDb`, resources, goldens, FE handoff per visible delta).

## Context & ground-check (Laravel origin/release; .NET after S-016)
| Route | Laravel |
|---|---|
| `GET /api/client/country/{country_id}/cities`, `GET /api/provider/country/{country_id}/cities` | `City::where('country_id',$id)->latest()->get()` → `{id, name}` (`(string)` name) |
| `GET /api/client/all_cities` | `City::latest()->get()` → `{id, name}` |
| `GET /api/dashboard/cities` | keyword over translated `name` / `slug`; `latest()->paginate(10)` → SimpleCityResource |
| `GET /api/dashboard/cities_without_pagination` | `latest()->get()` → SimpleCityResource |
| `GET /api/dashboard/cities/{city}` | `findOrFail` → CityResource (`area`, nested SimpleCountryResource `country`, `is_shapping`, `shipping_price`, `ar`/`en` `{name,slug}`) |
| `GET /api/dashboard/city/{city}/districts` | route-model binding → SimpleDistrictResource (nested SimpleCityResource `city`) |
| `POST /api/dashboard/cities` | CityRequest (required) → `create(validated())` → `CityResource(fresh())`, `success_add` |
| `PUT|PATCH /api/dashboard/cities/{city}` | CityRequest (nullable) → `update(validated())`, `success_update` |
| `DELETE /api/dashboard/cities/{city}` | hard delete; MySQL **cascades** addresses and districts, nulls profiles/providers → `{status,data:null,messages}` |

Laravel facts that shape the contract: City and District translate **only `name`**, so SimpleCity/SimpleDistrict `slug`
is always `null` (no column); CityResource reads `translate($locale)->slug` (the translation row has a slug). Area setter
ignores empty/null (`if ($value_arr)`). `shipping_price` rules: `numeric` + `required` when `setting('shipping_on') ==
'city'` and `is_shipping` is PHP-truthy. `postal_code`: `nullable|numeric|min:4` (a number ≥ 4).
Exists in .NET: S-016 SimpleCity/SimpleCountry resources, evaluator, ports, `ISettings`. New schema `District` lacks
`short_name`/`postal_code` (R-01 gap → S-018, which writes districts; S-017 prints `null`). **Scope: extend-only.**

## User scenarios
- **US1 (P1)** Apps list cities per country and all cities as today.
- **US2 (P1)** Dashboard lists (paged by 10, keyword), shows, and lists districts of cities with today's shapes.
- **US3 (P1)** Dashboard adds/edits cities with today's validation (incl. `exists`, conditional `shipping_price`).
- **US4 (P2)** Deleting an in-use city (addresses, districts, users, providers, provider areas) is refused with the
  existing 422 failure body instead of cascading (FE-4).
- **US5 (P1)** Dashboard routes require `cities.*` (R-03).

## Requirements
- FR-001 Ordering and locale as S-016 FR-001; `paginate(10)`.
- FR-002 Evaluator gains `exists` (callback, presence rule like `unique`) and accepts the conditional `required`.
- FR-003 Store/update apply validated keys only: `country_id`, `short_name`, `is_shipping`, `shipping_price`,
  `postal_code`, `area` (non-empty → closed polygon; empty/null ignored), translations `name`/`slug` per locale;
  explicit `null` for non-nullable columns keeps the stored value (as S-016 FR-007a; `country_id`, `is_shipping`,
  `shipping_price`, `name`).
- FR-004 Destroy: FK restrict → 422 `{status:"fail",data:null,messages:<something_went_wrong…>}`; missing → 404.
- FR-005 Goldens recorded from Laravel (full seed, fixed superadmin token): reads + update in `shape` mode with
  `status`, `message`, `meta.per_page` and the always-null `data[*].slug` pinned; validation exact.

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: `shipping_on` other than `city`? → A: `shipping_price` is then only `numeric` (Laravel's closure returns false).
- Q: District `short_name`/`postal_code` missing in the new schema? → A: S-017 prints `null`; S-018 (districts CRUD)
  adds the columns with a migration — recorded in S-018's input.
- Q: In-use delete? → A: refused (US4), same reasoning as S-016 (Laravel's cascade deletes customers' addresses).

## Success criteria
SC-001 goldens replay; SC-002 evaluator `exists` + conditional required unit tests; SC-003 behaviour tests on MySQL;
SC-004 permission refusals; SC-005 red demos; coverage gate; 0 warnings.
