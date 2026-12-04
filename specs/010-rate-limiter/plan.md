# Plan: S-010
## Clarifications (loop-answered)
- Q: ASP.NET ForwardedHeaders or a port of Symfony? → A: port (`LaravelClientIp`) — Symfony drops every trusted and invalid hop and `*` means "trust the caller only"; recorded on 40 cases.
- Q: How do route stories apply throttle? → A: map API routes on `app.MapLaravelApi()` (the `api` group = throttle filter); `RequireLaravelAuth()` marks auth routes so the throttle filter authenticates first.
- Q: Headers on error responses? → A: added in `OnStarting`, which runs after the exception middleware rewrote the response — as Laravel adds them to rendered errors.
## Accepted / deferred
- `TRUSTED_PROXIES` / `Laravel:TrustedProxies` production value is chosen at the combined-image deployment (S-013) with Railway facts (S-015). **It must be set there**: behind the gateway REMOTE_ADDR is the gateway, so leaving it unset would put all anonymous traffic in one bucket (design S-013 row updated).
- Shadow requests must not touch counters — S-013 (design §8).
- The 61-request golden lives under S-016 (route not yet ported) and replays when S-016 is delivered.
## Structure
Application/RateLimiting `{LaravelClientIp, LaravelRateLimiter (+IRateLimitStore)}`; Infrastructure/RateLimiting `RedisRateLimitStore`; API/Compat/Throttle `LaravelThrottleFilter (+MapLaravelApi)`; `LaravelAuthMetadata`; `laravel-compat/config/trustedproxy.php`; probe `tools/compat/proxy-parity-probe.php`; recorder `--rate-limit-protocol`.
