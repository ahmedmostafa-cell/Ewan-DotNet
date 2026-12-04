# Plan: S-009
## Clarifications (loop-answered)
- Q: How is cross-runtime acceptance proven in CI without Laravel? → A: byte parity — identical token bytes and bcrypt output for fixed inputs (recorded by a probe with the golden-recording secret); the live two-way run (container replacement) is a recorder mode whose evidence is committed and asserted.
- Q: Where do the primitives live? → A: pure algorithms in `Ewan.Application/Identity` (100% gate); Redis store + user lookup in Infrastructure; the request guard (`LaravelAuth`) + `auth:api` filter in API Compat.
- Q: User-type guards? → A: none live in Laravel (06 §1.4); adding them would change behaviour — not ported. Server-side type checks, if ever wanted, are an owner decision (escalation), not parity work.
- Q: Prefix/secret configuration? → A: `Laravel:JwtSecret`, `Laravel:RedisPrefix`, `Laravel:CachePrefix`, `Laravel:CacheDatabase` (env, never committed); defaults mirror Laravel's only for the database index.
## Accepted / deferred
- Non-numeric `sub` (MySQL string→int cast) is not reproduced — only a holder of the secret could mint one.
- Production values of the prefixes/secret are confirmed in S-015 (qualification) and checked at startup in S-013 (design rows updated).
## Structure
Application/Identity `{LaravelJwt, LaravelTokenParser, LaravelPasswordHasher, IRevocationStore (+LaravelIdentityOptions), IUserDirectory}`; Infrastructure/Identity `{RedisRevocationStore (+LaravelRedisOptions), UserDirectory}`; API/Compat/Auth `LaravelAuth (+LaravelAuthFilter, RequireLaravelAuth)`; `laravel-compat/` patch; probe `tools/compat/identity-parity-probe.php`; recorder `--identity-protocol`.
