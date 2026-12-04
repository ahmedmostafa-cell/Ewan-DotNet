# Verification Record — S-010
Date 2026-12-04 · Branch `010-rate-limiter`.
- Laravel facts recorded: ip() after TrustProxies for 5 settings × 8 requests (rightmost untrusted; invalid entries dropped; `*` = caller only; unset = REMOTE_ADDR); throttle golden: remaining 59→0, 61st = 403 page without limit headers; key `md5('api3')` = `d2bfa8e8b749d2772a21edee7b70a2b3`.
- Alternating-runtime run against Laravel origin/release@9be73a5 with CACHE_DRIVER=redis: **10/10** (Laravel + .NET increments seen by each other, 60th allowed, 61st refused by both, public route with a valid token still allowed = per-IP identity, raw counter/timer values, expiry ≤ decay).
- Gates: 0 warnings · **980/980** · coverage gate PASS (157 classes) · format clean.
- Red demos: RD-1 key without name · RD-2 leftmost XFF · RD-3 stale counter not reset (the first RD-3 mutation broke the build — discarded and replaced so the demo proves a test catches it) · RD-4 per-user on public routes · RD-5 serialized counter — all RED.
