# Deep Review: S-042 — coupons

**Verdict:** PASS (pending the full gate, T006)

## Evidence
- Golden `S-042/coupons/coupons` recorded from Laravel and replayed on .NET: 1/1 — it caught that a store without `is_active` prints `false` (fixed, decision 5).
- `CouponEndpointTests` (S042): 2/2; no coverage gaps in `CouponFeatures.cs` / `CouponEndpoints.cs`; `date` / `after` unit test passes.
- Red demos R1–R5 fail as intended (`evidence/red/`); sources restored and rebuilt.
- Migration SQL read: two `ALTER TABLE coupons MODIFY COLUMN … int NULL`; no data change.

## Findings
| ID | Severity | Finding | Status |
|---|---|---|---|
| F1 | MEDIUM | Coupons without dates (seeded) would crash the refusal check and print nonsense. | Out-of-window refusal and null dates; tested (decision 10). |
| F2 | LOW | `Utc` kept a null branch validation makes unreachable. | Removed; reasoning commented. |
| F3 | LOW | Deactivating by update (`is_active: 0`) was untested. | Test added. |
