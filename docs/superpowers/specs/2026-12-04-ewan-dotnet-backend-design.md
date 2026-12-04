# EWAN — .NET Backend Rewrite

## Master Design (Laravel 8 → .NET 10, zero consumer change)

| | |
|---|---|
| Date | 2026-12-04 (rev 3 — Codex rounds 1–2 applied) |
| Status | **Approved 2026-12-04** — owner-approved; Codex signed off in round 3 (§12) |
| Scope | Backend only. Flutter client app, Vue Admin, Vue Provider are fixed consumers, never modified. |
| Ground truth | `docs/dotnet-migration/00-system-and-business-analysis.md` + `docs/dotnet-migration/analysis/01..11` (every line of the four repos read; coverage audit in `11`) |
| Approval path | (1) technical choices settled jointly with the owner → (2) owner approves this doc → (3) adversarial review by Codex via the `codex-delegate` skill, looped until Codex signs off; Claude may reject Codex findings that are not rational, with written reasons (§12) → (4) status set to **Approved**, then the loop starts |
| Method | Same pipeline as Senux: this doc → `story-loop` (speckit-run → implement → deep-review → speckit-fix → merge) → `qc-test-plan` + `qc-playwright-runner` |

---

> **Revision 4 (2026-12-04): direction change — see `2026-12-04-ewan-rev4-direction-change.md`. Ewan is not in production; coexistence, schema freeze and bug reproduction are superseded there.**

## 1. Intent and why

The manager asked to move Ewan's backend from Laravel 8 / PHP to the latest .NET, using current best practice. Ewan is live: a Flutter client app already installed on phones (cannot be force-updated), a Vue admin portal and a Vue provider portal. Their behaviour is the **contract**. The rewrite succeeds only if every consumer keeps working with **no change at all**: same hosts, URLs, verbs, request encodings, response JSON (keys, types, nesting, nulls), status codes, error bodies, tokens, passwords, image URLs.

The value of the rewrite is a maintainable, tested, secure backend the team can extend in .NET — starting with the three already-specified features (targeted coupons, courier delivery, accountant/invoicing), which will be built on .NET **after** the port.

## 2. Goals, non-goals, anti-goals

**Goals**
- G1. Port all 350 Laravel API routes (257 live + 1 old-Flutter + 5 dead-code + 87 unused) plus the approved additions (§3 D23) to .NET with byte-compatible behaviour, proven by golden-contract tests.
- G2. Switch traffic gradually, switch unit by switch unit (§6.2), each reversible in one config change.
- G3. Clean Architecture code base in the Senux style, with unit + integration tests covering 100% of application/domain/compat logic and a traceability matrix proving every legacy branch has a scenario (§7).
- G4. Close security holes and crashes that no working consumer depends on (policy in §4).
- G5. Retire Laravel at the end.

**Non-goals**
- Any change to Flutter, Vue Admin or Vue Provider — code, config, builds, `.env`, store releases. Frontend bugs, frontend-embedded secrets, and the ~360 Vue calls to routes that never existed are **not our business**; they are documented only as context.
- Any change to the database schema during the port (D3).
- New features **during the port**. S-CPN, S-COUR, S-ACCT follow the port as backlog Phase 6 (S-057…S-066), gated on approval. Social login (`routes/api/client.php:35`, commented out) is **not** ported.
- Building the Vue template screens whose routes never existed in Laravel (they 404 today and keep 404-ing).

**Anti-goals** (failure even if "it works")
- A single installed Flutter build breaking, or users being logged out (or locked out of their password) at any switch or rollback.
- A "cleanup" that changes a key name, a 0/1 into true/false, a status code, or a message key that a consumer reads.
- A big-bang cutover with no per-unit rollback.
- Tests that pass against .NET without having been proven against Laravel's real output.
- Shadow traffic or tests writing to production.

## 3. Decisions taken

These bind every story; the loop does not reopen them.

| # | Item | Decision | Why |
|---|---|---|---|
| D1 | Cutover strategy | **Gradual switch-over (strangler, owner choice A)**: a YARP gateway owns the public hosts; each **switch unit** (§6.2 — a set of route groups whose writers must move together) moves from Laravel to .NET when its gates pass; rollback = flip the unit back. Implementation stories and switch units are separate things. | Small reversible releases. |
| D2 | Database | **Stay on the existing MySQL database, shared by Laravel and .NET during the transition.** | No data migration; one truth. |
| D3 | Schema | **No schema changes at all during the port.** No new tables, columns, indexes, FKs, type or charset changes. EF Core maps the schema as it is (database-first); **EF migrations are never run** against Ewan's DB. Missing FKs/uniques become application-level checks where behaviour requires them; float money, `utf8`, `strict=false` stay and .NET reproduces Laravel's observable output. | Owner decision. Later features may *add* tables/columns; existing ones stay untouched. |
| D4 | Schema of record | **Provisional vs. production-qualified.** Development may start on the migrations + `db-scripts` reconstruction (`05`) and MySQL 8.0 (Laravel `docker-compose.yml`). **No unit may switch in production** until S-015 has reconciled a production schema-only export (`SHOW CREATE TABLE`, no data), confirmed the production MySQL version and server settings, and re-run the provider spike, mapping drift test, D28 session cases and every merged story's contract and integration tests against them. | Migrations differ from production (05 §6); Codex R2-3. |
| D5 | Runtime | **.NET 10 (LTS)**, ASP.NET Core, C# latest. | Support to Nov 2028. |
| D6 | Architecture | **Hybrid (owner choice C)**: `Ewan.Domain / Ewan.Application / Ewan.Infrastructure / Ewan.API` with compiler-enforced references, **one feature folder per Laravel route** in Application: `Features/{Consumer}/{Module}/{UseCase}/` (Command/Query, Validator, Handler, Response). API holds one thin endpoint per route plus the **Compat** layer (D8). One route ↔ one folder ↔ one golden file. Central package management, nullable + warnings-as-errors. Envelope, errors, auth and localization follow the Laravel contract (D8–D12), not Senux's `ApiResponse<T>`. | Proven pattern; contract wins over house style. |
| D7 | EF provider | MySQL provider chosen by an S-001 spike among: `Microting.EntityFrameworkCore.MySql` (the maintained continuation for EF Core 10+, per Pomelo's README), `MySql.EntityFrameworkCore` (Oracle). The S-001 spike proves EF Core 10 compatibility and the D28 session contract on the provisional MySQL 8.0; S-015 repeats it on the production version (D4). | Pomelo proper supports EF Core ≤ 9 (Codex R1-16). |
| D8 | Contract layer | One shared **Compat** layer implements all 37 rules of `analysis/10 §7`: `_method` override, multipart/urlencoded/JSON binding on every action, PHP bracket-key binding with last-wins, unknown-field ignoring, TrimStrings (except passwords) + empty→null, Laravel number/bool/null serialization, object-vs-`[]`, envelopes, `message`/`messages` per endpoint, Laravel paginator shapes, error mapping, rate-limit headers (D26), CORS `*`, request body ≤ 25 MB / file ≤ 20 MB (nginx/PHP limits on `origin/release`), `/health` → 200 `ok`. Endpoints never hand-roll these. Compat is covered by the 100% gate (D17). | One place to get right. |
| D9 | Errors | Exact Laravel behaviour: unknown route → 404 JSON Arabic; 405 and 429 → **403** Arabic "الصفحة غير موجودة"; ModelNotFound → 404; unauthenticated → 401 Arabic; validation → 422 `{message:"The given data was invalid.", errors{}}` with Laravel's translated messages/attribute names; per-endpoint odd codes (402 bad credentials, role-delete 422-with-success, …) kept. No `exception` key, no HTML. **Explicit controller responses pass through unchanged, whatever their status** — e.g. handled 500s with `{status:"fail",data:null,message:<translation>}` (`CartController.php:101,173`, `OrderController.php:153,175`, `ReturnOrderController.php:47`). Only **unhandled** exceptions produce `{"message":"Server Error"}` (production `APP_DEBUG=false`). *Implementation (S-008)*: `LaravelValidationMessages` formats failures byte-equal to Laravel; rule **evaluation** is shared — the first FormRequest story (S-026) adds a Laravel-rule evaluator over the FormRequest's rule strings, reused by every later story. | Codex R1-8. |
| D10 | Auth / tokens | **Byte-compatible JWT**: HS256 with the existing `JWT_SECRET`, claims `iss` (request URL, as tymon), `iat, nbf, sub(string), jti, prv=sha1("App\Models\User")`, **no `exp`**. .NET validates Laravel tokens and issues identical ones (new token on login/verify/second-step and on every client & provider `GET/POST profile`). Token from Bearer header, `?token=`, body `token`. Optional-auth routes treat an invalid token as guest. Cross-runtime acceptance tested both ways. | Existing tokens never expire; rejecting them = mass logout. |
| D11 | Logout blacklist | **Shared revocation in Redis, both runtimes** (Codex R1-1, R2-1). Facts: tymon stores `forever` under key = `jti` (`vendor/tymon/jwt-auth/src/Blacklist.php:109`); the file store names each entry `sha1(key)` (`FileStore.php:302`), so legacy entries keep only `sha1(jti)`. **Deployment fact:** the file cache lives in `storage/framework/cache/data` (`config/cache.php:54`), outside the Railway volume (`storage/app`, `docker/entrypoint.sh:13` on `origin/release`), so **today every Laravel deploy already discards all revocations**. Protocol (S-009), ordered around the container boundary: (1) on the **running** production container (Railway shell), an idempotent export script reads every cache file whose value is `forever` and adds its file-name hash to the Redis set `ewan:jwt:legacy-sha1`; run it once early and again immediately before step 2, in a low-traffic window; (2) deploy Laravel with a **compatibility blacklist storage** (custom tymon storage class, allowed Laravel change) that writes new revocations to `ewan:jwt:revoked:{jti}` (value and encoding per §5.4) and checks that key, then `sha1(jti)` ∈ legacy set; (3) .NET performs the same check and writes the same key. Revocations made between the last export and the new container serving are the only exposure — strictly smaller than today's loss on every deploy. Tests: real container replacement (old container writes file revocations → export → replace → revoked token rejected by new Laravel and .NET), plus bidirectional logout tests. | Only cross-runtime auth state outside MySQL. |
| D12 | Localization | Language = raw `Accept-Language` as Laravel (`ar`/`en`; missing → `ar`; unknown tag → English messages + empty translated fields). Complex header values must not 500 in .NET (safe fix, delta-registered). Laravel `resources/lang` ported verbatim; missing keys return the key text. Carbon `diffForHumans` ar/en reproduced. `Asia/Riyadh` formatting; raw model dates ISO-8601 UTC with 6-digit micros + `Z`. | `10 §7` rules 26–30. |
| D13 | Files & images | Both runtimes must **read, write and delete** the same upload files (Laravel reads/copies/deletes via the configured disk: `ProductVerificationService.php:337`, `helpers.php:589,624`), with the same folder layout, `hashName` names, GIF `{uuid}___{original}` rule, re-encoding, and **unchanged public URLs** (`{APP_URL}/storage/images/...` incl. the `//` quirk; placeholders `{scheme+host}/dashboardAssets/...`). The mechanism is **D25** (co-located service); rollback after .NET uploads must leave every file reachable by Laravel. | File bytes and URLs are contract. |
| D14 | Side effects | Laravel observers become explicit application services called by handlers. FCM push with the same payloads; DB notifications with the same PHP class `type` strings and `data` layouts; OurSMS with the `966` prefix and the `use_sms_service`/fixed-OTP behaviour. Synchronous, in the **same order relative to commits as Laravel** (D22). No automatic retries around non-idempotent side effects. | `06 §4–5`, Codex R1-7. |
| D15 | Bug policy | §4. | Owner decision. |
| D16 | Proof of parity | **Owner choice A + C.** (A) **Golden contracts**: scripted scenarios run against Laravel (repo `origin/release`, docker, D28 session settings) on the hand-built seed snapshot; each request records status, contract headers, exact body, the **DB rows changed** (before/after diff of every table), and push/SMS/file side effects captured by fakes. The same scenarios run against .NET and must match. **Normalisation is path-specific and validating** (Codex R1-13): a JWT is decoded and its claims/signature/acceptance asserted before masking; timestamps are format- and timezone-checked before masking; generated IDs and file names are replaced by **correlation-preserving** placeholders consistent across body, DB rows, notifications and files; money, JSON types, collection order, hosts and paths are **never** normalised. Recorded Laravel goldens are immutable; sanctioned differences (class-1 fixes, approved additions) live in a reviewed **expected-delta registry** (`tests/Ewan.ContractTests/deltas/`), each entry citing its §4 item. (C) **Shadow** — see §8. | Proven against Laravel's real output. |
| D17 | Testing | xUnit + assertions library + Moq; integration tests via WebApplicationFactory against **MySQL in Testcontainers (owner choice C)**: one fresh container per run, production MySQL version, schema of record + seed snapshot, D28 session settings. **Each test class = one isolated scenario**; Respawn (configured by explicit table list, not FK graph — the schema has few FKs) wipes and reloads the seed **and** clears Redis, the fake file store and the side-effect fakes before each class; classes sharing a database are serialised (one xUnit collection per container). Coverage via coverlet, **gate: 100% line + branch on `Ewan.Domain`, `Ewan.Application` and `Ewan.API/Compat`**, plus every registered Dapper query and EF mapping exercised by integration tests. E2E: `qc-playwright-runner` on the Vue portals through the gateway; Flutter flows as API scenario suites. | Codex R1-11, R1-14. |
| D18 | Repo | New repository for the .NET backend (proposed `AppGenesis-EG/Ewan-DotNet`, local `D:\Ewan-DotNet\Ewan-DotNet`), own `specs/` from `S-001`, own `.speckit/project.yml`. Laravel repo changes are limited to §8's list. This doc, the analysis (`docs/dotnet-migration/`) and the route manifest live **in this repo** (moved from Ewan-Laravel 2026-12-04; Ewan-Laravel keeps a pointer). | No collision with Laravel `specs/001-003`. |
| D19 | Secrets | No secret in any committed file: env vars / user-secrets only. | Senux lesson. |
| D20 | Planned features | S-CPN, S-COUR, S-ACCT re-specified for .NET after the port, as backlog Phase 6 (S-057…S-066), gated on manager/client approval. | Owner decision. |
| D21 | Frontend handoffs | Zero change is the rule. If a case is found where the backend cannot stay compatible, or an approved escalation needs a consumer change, the backend team writes `frontend-handoff/FE-<n>-<slug>.md` (Senux format: Story, Date, Audience, Type, Found by, Priority, consumer; Symptom; Root cause with backend + consumer file:line; Required change with options + recommendation; exact request/response before → after; Acceptance criteria; compatibility window serving old and new behaviour until the consumer ships). `<n>` measured, never assumed. Backend change ships only after the consumer release is confirmed. | Owner rule. |
| D22 | Mediator & transactions | **Source-generated `Mediator` (MIT, owner choice C)**; pipeline behaviours: validation, logging. **No generic transaction behaviour**: each write handler declares its own commit points to mirror Laravel's (e.g. checkout commits *before* notifying, `OrderController.php:146`; provider completion likewise, `Provider/OrderController.php:260`). Each write flow's commit points, side-effect order and failure response are recorded in its spec and proven by fault-injection tests (push/SMS failure → same response and same persisted rows as Laravel). **No AutoMapper**. | Codex R1-7. |
| D23 | HTTP layer | **Minimal APIs (owner choice B)**: route groups mirroring Laravel route files; thin endpoints; guards as group filters. Route-table gate = **Laravel `route:list` baseline (350) ∪ approved additions list** (`docs/architecture/approved-route-additions.md`; currently: `GET api/v2/client/products/{id}` alias). Nothing else may be added or removed. | Codex R1-12. |
| D24 | Data access | **EF Core by default + Dapper for a registered list (owner choice B)**: Dapper only where exact Laravel SQL must be reproduced (popularity sorts, statistics, loose `GROUP BY`); SQL from Laravel's query log; registered in `docs/architecture/raw-sql-registry.md` with golden scenarios; deep-review rejects unregistered raw SQL. Dapper and EF use the same connection factory (D28). | Exact parity where LINQ can't guarantee it. |
| D25 | Shared upload storage | **Co-located service (owner choice b, 2026-12-04).** During the transition the gateway, Laravel (nginx + php-fpm, as today's `origin/release` image) and Ewan.API run as processes in **one Railway service** (one image, supervisord as today), all mounting the existing Railway volume at `storage/app`. Laravel's storage config is unchanged; .NET reads/writes/deletes the same paths. Consequences: (1) one combined image, built by the .NET repo's pipeline from the Laravel `release` source + the .NET build; (2) **switch flips must not need a redeploy** — the gateway reads unit routing from live config (Redis key or watched file) and reloads without restart; (3) any deploy restarts all three processes, so deploys happen in low-traffic windows; the consumer-facing `/health` stays the static `200 ok`, while Railway's configured health check uses a **separate readiness endpoint** (`/__ready`, gateway-owned, never routed to consumers' paths) that returns 200 only when the routing config is loaded and every backend the current config routes to (php-fpm via nginx, Ewan.API) plus MySQL and Redis answer; start order: Redis/MySQL reachable → php-fpm + nginx → Ewan.API → gateway; shutdown in reverse with draining; tested with a switched unit, a delayed backend and a failed backend; (4) after decommission (S-056) Laravel's processes are removed from the image; storage relocation, if ever wanted, is a separate later decision. | Railway volumes attach to one service (§9a); no file copy, no new storage service. |
| D26 | Rate limiting | **One counter authority in Redis shared by both runtimes**, reproducing Laravel's limiter exactly (`RouteServiceProvider.php:94`: user id **of the user resolved at throttle time**, else IP — on routes without `auth:api` the default `web` guard resolves no user, so a valid bearer token still counts per IP; physical keys per §5.4; key derivation and decay as `ThrottleRequests.php:95`; 60/min; same `X-RateLimit-*` headers; overflow → D9's 403). Laravel's limiter uses the Redis cache store after the §8 cache-driver change; .NET reads/increments the same keys. Shadow requests never touch counters. Tested with requests alternating between runtimes. | Codex R1-5. |
| D27 | Passwords | **Laravel-compatible password service**: verifies PHP `PASSWORD_BCRYPT` `$2y$` hashes at the configured cost (`config/hashing.php:32`), writes hashes Laravel verifies, keeps Laravel's trimming exceptions and rehash policy. Tests: Laravel-written hash → .NET login; .NET-written password (register/reset/change) → Laravel login, with synthetic credentials. | Codex R1-6; rollback must not lock users out. |
| D28 | DB session contract | Every connection (EF, Dapper, pooled re-use) applies Laravel's session state: `SET NAMES utf8 COLLATE utf8_unicode_ci` (as `config/database.php`), `SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION'` (`strict=false`, `MySqlConnector.php:69,164`), time zone as Laravel; driver options allowing zero dates and Laravel's character handling (Connector/NET `CharacterSet` limitations accounted for). S-002 proves it with synthetic cases: zero dates, empty enums, truncation, Arabic and 4-byte characters, float round-trips, loose `GROUP BY`. | Codex R1-10. |

## 4. Bug policy (D15)

Every defect in the register (`00 §8`, 94 items) is classified in the story that owns its area, one of:

1. **Fix silently** — the fix cannot change anything a working consumer sees, and changes no persisted business outcome a consumer can observe. Examples: crashes on paths the apps hit (empty cart 500, `provider_cancel` 500, `most_popular` sort 500, `Accept-Language: en-US` 500); missing ownership checks (provider acting on another provider's order/product/image, keyword search leaking other providers' products, cross-provider `delete_provider_category`); **user-type guards** (client token rejected on `/api/dashboard/*` and `/api/provider/*` with the 401/403 bodies those apps already handle); state guards (finishing an order twice re-crediting the wallet). The fixed response must be an existing error shape and code. Each fix is an entry in the expected-delta registry (D16) with a regression test, and a golden proving every legitimate path is byte-identical.
2. **Reproduce exactly** — anything a consumer reads or depends on: odd status codes, typo'd keys (`applly_coupon_on`, `wallet_transations`, `is_readed`…), 0/1 booleans, object-keyed image maps, missing pagination meta, `message` vs `messages`, Arabic fixed strings, GETs that mutate, 15-item provider orders, `dev_message` types, OTP code in responses, handled-500 bodies (D9).
3. **Escalate** — changes a business outcome; listed in the owning story, **ported as-is** until the owner signs off:
   - E1 Verify Tap payments server-side (`is_payment`, `charge`).
   - E2 Multi-store checkout: only the last split order is charged/notified.
   - E3 Return refund with coupon computed as coupon % of price.
   - E4 Fine-grained admin permission enforcement (user-type guard is class 1 regardless).
   - E5 Fixed OTP `1111` / codes returned in responses when SMS is off.
   - E6 Self-registered providers go live without admin approval.
   - E7 Never-expiring tokens.
   - E8 Order-status history only recording `pending`.
   - E9 Cancelling an unpaid card order credits the wallet (`Client/OrderController.php:248-266`) — moved here from class 1 (Codex R1-9).

## 5. Architecture

### 5.1 Runtime topology

```
Flutter / Vue Admin / Vue Provider  (unchanged, same host names)
                │
        ┌───────▼────────┐  public hosts, TLS, /api/*, /storage/*, /dashboardAssets/*, /health
        │  Ewan.Gateway  │  YARP: per-switch-unit destination = laravel | dotnet
        │  (YARP)        │  shadow: allow-listed reads only, to a read-only .NET instance
        └───┬────────┬───┘
            │        │
   ┌────────▼──┐  ┌──▼─────────┐        ┌─────────────────────────┐
   │ Laravel 8 │  │ Ewan.API   │        │ Ewan.API (shadow)       │
   └────┬──┬───┘  └──┬──┬──────┘        │ read-only DB user,      │
        │  └─ Redis ─┘  │               │ side effects disabled   │
        │  (JWT revocations D11, rate limits D26)               └─────────────────────────┘
        └── MySQL (shared, schema untouched, D28 session) ──┘
        └── shared Railway volume storage/app (D25) ─────────┘
   (gateway + Laravel + Ewan.API = one Railway service, one image, D25;
    the shadow instance is a separate service with read-only DB user and no volume writes)
   external: FCM, OurSMS, Tap (client-side), Firebase RTDB base URL (consumer config, untouched)
```

The gateway takes over the current public hosts once, at the start, while every unit still routes to Laravel (a no-op for consumers). Production runs on Railway (§9a); how the hosts are taken over (custom domain move vs. gateway deployed as the existing service) is resolved in S-013 with Railway access (§10).

### 5.2 Solution layout

```
Ewan.sln
src/
  Ewan.Domain/            entities (clean names), value objects, enums, domain rules — no EF, no HTTP
  Ewan.Application/       Features/{Consumer}/{Module}/{UseCase}/, services (ported observers),
                          interfaces (repos, clock, storage, push, sms, token, password, revocation, limiter)
  Ewan.Infrastructure/    EF Core DbContext + configurations (legacy names), connection factory (D28),
                          Dapper registry queries, JWT, Redis revocation + limiter, storage, FCM, OurSMS
  Ewan.API/               Endpoints/{Client|Provider|Dashboard|V2}/..., Compat/
  Ewan.Gateway/           YARP host, switch units, shadow allow-list + diff
tests/
  Ewan.UnitTests/  Ewan.IntegrationTests/  Ewan.ContractTests/ (goldens, deltas, traceability)
tools/golden-recorder/    drives Laravel (docker) on the seed snapshot, writes goldens
laravel-compat/           the Laravel-side files allowed by §8 (blacklist storage, TrustProxies config) as PR-ready patches
```

### 5.3 Module map

| Code | Module | Laravel controllers (route count) |
|---|---|---|
| LOC | Locations | Client/Provider Help City/Country/District (5), Dashboard Country/City/District (20) |
| CMS | Settings & content | Client Help Setting (6), Provider Help Setting (5), Dashboard About/Term/Privacy/Setting/Slider (22), V2 Slider (2) |
| REF | Catalog reference | Dashboard Category/Color/Size/Feature/RateTitle/RejectReason (40), Client/Provider Help Category (6) |
| AUTH-C | Client identity | Client Auth (9), User (9), Address (6) |
| AUTH-P | Provider identity | Provider Auth (10), User (11) |
| ADM | Admin identity & access | Dashboard Auth (2), Profile (3), Manager (10), Role (6), Permission ×3 (18), User (1) |
| USR | Admin user management | Dashboard Client (7), Provider (9) |
| CAT-C | Client catalog | Home (7), Product (6), Filter (1), Favourite v1/v2 (4) |
| CAT-P | Provider catalog | Product (7), OwnProducts v1/v2 (10), Category (2), Help Product (4), Filter (1) |
| CAT-A | Admin catalog | Product v1 (10), V2 Product (10), ProductVerification (4) |
| CART | Cart & coupons | Client Cart (6), Coupon (2), Dashboard Coupon (5) |
| ORD | Orders | Client Order (5), Provider Order (6), Dashboard Order (3) |
| RET | Returns | Client (1), Provider (4), Dashboard (2) |
| RATE | Ratings | Client (4), Provider (1), Dashboard (3) |
| WAL | Wallet & withdrawals | Client Wallet (4), Provider Wallet (4), Dashboard Wallet (2), Withdrawal (6) |
| NTF | Notifications | Client (5), Provider (4), Dashboard (6) |
| HOME | Dashboards | Dashboard Home (1), Provider Home (2) |
| WEB | Web routes | `/`, activate, password/*, setPassword, dashboard/login, logout, test, broadcasting/auth (12) |

### 5.4 Redis wire protocol (shared by Laravel and .NET)

Laravel facts: Redis client prefix `REDIS_PREFIX` (default `slug(APP_NAME)_database_`, `config/database.php:128`); cache store uses connection `cache` = DB `REDIS_CACHE_DB` (default 1, `:144`) and cache prefix `CACHE_PREFIX` (default `slug(APP_NAME)_cache`, `config/cache.php:108`); `RedisStore` stores numeric values raw and everything else PHP-`serialize()`d (`RedisStore.php:321,332`); tymon expects `get()` to return the string `forever` (`Blacklist.php:111,124`); the limiter keys on `md5('api' . $by)` with a companion `:timer` key (`ThrottleRequests.php:98`, `RateLimiter.php:112`).

| Entry | Physical key | DB | Value encoding | Expiry | Writers / readers |
|---|---|---|---|---|---|
| Revocation (new) | `{REDIS_PREFIX}{CACHE_PREFIX}:ewan:jwt:revoked:{jti}` | cache DB | PHP-serialized string `s:7:"forever";` | none | Laravel compat storage + .NET, both read |
| Legacy revocations | `{REDIS_PREFIX}{CACHE_PREFIX}:ewan:jwt:legacy-sha1` (set of `sha1(jti)`) | cache DB | raw hex members | none | export script writes; both read |
| Rate-limit counter | `{REDIS_PREFIX}{CACHE_PREFIX}:{md5('api'.$by)}` | cache DB | raw integer | decay 60 s | both increment |
| Rate-limit timer | same key + `:timer` | cache DB | raw integer (available-at unix time) | decay 60 s | both |

Exact strings (resolved prefixes, serialization bytes) are **captured from a live Laravel + Redis in S-003's recorder** and asserted in S-009/S-010 tests; the table above is the contract they must equal. Limiter identity tests cover protected and public routes with valid, absent and invalid tokens.

## 6. Backlog

### 6.1 Stories (build order — the table story-loop walks)

Stories are `S-NNN` in the new repo. **Route membership and counts come from `docs/dotnet-migration/route-story-manifest.md`** (generated from `route:list`; 362 routes = 350 API + 12 web, every route mapped, no feature story above 16 routes). Every feature story includes: its routes' golden scenarios (all branches in the traceability rows it owns), handlers + response classes, unit tests (100%), integration tests, its defect classifications (§4) and delta entries, its commit-point/side-effect record (D22), and its gateway route config left pointing at Laravel.

**Phase 0 — Foundation and safety net**

| Order | Story | Scope | Depends on |
|---|---|---|---|
| 1 | S-001 | Scaffold: repo, `global.json`, central packages, 4 layers + Gateway + 3 test projects, DI extensions, Dockerfile/compose (api + mysql 8.0 + redis), `.speckit/project.yml`, constitution, CLAUDE.md, STORY-LOOP.md (design, analysis and manifest already in `docs/`); **EF provider spike (D7)**; CI build + coverage gate | — |
| 2 | S-002 | Provisional schema + **DB session contract (D28)**: reconstruction (D4), database-first EF mapping of all 79 tables, connection factory shared by EF/Dapper, drift test, synthetic session-parity cases | S-001 |
| 3 | S-003 | Golden harness core: Laravel `origin/release` in docker with D28 settings + Redis, scenario DSL, recorder (body + headers + DB diff + Redis diff + side-effect fakes), validating/correlating normaliser (D16), comparison assertions, expected-delta registry | S-002 |
| 4 | S-004 | Seed snapshot: hand-built realistic fixtures for all 79 tables (roles/permission tree, locations, settings with every behaviour-changing branch, rate titles, reject reasons, users of each type, catalog, carts, orders in every status, wallets); **shared MySQL container per test run + Respawn reset (and seed reload) per test class (D17)** — replaces S-002's per-class containers | S-002 |
| 5 | S-005 | Traceability matrix + checker: every reachable Laravel branch, observer, resource conditional and each of the 37 compat rules → named scenario + owning story; CI fails on a row without a scenario | S-003 |
| 6 | S-006 | Compat request side: `_method` override, multipart/urlencoded/JSON binding, PHP bracket keys + last-wins, trim/empty→null, unknown-field ignoring, JSON-array-string arrays, body/file limits, malformed input | S-003 |
| 7 | S-007 | Compat response side: number/bool/null serialization, object-vs-`[]`, envelopes, `message`/`messages`, Laravel paginators, Riyadh dates, diffForHumans, `/health` | S-003 |
| 8 | S-008 | Compat errors + localization (D9, D12): unknown route **404→404**; **405/429→403**; ModelNotFound 404; handled-response passthrough; validation messages + Arabic attributes; ported lang files; CORS | S-006, S-007 |
| 9 | S-009 | Identity primitives: Laravel JWT (D10), revocation protocol incl. Laravel compat storage, export script and container-replacement test (D11, §5.4), passwords (D27), guest_token, optional-auth, user-type guards; bidirectional tests | S-008 |
| 10 | S-010 | Rate limiter (D26, §5.4) + TrustProxies change on Laravel; alternating-runtime and identity-at-throttle-time tests | S-009 |
| 11 | S-011 | Storage on the shared volume (D25) + **file parts via S-006's ordered multipart reader (single multipart path)** + image pipeline (validation, re-encoding, hashName, GIF rule, `www-data` permissions) + URL generation; cross-runtime write/read/delete and rollback tests | S-002 |
| 12 | S-012 | Side-effect services: FCM, DB notifications writer, OurSMS/OTP, settings reader; fault-injection support; **.NET-side capture for goldens + proof of push/SMS capture with a recorded golden of a notifying route on the S-004 seed** (carried from S-003 SC-003); *the first notifying route story moves `PhpMap`/`PhpJson`/`Php` from API to Application (notification `data` needs PHP json_encode)* | S-002 |
| 13 | S-013 | Combined image (D25) + Gateway: YARP on the public port (Railway discovery, §10), live-reloadable switch-unit config, `/__ready` readiness, start/stop ordering, request draining on flip, shadow allow-list + read-only shadow instance + diff log, `/storage`, `/dashboardAssets`, `/health` passthrough, takeover runbook, **startup check that `Asia/Riyadh` resolves in the image (tzdata)**, **startup check of identity settings (`Laravel:JwtSecret` present; `RedisPrefix`/`CachePrefix`/`CacheDatabase` equal Laravel's resolved values — S-009)**, **`TRUSTED_PROXIES` = `Laravel:TrustedProxies` set to the gateway hop(s) (+ Railway edge range from S-015) before the first flip — unset, all anonymous clients would share one throttle bucket; verified with a two-client test (S-010)**, **throttle filter bypass for shadow traffic**, **writer/dependency matrix (§6.2)** | S-010, S-011 |
| 14 | S-014 | Shared write primitives with Laravel-identical SQL semantics: cart/favourite guest merge (`AuthController.php:227`, `Traits/Cart.php:188,215,229`), wallet ledger, stock adjustment (atomic `increment` where Laravel increments, read/assign where Laravel assigns), coupon usage, phone-code cascade; *delivered as `ILaravelWrites` (statement-level parity recorded from Laravel); the first checkout story adds overloads joining the route's transaction* | S-004, S-012 |
| 15 | S-015 | **Production qualification (gate for every production switch, D4)**: reconcile the production schema-only export, confirm MySQL version/settings, confirm production `APP_NAME`/`REDIS_PREFIX`/`CACHE_PREFIX`/`REDIS_CACHE_DB` for the shared Redis keys (S-009), confirm `FILESYSTEM_DRIVER`/`APP_URL`/`ASSET_URL` (with `local`, release uploads are unreachable — production must be `public`; **`s3` invalidates D25 → owner escalation**, S-011), confirm `SMS_TOKEN` is set in production (Laravel otherwise uses a token embedded in its source — the owner should rotate that token; S-012), re-run provider spike, drift test, D28 cases and all merged stories' tests against them; record result | S-002, Railway access (§10) |

**Phase 1 — Reference data** (switch unit U1)

| Order | Story | Scope | Routes | Depends on |
|---|---|---|---|---|
| 16 | S-016 | Countries: admin CRUD (phone-code cascade via S-014) + client/provider lookups | 9 | Phase 0 |
| 17 | S-017 | Cities: admin CRUD + lookups | 10 | S-016 |
| 18 | S-018 | Districts: admin CRUD + lookup | 7 | S-017 |
| 19 | S-019 | Content pages: about, terms, privacy (admin) | 15 | Phase 0 |
| 20 | S-020 | Settings: admin settings + client/provider help settings (return_policy, contact, …) | 13 | Phase 0 |
| 21 | S-021 | Sliders v1/v2 | 7 | Phase 0 |
| 22 | S-022 | Categories: tree, `get_root`, leaf filter, admin + client/provider lookups | 16 | Phase 0 |
| 23 | S-023 | Colors + sizes | 12 | Phase 0 |
| 24 | S-024 | Features + values | 7 | Phase 0 |
| 25 | S-025 | Rate titles + reject reasons | 11 | Phase 0 |

**Phase 2 — Identity** (U2)

| Order | Story | Scope | Routes | Depends on |
|---|---|---|---|---|
| 26 | S-026 | Client auth: register (incl. phone-only OTP path), verify, resend, login (402), forgot/check_code/reset, logout, guest merge (S-014); reproduce: login sets `users.locale` to NULL when no `locale` is sent (golden `client-login/login-phone-ok`) | 9 | S-009, S-014 |
| 27 | S-027 | Client account: profile GET/POST (token minting), phone/password, locale, notification toggle, delete account, FCM token; addresses | 15 | S-026 |
| 28 | S-028 | Provider auth: multi-step register, login, verify, phone | 10 | S-009 |
| 29 | S-029 | Provider account: profile (token minting), store data, lang (401 failure), password, delete account | 11 | S-028 |
| 30 | S-030 | Admin identity: login/logout (`messages`, 403 bad password), profile, managers (GET-that-mutates `active`), users | 16 | S-009 |
| 31 | S-031 | Roles + permissions; E4 recorded | 12 | S-030 |
| 32 | S-032 | Permission categories + labels, side-bar | 12 | S-031 |
| 33 | S-033 | Admin client & provider management (profile-wipe quirk classified) | 16 | S-027, S-029 |

**Phase 3 — Catalog** (U3)

| Order | Story | Scope | Routes | Depends on |
|---|---|---|---|---|
| 34 | S-034 | Provider products v1, images, provider categories, help product, filters; ownership fixes | 14 | S-022…S-025, S-029 |
| 35 | S-035 | Provider own_products v1 + v2 (pending-copy flow) | 10 | S-034 |
| 36 | S-036 | Admin products v1, stock quantity (atomic increment — S-014) | 10 | S-035 |
| 37 | S-037 | Admin products v2 | 10 | S-036 |
| 38 | S-038 | Product verification (merge pending child + soft-delete), stats | 4 | S-037 |
| 39 | S-039 | Client home, product list/details (v1 + v2 alias), filters, sorts (Dapper), search + history | 14 | S-035 |
| 40 | S-040 | Favourites v1/v2 | 4 | S-039, S-014 |

**Phase 4 — Commerce** (U4)

| Order | Story | Scope | Routes | Depends on |
|---|---|---|---|---|
| 41 | S-041 | Cart incl. `_method` GET/PUT/DELETE, empty-cart deletion on read, shipping/total quirks | 6 | S-039, S-014 |
| 42 | S-042 | Coupons: client apply/check + admin CRUD | 7 | S-041 |
| 43 | S-043 | Checkout + `is_payment`: multi-provider split, wallet, coupon usage, stock, trust model; E1, E2 | 2 | S-042 |
| 44 | S-044 | Client orders: list/show/change_status/cancel (E9 reproduced) | 3 | S-043 |
| 45 | S-045 | Provider orders + status state machine, notifications, wallet credit; ownership/state guards | 6 | S-043 |
| 46 | S-046 | Admin orders | 3 | S-045 |
| 47 | S-047 | Returns (client/provider/admin); E3 | 7 | S-045 |
| 48 | S-048 | Ratings (object-keyed images) | 8 | S-045 |
| 49 | S-049 | Wallets: client/provider wallet, transactions, charge, arrears, admin wallet | 10 | S-043 |
| 50 | S-050 | Withdrawals (store/update/destroy 500 reproduced unless signed off) | 6 | S-049 |

**Phase 5 — Notifications, dashboards, web, closure**

| Order | Story | Scope | Routes | Depends on |
|---|---|---|---|---|
| 51 | S-051 | Notifications client + provider (GETs that mark read); read-side goldens use notifications created by recorded Laravel actions, not the seed's illustrative rows | 9 | S-012 |
| 52 | S-052 | Notifications admin: list/unread/read/broadcast (creates rows + sync FCM), delete-all | 6 | S-051 |
| 53 | S-053 | Admin statistics (Dapper), provider home | 3 | S-046, S-049 |
| 54 | S-054 | Web routes: per-route port/404 decision, `broadcasting/auth` dropped, `GET /test` kept | 12 | all |
| 55 | S-055 | Full QC: `qc-test-plan` + `qc-playwright-runner` (forked/parameterised) + Flutter API flow suites | — | S-054 |
| 56 | S-056 | Decommission: soak with all units on .NET, Laravel removed from gateway and image, kept deployable for rollback until sign-off, Laravel compat changes retired | — | S-055, S-015 |

**Phase 6 — Client-requested features on .NET** (D20; added 2026-12-04 at the owner's request)

**Gate:** starts only after (a) the manager/client approve the features (consent document `ewan-2026-features-consent.{en,ar}.md` in Ewan-Laravel `docs/consent/`) and (b) S-056 — the port is complete. Business input: the Laravel-era specs `Ewan-Laravel/specs/001-targeted-coupons` (32 tasks), `002-courier-delivery` (43), `003-accountant-invoicing` (33), re-specified for .NET by speckit-run. These stories **add** tables/columns (allowed by D3 for new features; existing columns are never altered), add **new** endpoints only (existing routes and their goldens must stay byte-identical — the route-table gate gains them via the approved-additions list), and each produces the `frontend-handoff/FE-<n>-*.md` documents the Flutter/Vue teams need (D21).

| Order | Story | Scope | Depends on |
|---|---|---|---|
| 57 | S-057 | Targeted coupons — audience model (all / specific users / segments), admin create/edit extension, eligibility inside the single coupon-validity check used by cart + checkout | S-056, approval |
| 58 | S-058 | Targeted coupons — client coupon list filtered by eligibility, notify targeted users; FE handoff (admin targeting form) | S-057 |
| 59 | S-059 | Couriers — admin-created courier accounts and profiles, availability | S-056, approval |
| 60 | S-060 | Couriers — assignment/reassignment by admin and provider (own orders), delivery state machine, order status sync | S-059 |
| 61 | S-061 | Couriers — courier app endpoints: accept/reject, picked up, delivered, live location | S-060 |
| 62 | S-062 | Couriers — notifications, delivery history, admin live map data; FE handoffs (courier app screens, admin map) | S-061 |
| 63 | S-063 | Accountant — accountant role with server-side finance permissions | S-056, approval |
| 64 | S-064 | Accountant — invoices on delivered orders, locked numbering, review/export (PDF) | S-063 |
| 65 | S-065 | Accountant — provider settlement statements and financial reports | S-064 |
| 66 | S-066 | Accountant — payout approve/reject (extends withdrawals), FE handoffs (accountant screens) | S-065 |

**Addendum** — `| Story | Scope | Origin | Depends on |`, appended, never renumbering.

### 6.2 Switch units and cross-unit writers (what the human flips, §8)

A unit flips only when: all its stories are merged; **S-015 has passed**; its traceability rows are green; every **cross-unit boundary** it participates in is verified (below); and its shadow window is clean. Coupled order/wallet writers move together (U4) because they read-modify-write order state and balances without row locks (`Client/OrderController.php:143`, `Client/WalletController.php:39,51`, `Provider/OrderController.php:247`).

| Unit | Contains | Cross-unit writes (from the Laravel code) |
|---|---|---|
| U1 Reference | LOC, CMS, REF | Country update rewrites `users.phone_code` and `providers.phone_code` (`Dashboard/Country/CountryController.php:89-90`) — touches U2's tables. |
| U2 Identity | AUTH-C, AUTH-P, ADM, USR | Guest merge updates `cart_products` quantities, deletes guest carts, moves favourites (`Traits/Cart.php:188,215,229`) — U4/U3 tables. |
| U3 Catalog | CAT-P, CAT-A, CAT-C, favourites | Admin stock change is an atomic increment (`Dashboard/Product/ProductController.php:293`); U4 checkout reads and assigns stock (`Traits/OrderOperation.php:310`). |
| U4 Commerce | CART, coupons, checkout, ORD-C/P/A, RET, RATE, WAL, withdrawals, HOME | Stock (U3), carts (U2), notifications (U5). |
| U5 Notifications | NTF | Admin broadcast **creates** notification rows and sends FCM (`Dashboard/Notification/NotificationController.php:72`); client/provider reads mark rows read. |
| U6 Web | WEB | — |

S-013 maintains the full **writer/dependency matrix** (table × unit × operation × SQL shape) covering at least orders, order items, order prices, wallets, wallet transactions, product details (stock), carts, cart products, favourites, coupons, users, providers, profiles, notifications. **Gate: each boundary is verified before the first deployment in which it becomes mixed-runtime** — i.e. before the *earlier* of the two units flips, and for every rollback combination. Verification = continuation tests (Laravel writes → .NET reads/advances → Laravel reads, and reverse) **plus generated-SQL assertions** that .NET issues the same statement shape as Laravel for the shared write (e.g. `UPDATE … SET quantity = quantity + ?` where Laravel increments; plain assignment where Laravel assigns; same transaction scope). Nothing stronger than Laravel's semantics is required. Flips drain in-flight requests of the unit before routing to the new destination.

## 7. Testing strategy (D16, D17)

- **Unit**: every handler, validator, domain rule, calculator (cart totals, shipping ×0.75 quirk, commission, refunds, wallet), Compat binder/serializer rule incl. numeric rounding/type boundaries and malformed bracket/form input. Gate 100% line + branch on Domain, Application, API/Compat.
- **Integration**: every endpoint, every branch in its traceability rows, against Testcontainers MySQL (D17, D28); side effects asserted; fault injection for D22 commit points.
- **Contract**: Laravel goldens replayed against .NET; byte-equal after D16 normalisation, or matching a registered delta.
- **Traceability gate** (S-005): a unit cannot flip while any of its matrix rows lacks a passing scenario — completeness is gated before switching, not only in final QC.
- **Cross-runtime**: JWT both ways, revocation both ways, passwords both ways, rate-limit alternation, storage write/read/delete + rollback, writer continuation tests.
- **Shadow**: §8.
- **QC/E2E**: `qc-test-plan` + `qc-playwright-runner` on the Vue portals; Flutter flows as API scenario suites.
- Deep-review checks per story: golden + matrix coverage of every route and branch it owns, delta entries justified, commit points recorded, no schema change, no unregistered raw SQL, no secret committed.

## 8. Operations

- **Laravel changes allowed** (coexistence only, no consumer-visible change), delivered as reviewed patches from `laravel-compat/`: cache driver → Redis (D11, D26); compat JWT blacklist storage (D11); TrustProxies trusting the gateway (real client IP for D26, original scheme/host for placeholder URLs); the combined-image wiring of D25 (nginx listens internally, gateway owns `$PORT`). Nothing else.
- **Shadow (default-deny)**: only endpoints on an explicit **allow-list** (by resolved route *after* `_method` override) are mirrored, to a separate .NET shadow instance using a **read-only DB user**, with push/SMS/file writes and token issuance disabled and rate-limit counters untouched. Never on the list: any route that writes, including GETs that mutate (`10 §7` rule 33), **cart reads (empty-cart deletion, `CartController.php:24-27`)**, client **and** provider profile (token minting), search (history insert), notification reads, `managers/{id}/active`. Shadow is not part of a story's definition of done; it runs after the unit's stories are merged and deployed, for ≥ 7 days of real traffic (or the owner's window) with zero unexplained diffs.
- **Flip**: human-run per unit: shadow clean → drain → flip → watch error rates → keep or flip back. Rollback leaves all data valid for Laravel (D11, D13, D27, D28 guarantee tokens, files, passwords and rows stay Laravel-compatible).

## 9. Left to the builder

- Exact NuGet versions, analyzers, CI provider.
- Golden DSL format; the normalisation rules within D16's constraints.
- Shadow diff storage/review tooling.
- Internal domain naming (clean names mapped to legacy tables).
- Redis key names other than those fixed in D11 (rate-limit keys must equal Laravel's, D26).

## 9a. Verified repository and deployment facts (2026-12-04)

All four repos fetched and every remote branch compared by date.

| Repo | Newest branch | vs. analysed code | Verdict |
|---|---|---|---|
| Laravel | `origin/release` 9be73a5 (2026-10-11) | +8 commits: Railway Dockerfile (nginx + php-fpm, `/health` answered by nginx), `client_max_body_size 25M`, PHP `upload_max_filesize 20M`/`post_max_size 25M`, `storage/app` on a **Railway volume**, Heroku Procfile removed. **No application code change.** | Analysis valid; limits and `/health` in D8. |
| Vue Admin | `origin/release` 950288a (2026-08-27) | +3: Railway Docker/nginx only. Unmerged `phase2-sprint1-fixes-dev-adel` touches UI only. | Valid. |
| Vue Provider | `origin/release` 4beca1b (2026-08-27) | +3: Railway Docker/nginx only. | Valid. |
| Flutter | `origin/release` 15ae214 = analysed | Unmerged `otp-signup-dev-hazem`: phone-only OTP sign-up reusing `check_code`/`resend_code`/`edit_number`. | Valid; S-026 covers the phone-only path. |

**Production runs on Railway** (Docker images from each repo's `release`). A Railway volume attaches to one service, hence D25.

## 10. Open items

- **A. D25 storage mechanism** — decided 2026-12-04: co-located service (b).
- **B. Railway access** (S-013, S-015): public hostnames/custom domains, DNS control, services, volume, MySQL version, env var names. Requested from the manager 2026-12-04; earlier stories don't depend on it. S-002/S-003 use MySQL 8.0 (Laravel `docker-compose.yml`) until the production version is known, and re-run if it differs.
- **C. Production schema export** (schema only) for D4 — requested with B.
- **Decided 2026-12-04: no production data copy is used**; S-004 hand-builds the seed snapshot.
- **D.** Does a provider mobile app exist? (39 provider routes have no caller; ported anyway.)
- **E.** Installed Flutter build versions in the stores.
- **F.** Escalations E1–E9 — ported as-is until decided.

## 11. Out of scope

Frontend/mobile changes of any kind; schema changes; new features (S-CPN/S-COUR/S-ACCT come after); social login; the Vue template modules with no Laravel backend (tickets/socket.io, deals, stories, brands, zones, CMS pages, attachments upload, …); data migration (none needed). Any addition requires a change request appended to the §6 Addendum.

## 12. Review log

| Round | Reviewer | Verdict | Outcome |
|---|---|---|---|
| R1 | Codex (gpt-6-astra, read-only) | CHANGES REQUIRED (3 blockers, 12 major, 1 minor) | All 16 accepted (R1-1 → D11; R1-2 → §8 shadow; R1-3 → §6.2 switch units, writer matrix, continuation tests; R1-4 → D13/D25, S-011 gated; R1-5 → D26; R1-6 → D27; R1-7 → D22/D14; R1-8 → D9; R1-9 → E9; R1-10 → D28; R1-11 → D17; R1-12 → D23 + deltas, social login dropped; R1-13 → D16 normalisation; R1-14 → S-005 traceability + Compat coverage; R1-15 → backlog split into 47 stories, S-003 after S-002, S-014 primitives; R1-16 → D7). **Partially declined**: R1-3's "deterministic mixed-runtime race tests" — the lost-update races exist today between Laravel's own PHP-FPM workers (no row locks); parity does not require fixing them, and the coupled writers now flip together, so cross-runtime races add no new class. Continuation tests are required instead. |
| R2 | Codex (same session) | CHANGES REQUIRED (1 blocker, 4 major, 2 minor); R1: 13 resolved, 3 partial | All accepted. R2-1 → D11 rewritten around the container boundary (export from the running container before replacement, container-replacement test); **declined part**: an absolute "no logout lost" guarantee — the file cache sits outside the Railway volume, so today every Laravel deploy already drops all revocations; the protocol's exposure window is strictly smaller than current production behaviour. R2-2 → §6.2 cross-unit write table corrected from code (phone-code cascade, guest merge, stock increment vs. assign, broadcast), boundaries gated before the *earlier* unit flips incl. rollback combinations, generated-SQL assertions; Codex conceded the race-test decline and its narrower request is adopted. R2-3 → D4/D7 provisional vs. production-qualified, new S-015 gate before any production switch. R2-4 → D25 `/__ready` readiness endpoint, start/stop order, failure tests. R2-5 → backlog re-split from a generated route→story manifest (`route-story-manifest.md`, 362 routes, max 16 per story), now 56 stories. R2-6 → §5.4 Redis wire protocol + limiter identity-at-throttle-time (D26). R2-7 → S-008 says 404→404, 405/429→403. |
| R3 | Codex (same session) | **SIGN-OFF WITH MINOR NOTES**; R2: 7/7 resolved; conceded the declined part of R2-1 | Minor note applied: manifest printed the root web route as `//` → generator fixed (`docs/dotnet-migration/tools/route_story_manifest.py`) and manifest regenerated. Codex independently re-registered the routes: 350 API routes match the manifest with no missing, extra or duplicate assignments. **Review closed.** |
