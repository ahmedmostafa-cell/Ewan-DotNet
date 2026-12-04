# Verification Record — S-012
Date 2026-12-04 · Branch `012-side-effects`.
- Root cause of the S-003 carry-over: capture logs carried timestamp prefixes and were filtered out. After the fix the Laravel goldens record the OurSMS form body (http_build_query, test token) and both FCM v1 payloads (Android, iOS) for the seed's devices.
- Re-recorded every golden: no previously recorded golden changed (no side effect had been lost). S-052's golden recorded twice is identical after the UUID-row order fix.
- .NET side: push and SMS services in the replay host produce side effects equal to Laravel's recordings (SideEffectParityTests).
- Gates: 0 warnings · **1045/1045** · coverage gate PASS (163 classes) · format clean.
- Red demos RD-1…RD-5 all RED (missing APNs block, no 966 prefix, iOS before Android, missing 'Alamyia' default, UUID rows by key).
