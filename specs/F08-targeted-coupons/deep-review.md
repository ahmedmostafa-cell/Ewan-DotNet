# Deep review: F-08 Targeted coupons (self-review, loop policy)

Scope read: `CouponFeatures.cs`, `CouponAudienceFeatures.cs`, `CouponEndpoints.cs`, lang en/ar, `TargetedCouponTests.cs`,
`deltas/F-08.json`, register, matrix, FE-46.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Checking eligibility only in `check_coupon` would let checkout redeem a targeted coupon (or the reverse). | The rule sits in `CouponRefusal`, the one check both use; red demo R1. |
| 2 | HIGH | Three copies of "who is in a segment" (check, list, notices) would drift. | One `Members` query; the check and list share `VisibleAsync`. |
| 3 | MEDIUM | Re-saving a coupon would re-notify everyone. | Chosen users: `notified_at`; segments: only those added by the save, all of them only when the coupon becomes worth telling again; red demo R4. |
| 4 | MEDIUM | Announcing an inactive or ended coupon invites refused redemptions. | Only active, unexpired coupons are announced; red demo R5. |
| 5 | MEDIUM | A refusal saying "expired" to an outsider leaks details of a coupon not meant for them. | Eligibility is the last check (wins). |
| 6 | LOW | Staff could be targeted. | `exists` limited to non-staff users. |
| 7 | LOW | Large segments notified synchronously. | Same as the existing S-052 broadcast; noted for a queue if segments grow. |

Red demos (`evidence/red/`): R1–R5 all red.
