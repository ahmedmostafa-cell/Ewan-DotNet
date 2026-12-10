# Feature Specification: Z-01 — Closing story

**Story:** Z-01 · **Branch:** `z01-closing` · **Input:** `docs/open-points.md` closure rule (every row closed or
wont-fix before Z-01 merges), owner delegation 2026-12-09.

## Ground check (exists vs missing)

92 rows were open, all assigned to Z-01: 72 QC findings (front-end side), 18 front-end handoffs (FE-1 … FE-46), BA-07
(second remote), S055-D2 (deferred browser E2E), Q04-N1 (Tap keys in the app). Each front-end row was checked by reading
the current front-end code (Admin `feature/ui-unified-shell` 55cb22a, Provider `feature/ui-unified-shell` cb2093a,
Flutter `release` 15ae214): 5 fixed, ~8 partly, the rest not started. The check found one backend gap (F422) and one
finding that is Laravel parity (F216).

## Clarifications (self-answered under the owner's delegation, 2026-12-10)
- **Decision 1 (front-end rows):** the front-end team cannot confirm within the programme, so a row fixed in the current
  code closes as `closed` with the code location; every other front-end row closes `wont-fix` — "front-end only,
  handoff FE-47 delivered" — with its current state. `FE-47-consolidated.md` is the single front-end to-do list
  (state, location, change), grouped where changes must ship together (permissions, new screens, product forms).
- **Decision 2 (F422, backend):** `GET dashboard/cities` items add `country_id` (additive) and accept `?country_id=`
  (empty = no filter; unreadable = nothing). The country name comes from the countries list the form already loads.
- **Decision 3 (F216):** Laravel parity — provider-owned products are one price and quantity; variants come from
  catalogue products through listings. FE-47 asks to remove the dead colour/size section.
- **Decision 4 (Q04-N1):** cannot be closed by the backend: FE-47 puts it first (remove the keys from the app) and the
  owner rotates both Tap keys (runbook "Tap payment verification" step 2). Recorded as `wont-fix` with those two actions,
  and reported to the owner.
- **Decision 5 (BA-07):** the organisation repository is the owner's to create; `docs/STORY-LOOP.md` §7 holds the step.
- **Decision 6 (S055-D2):** the browser E2E run moves to the E2E phase after Z-01 on a local stack
  (`docs/qc/e2e-plan.md`).

## Success criteria
- No open row; the fence (`OpenPointsRegisterTests`, Trait OPEN) passes with Z-01 delivered.
- `CityEndpointTests.Dashboard_list_names_each_citys_country_and_filters_by_country` (Z01); S-017 city tests unchanged;
  replay deltas for the additive `country_id`.
