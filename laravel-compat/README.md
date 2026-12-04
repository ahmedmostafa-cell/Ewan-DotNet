# Laravel compatibility patches

Design §8 allows a short list of Laravel changes for coexistence with .NET — no consumer-visible change. Each patch
lives here and is applied to Ewan-Laravel as a reviewed change. Nothing else in Laravel is modified.

## D11 — shared JWT blacklist (S-009)

Files:

| File | Goes to (Ewan-Laravel) | Purpose |
|---|---|---|
| `app/Support/EwanJwtBlacklistStorage.php` | `app/Support/EwanJwtBlacklistStorage.php` | tymon storage writing/reading the Redis revocation keys .NET shares (§5.4) |
| `scripts/export-jwt-blacklist.php` | run inside the running container (not committed to Laravel) | copies file-cache revocations into the legacy set |

Configuration changes in Ewan-Laravel:

1. `config/jwt.php`: `'storage' => App\Support\EwanJwtBlacklistStorage::class,` (was `Tymon\JWTAuth\Providers\Storage\Illuminate::class`).
2. Environment: `CACHE_DRIVER=redis` (Redis connection settings `REDIS_HOST`/`REDIS_PASSWORD`/`REDIS_PORT`; `REDIS_PREFIX`,
   `CACHE_PREFIX`, `REDIS_CACHE_DB` must equal the .NET `Laravel:RedisPrefix`, `Laravel:CachePrefix`, `Laravel:CacheDatabase`).

Protocol (owner-run, production — design D11):

1. On the **running** production container (Railway shell): `php export-jwt-blacklist.php /var/www/html` — once early,
   and again immediately before step 2, in a low-traffic window.
2. Deploy Laravel with the patch and `CACHE_DRIVER=redis`.
3. .NET reads and writes the same keys.

Revocations made between the last export and the new container serving are the only exposure — strictly smaller than
today, where every deploy discards all revocations (the file cache is outside the Railway volume).

Evidence: `tools/Ewan.GoldenRecorder -- --identity-protocol` runs the real container replacement (old container →
export → patched container) against Laravel `origin/release` and .NET, and writes
`tests/Ewan.ContractTests/Identity/revocation-protocol.evidence.json`.

## D26 — shared rate limiter and trusted proxies (S-010)

| File | Goes to (Ewan-Laravel) | Purpose |
|---|---|---|
| `config/trustedproxy.php` | `config/trustedproxy.php` (new) | `TRUSTED_PROXIES` env controls which hops Laravel trusts (unset = today's behaviour) |

Environment: `CACHE_DRIVER=redis` (shared with D11) makes `throttle:api` count in the Redis keys .NET increments
(`{REDIS_PREFIX}{CACHE_PREFIX}:{md5('api'.$by)}` + `:timer`); `TRUSTED_PROXIES` must equal .NET `Laravel:TrustedProxies`.

Evidence: `tools/Ewan.GoldenRecorder -- --rate-limit-protocol` alternates requests between Laravel and .NET on one
counter and writes `tests/Ewan.ContractTests/RateLimiting/rate-limit-protocol.evidence.json`.
