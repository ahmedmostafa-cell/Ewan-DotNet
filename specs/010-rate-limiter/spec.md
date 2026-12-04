# Feature Specification: Shared Rate Limiter (S-010)
**Branch**: `010-rate-limiter` · **Created**: 2026-12-04 · **Input**: design §6.1 row 10, D26, §5.4, §8; analysis 10 §7 rule 5.

## Context & ground-check
Measured in Ewan-Laravel: `throttle:api` in the `api` group (`RouteServiceProvider::configureRateLimiting`: 60/min by `optional($request->user())->id ?: $request->ip()`); framework middleware priority runs Authenticate before ThrottleRequests (so `auth:api` routes count per user, others per IP even with a token); `Illuminate\Cache\RateLimiter` + RedisStore semantics; `TrustProxies` with no proxies and no `config/trustedproxy.php` (ip() = REMOTE_ADDR today). **Scope**: greenfield + allowed Laravel patch (§8).

## Requirements
- FR-001 Key `md5('api' . $by)`; `tooManyAttempts` (≥60 with live `:timer`, stale counter reset) then `hit` (timer add, counter add, INCRBY, expiry repair) on the shared Redis cache keys.
- FR-002 Identity at throttle time: `auth:api` routes → user id after authentication (401 never counts); other routes → client IP.
- FR-003 Client IP as Symfony/fideloper (trusted setting null / `*` / list; drop trusted and invalid entries; rightmost remaining).
- FR-004 Over the limit → 403 page body (Laravel 429 via Ewan's handler), no limit headers; otherwise `X-RateLimit-Limit/Remaining` on the route's response, error responses included.
- FR-005 Laravel patch: env-driven `config/trustedproxy.php` (unset = unchanged behaviour).

## Success criteria
SC-001 alternating-runtime run against Laravel: shared counter, 61st refused by both, public route per IP (10/10). SC-002 client-IP parity on 40 recorded cases. SC-003 every rule red-demonstrated.
