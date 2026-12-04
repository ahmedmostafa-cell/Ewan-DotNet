# Verification Record — S-004

Date 2026-12-04 · Branch `004-seed-snapshot`.

## Seed
- Strict-mode load iterations against a disposable `mysql:8.0`: shipping_price NOT NULL → 0; reserved words `desc`, `option` quoted; NOT NULL-with-default columns (`register_complete_step`, rate averages) given their default values. Final: loads with no error; empty tables = `failed_jobs`, `jobs`, `password_resets` (infrastructure only) → 76/79 populated.
- **Production Laravel accepts it**: golden `S-026/client-login/login-phone-ok` recorded from the `origin/release` image with seed `full` → 200; Laravel's token passed the JWT rule (HS256, tymon claims, `prv`, no `exp`, signature) — first real evidence for D10. Side observations recorded: new `devices` row, `profiles.last_login_at` updated, **`users.locale` set to NULL** (routed to S-026).
- `S-016/list-en-full` recorded with seed `full`. Re-recording the earlier goldens produced only CRLF differences (content identical); goldens are now always written with LF.

## Gates
build 0 warnings · **153/153** (one shared MySQL container per run; full suite ≈ 72 s) · coverage gate PASS 107 classes · format clean.

## Red demos
RD-1 invalid enum in seed → seed test RED · RD-2 Respawn skipped → reset-contract test RED (*first attempt targeted three classes that use disjoint ids → not red; replaced by a direct reset-contract test*) · RD-3 overlay not switching → RED.
