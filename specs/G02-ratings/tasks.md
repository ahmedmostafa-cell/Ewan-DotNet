# Tasks: G-02

- [x] T001 Ground-check (three routes, notification pattern, consumers, goldens) in spec.md
- [x] T002 Baseline: build warning count; `Category=S048` + unit project on untouched code, failing set by name
- [x] T003 FR-1 `provider/my_rates`: `images`, `user {id, full_name, avatar}`, `order {id}`; `client/my_rates` unchanged
- [x] T004 FR-2 `dashboard/rates` `rate` parsing (scalar/list, whole stars 1–5, all-invalid → empty) and bucket filter
- [x] T005 FR-3 `summary` on the date window (total, average 2 dp, counts "1".."5") before the star filter
- [x] T006 FR-4 `StoreRating` reports `Created`; `NotifyStoreAsync` (database notification + push, decision 5)
- [x] T007 FR-4 translation keys `api.rates.notifications.new.title/body` (ar, en)
- [x] T008 Tests `RatingAdditionsTests` (`Category=G02`) cases 1–5 of plan.md
- [x] T009 Red-first demos R1–R3 under `evidence/red/` (restore + touch + rebuild)
- [x] T010 Gates: build 0 warnings, G02 + S048 + unit project green, format clean, every new type/method used (coverage gate), both branches of every new `??`/ternary tested
- [x] T011 Full contract replay; `deltas/G-02.json` for the additive fields, `summary` and the new side effect
- [x] T012 FR-5 `frontend-handoff/FE-48-ratings.md`
- [x] T013 `docs/open-points.md`: close B3, B4, B5; triage note links G-02
- [x] T014 `verification-record.md`
