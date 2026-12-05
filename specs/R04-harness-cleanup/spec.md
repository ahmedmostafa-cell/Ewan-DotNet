# Feature Specification: Harness and Cleanup (R-04)
**Branch**: `r04-harness-cleanup` · **Created**: 2026-12-05 · **Input**: rev 4 row R-04 ("retire coexistence code
(laravel-compat, shared revocation/limiter formats); goldens compare response contracts only"); rev 4 §2 (one
deployment, no coexistence; DB effects verified by behaviour tests on the new schema); R-03 plan note ("identity still
reads the legacy users table until R-04").

## Context & ground-check (measured on `main` @ 20ad8ae)
| Area | Exists today | Coexistence-only? |
|---|---|---|
| `laravel-compat/` (Laravel blacklist storage patch, trusted-proxy config, export script) | yes | **yes** — retire |
| `src/Ewan.Gateway` (YARP strangler host) + `Gateway/GatewayStartupTests` + fence entries | yes | **yes** — retire |
| Legacy schema: `Persistence/EwanDbContext` (3 367 lines), `Domain/Entities` (80 classes), `Connection/*`, `Session/*` (Laravel `SET NAMES utf8`/`sql_mode`), `IEwanConnectionFactory` | yes | **yes** — retire |
| `IUserDirectory`/`UserDirectory` → `EwanDbContext.Users` (legacy `Domain.Entities.User`); `LaravelAuth` returns it | yes | move to `AppDbContext` |
| `RedisRevocationStore`: Laravel cache prefixes, PHP-serialized `forever`, `sha1` legacy set | yes | shared format — replace with our own keys |
| `RedisRateLimitStore`: Laravel prefixes + cache DB | yes | shared format — our own keys (algorithm kept: 60/min, `md5('api'.$by)`) |
| `ILaravelWrites`/`LaravelWrites` (Dapper, legacy tables, statement parity with Eloquent) | yes, no endpoint uses it | **yes** — retire (rules move to owning Phase P stories) |
| `NotificationWriter`, `LaravelSettings`, `FcmPushNotifier` device query (Dapper on legacy tables) | yes | move to `AppDbContext` |
| Contract parity tests vs. Laravel protocols: revocation, rate limit, write primitives (+ recorder protocols) | yes | **yes** — retire |
| Golden harness: compares status, headers, body, **DB diff, Redis diff**, side effects; replay DB = legacy provisional schema + legacy SQL seeds via Respawn | yes | change: contracts only; replay on the new schema |
| Legacy-schema tests: `Persistence/*` (connection factory, entity query, raw value, drift, session parity, reset), `Spike/*`, `SchemaDatabaseFixture`, `Identity/UserDirectoryTests`, `SideEffectDatabaseTests`, unit `LaravelSession*`, `LaravelConnectionOptions*`, `EntityConstructionTests`, `ModelTests` legacy part | yes | retire / rewrite on the new schema |
| Kept (rev 4 §2 "Kept"): Compat layer (JSON, paginators, dates, input, errors, locale, CORS, throttle filter), JWT format, bcrypt, storage/image pipeline, push/SMS senders, recorder for Laravel goldens (legacy seeds + provisional schema stay as **recorder inputs only**), `tools/compat` probes | — | keep |

**Scope:** hybrid — mostly removal, plus four moves to the new schema and a harness change. No endpoint changes.

## User scenarios
- **US1 (P1) — logins resolve against the new database.** A valid token for a user in the new `users` table
  authenticates; the dashboard gate (R-03) and the guard read the same user. A soft-deleted user is a guest.
- **US2 (P1) — tokens and limits live under Ewan's own Redis keys.** Logout revokes a token under `ewan:jwt:revoked:{jti}`;
  the `throttle:api` limiter counts under `ewan:throttle:{md5}`; nothing reads Laravel's cache prefixes or legacy set.
- **US3 (P1) — the golden harness checks what the apps see.** Replay compares status, contract headers, body and
  outgoing push/SMS payloads; database and Redis diffs are no longer part of a golden. Replay runs on the migrated new
  schema seeded by the R-02 seeder.
- **US4 (P2) — no coexistence code remains.** The gateway, legacy schema mapping, Laravel patch folder, write-parity
  primitives and the shared-format contract tests are gone; a fence test keeps them gone.

## Requirements
- FR-001 `IUserDirectory.FindByIdAsync(ulong)` returns `Ewan.Domain.Model.User` from `AppDbContext` (soft-delete filter
  applies). `LaravelAuth` works on that type; JWT claims unchanged (`sub` = id, `prv` = Laravel's `App\Models\User` hash).
- FR-002 Revocation: key `ewan:jwt:revoked:{jti}`, value `1`, no expiry; `IsRevoked` = key exists. Limiter: keys
  `ewan:throttle:{key}` and `ewan:throttle:{key}:timer`, same Laravel algorithm and numbers. Redis database from
  `Redis:Database` (default 0). `LaravelRedisOptions` is replaced by `RedisKeys`.
- FR-003 Side-effect services on `AppDbContext`: settings by `key` (same special keys and fallbacks), database
  notification row (uuid, type, user, data JSON, unread, UTC timestamps by the interceptor), push device tokens from
  `devices` (users' `android`/`ios` tokens as today).
- FR-004 Golden model and comparer: `StepResult` = status, contract headers, body/text body, side effects. Comparison
  mode per scenario: `exact` (default; current behaviour without db/redis) or `shape` (JSON keys and value kinds; array
  elements compared to the first recorded element; `exactPaths` pins values at listed dotted paths). Recorded golden
  files drop their `db`/`redis` members.
- FR-005 Replay target: MySQL container migrated with `AppDbContext`; scenario seed `minimal` → empty migrated schema,
  `full` → `ResetAndSeedAsync` (Small, seed 42); Laravel's setting overlays (`full+sms-on`, …) fail loudly until the
  Phase P story that needs one adds its new-schema equivalent. The recorder keeps the legacy provisional schema and SQL
  seeds to record Laravel.
- FR-006 Remove: `laravel-compat/`, `src/Ewan.Gateway`, `Persistence/` (legacy), `Domain/Entities/`,
  `IEwanConnectionFactory`, `ILaravelWrites` + `LaravelWrites`, revocation/rate-limit/primitives contract tests and
  their evidence files and recorder protocols, `tools/schema/session-parity-*`, legacy-schema tests listed above.
- FR-007 Fence: an architecture test fails if `Ewan.Domain.Entities`, `EwanDbContext`, `IEwanConnectionFactory`,
  `ILaravelWrites` or the `Ewan.Gateway` project reappear.
- FR-008 Docs: `docs/STORY-LOOP.md`/README/CLAUDE.md drop coexistence instructions; frontend handoff FE-2 records the
  only consumer-visible change (a deleted account's token now gets 401).

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: What does "response contract" compare? → A: status, contract headers, body (exact by default, `shape` opt-in for
  data-dependent goldens) and outgoing push/SMS payloads — push and SMS content reaches users' phones, so it is part of
  the contract. DB/Redis diffs are internal and now covered by behaviour tests on the new schema.
- Q: Port `ILaravelWrites` to the new schema or retire it? → A: retire. Its value was statement parity with Eloquent on
  the legacy tables, which rev 4 dropped; no endpoint calls it. Each rule moves to the Phase P story that owns the
  endpoint: guest cart/favourites merge → identity login/verify (S-026…); phone-code cascade → countries dashboard;
  stock increment/assignment → checkout/order stories; coupon usage → checkout; wallet charge → wallet dashboard.
- Q: A token whose user is soft-deleted? → A: guest (401 on `auth:api`). Laravel's model had no SoftDeletes, so a deleted
  account kept working — a bug. Recorded in FE-2.
- Q: Which seed does replay use? → A: the R-02 seeder (FR-005); legacy SQL seeds stay only as Laravel recording inputs.
- Q: Keep the Microting provider spike tests? → A: no — they validated legacy-session behaviour; the new-schema tests
  (R-01/R-02/R-03) exercise the same provider end to end.

## Success criteria
SC-001 guard authenticates a new-schema user and refuses a soft-deleted one (integration, MySQL). SC-002 revocation and
limiter write only `ewan:*` keys (integration, Redis). SC-003 side-effect services read/write the new schema; push
payload still equals Laravel's recorded FCM calls. SC-004 golden replay of every active golden passes on the new
schema; comparer unit tests cover exact and shape modes. SC-005 fence test green; build 0 warnings; coverage gate green.
SC-006 red demos.

## Out of scope
Porting endpoints (Phase P), deployment (dropped), re-recording goldens.
