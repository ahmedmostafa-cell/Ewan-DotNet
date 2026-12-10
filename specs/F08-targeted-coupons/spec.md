# Feature Specification: F-08 — Targeted coupons

**Story:** F-08 · **Branch:** `f08-targeted-coupons` · **Scope:** extend-only, no migration
· **Input:** rev 4 §3 (F-08, confirmed wanted 2026-12-04, REV4-2), the client requirements "Story 3 — Targeted Coupons"
(`D:\Ewan-Laravel\...\2026-06-28-ewan-client-requirements-design.md`) and the signed-off consent text (Feature 3:
everyone / chosen users / a segment; segments new customers, customers, providers; only eligible customers see and redeem;
targeted customers are notified), R-01 §7.10, owner delegation 2026-12-09.

## Ground check (exists vs missing)

| Item | Exists | Missing |
|---|---|---|
| Schema | `coupons.audience` (everyone/users/segments, default everyone), `coupon_users(coupon_id, user_id, notified_at)`, `coupon_segments(coupon_id, segment)` (R-01, InitialSchema); delete already clears both | — (no migration) |
| Validity check | `CouponRefusal` — the one check used by `check_coupon` (cart) and checkout | audience rule |
| Client list | `ClientCoupons` (today's usable coupons) | filter by audience |
| Dashboard CRUD | `SaveCoupon`, `FindCoupon`, resources | audience input and output |
| Notices | `INotificationWriter`, `IPushNotifier` (per-language pushes as F-05) | coupon notice |
| Laravel | nothing (S-CPN never built) | — |

Classification: extend-only.

## Clarifications (self-answered under the owner's delegation, 2026-12-10)
- **Decision 1 (one mode per coupon):** `audience` = `everyone` (default; every existing coupon and request unchanged) |
  `users` (`user_ids[]`, non-staff accounts) | `segments` (`segments[]`). Switching mode clears the other mode's rows.
- **Decision 2 (segments, evaluated live):** `new_customers` = client accounts without a delivered or finished order;
  `clients` = client accounts; `providers` = provider accounts. One membership definition (`Members`) serves the check,
  the list and the notices.
- **Decision 3 (redeeming):** inside `CouponRefusal`, so cart and checkout cannot diverge. Outside the audience (or a guest
  for a targeted coupon) → 422 `api.coupons.not_eligible` "This coupon is not available to you" / "هذا الكوبون غير متاح لك".
  It is the last check, so it wins over the other messages and does not tell an outsider anything else about the coupon.
- **Decision 4 (dashboard input):** `POST/PUT dashboard/coupon` take `audience` (nullable, `in:everyone,users,segments`),
  `user_ids` (`required_if:audience,users`, each an existing non-staff user), `segments` (`required_if:audience,segments`,
  each `in:new_customers,clients,providers`, distinct). Without `audience` an update keeps the targets. Duplicate ids are
  stored once.
- **Decision 5 (notices):** when a save leaves the coupon active and not ended, the dashboard tells: chosen users not yet
  told (`coupon_users.notified_at`), members of segments added by this save, or — when the coupon has just become active
  or valid again (or is new) — every member of its segments. Database notification `CouponTargetNotification`
  (`notify_type: coupon`, `notify_id`, title/body ar+en) and a push per language. Everyone's coupons are not announced.
  Sent in the request, as the dashboard broadcast (S-052) does for the same segments.
- **Decision 6 (output, additive):** the dashboard single coupon (show, store, update) adds `audience`, `user_ids`,
  `segments` after its fields (replay deltas `deltas/F-08.json`). The client list and `check_coupon` shapes are unchanged.
- **Decision 7 (docs):** FE-46 (admin form: audience picker, user search, segment checkboxes; app: coupon notice type).
  No new routes or permission keys.

## Success criteria
- `TargetedCouponTests` (F08): validation; users — told once, later additions told, list/check for chosen vs others vs
  guests, ended coupon announces nothing, back to everyone clears the list; segments — told per added segment, paused
  then reactivated tells all, new customer vs returning client vs provider, notice text both languages.
- S-042 coupon tests unchanged.
- Red demos: eligibility skipped in the check, list not filtered, new-customer rule ignoring completed orders, notices
  repeated, ended coupon announced.
