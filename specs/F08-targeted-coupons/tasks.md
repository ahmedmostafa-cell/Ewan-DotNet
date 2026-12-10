# Tasks: F-08 — Targeted coupons

- [x] T001 Ground check: schema (audience, coupon_users, coupon_segments) exists; one validity check; no Laravel code.
- [x] T002 `CouponAudienceFeatures.cs`: audiences and segment keys, one membership rule (`Members`), `VisibleAsync`, `TargetAsync` (store + whom to tell), `FindCouponAudience`.
- [x] T003 `CouponRefusal` → `api.coupons.not_eligible` (last check); `ClientCoupons` filtered for the caller.
- [x] T004 Dashboard save: `audience`, `user_ids`, `segments` validation; single-coupon output adds the audience; notices (database + push per language).
- [x] T005 Lang en/ar: `not_eligible`, `targeted_title`, `targeted_body`.
- [x] T006 `TargetedCouponTests` (F08, 2 tests); S-042 tests unchanged.
- [x] T007 Replay deltas `deltas/F-08.json` (87: 29 single-coupon steps × 3 fields).
- [x] T008 Red demos R1–R5.
- [x] T009 Register (DEC-F08, FE-46), matrix, FE-46.
- [x] T010 Pre-push: unit, format, affected suites, full contract replay.
