# Analysis: F-08

| Check | Result |
|---|---|
| Ground check | schema present since R-01 (no migration); one coupon check shared by cart and checkout; no Laravel code |
| Spec ↔ tasks | each decision has a task and a test; red demos on the check, the list, the new-customer rule, notice de-duplication and the "worth telling" rule |
| One declaration | segment membership: `Members` (check, list, notices); coupon visibility: `VisibleAsync` (check and list) |
| Compatibility | `everyone` is the default: existing coupons, `check_coupon`, checkout and the client list behave as before (S-042 tests and 116 replays pass); dashboard output additive (87 registered deltas) |
| Security | targets validated as existing non-staff users; an outsider learns only "not available" |
| Load | segment notices are written in the request, like the S-052 broadcast to the same groups |
| Migration | none |

No CRITICAL/HIGH findings open.
