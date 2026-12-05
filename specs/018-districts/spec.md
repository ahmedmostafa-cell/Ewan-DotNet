# Feature Specification: Districts (S-018)
**Branch**: `p03-districts` · **Created**: 2026-12-05 · **Input**: route manifest S-018 (7 routes); S-016/S-017
patterns; S-017 clarification 2 (district `short_name`/`postal_code` missing in the new schema).

## Context & ground-check (Laravel origin/release; .NET after S-017)
| Route | Laravel |
|---|---|
| `GET /api/provider/city/{city_id}/districts` | `District::where('city_id',$id)->latest()->get()` → `{id, name}` |
| `GET /api/dashboard/districts` | keyword over translated `name`/`slug`, optional `city_id` filter, `latest()->paginate(10)` → SimpleDistrictResource |
| `GET /api/dashboard/districts_without_pagination` | `latest()->get()` → SimpleDistrictResource |
| `GET /api/dashboard/districts/{district}` | `findOrFail` → DistrictResource (`area`, nested SimpleCityResource `city`, `short_name`, `postal_code`, `ar`/`en` `{name, slug}`) |
| `POST /api/dashboard/districts` | DistrictRequest → `create(validated())` → `DistrictResource(fresh())`, `success_add` |
| `PUT|PATCH /api/dashboard/districts/{district}` | DistrictRequest → `update(validated())`, `success_update` |
| `DELETE /api/dashboard/districts/{district}` | hard delete (MySQL cascades/nulls referencing rows) → `{status,data:null,messages}` |

Laravel facts: District translates only `name` (SimpleDistrict `slug` always null; DistrictResource reads the
translation's `slug`). **Bug:** DistrictRequest computes `$status` from `isset($this->districts)` while the route
parameter is `{district}`, so updates also require `city_id` and both names.
.NET: the S-017 SimpleDistrict resource exists (prints `null` short_name/postal_code); the new schema lacks
`districts.short_name`, `districts.postal_code` and `district_translations.slug`. **Scope: hybrid** (schema addition).

## User scenarios
- **US1 (P1)** The provider app lists a city's districts as today.
- **US2 (P1)** The dashboard lists (paged by 10, keyword, `city_id` filter), shows and lists all districts.
- **US3 (P1)** The dashboard adds and edits districts with today's validation and fields; editing no longer has to
  resend every required field (bug fix, FE-5).
- **US4 (P2)** Deleting an in-use district is refused with the existing 422 body (FE-5).
- **US5 (P1)** Dashboard routes require `districts.*`.

## Requirements
- FR-001 Migration `DistrictFields`: `districts.short_name` (nullable), `districts.postal_code` (nullable),
  `district_translations.slug` (nullable). Additive; no data loss. Seeder fills short names and slugs.
- FR-002 Ordering/locale as S-016; `paginate(10)`; `city_id` filter applied when PHP-truthy.
- FR-003 Rules: `city_id` (`exists:cities,id`), `short_name`, `postal_code` (`nullable|numeric|min:4`), `area`, per
  locale `name` (`between:2,45`) and `slug`; `$status` = required on store, **nullable on update** (fix).
- FR-004 Store/update apply validated keys (S-017 FR-003 semantics: explicit null keeps `city_id`/`name`; null area ignored).
- FR-005 Destroy: FK restrict → 422 failure body; missing → 404.
- FR-006 Goldens from Laravel; update-validation difference registered as a delta (`deltas/S-018.json`) citing FE-5.

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: Keep Laravel's "update requires everything" bug? → A: fix — it only relaxes validation, so no client request that
  worked before fails now; registered as a delta and documented in FE-5.
- Q: Column sizes? → A: same mapping as the city columns (R-01 conventions).

## Success criteria
SC-001 goldens (+ registered delta) replay; SC-002 migration applies and matches the model; SC-003 behaviour tests;
SC-004 permission refusals; SC-005 red demos, coverage gate, 0 warnings.
