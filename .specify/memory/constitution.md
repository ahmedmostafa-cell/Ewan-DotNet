# Ewan .NET Backend Constitution

Binding on every story. The master design (`docs/superpowers/specs/2026-12-04-ewan-dotnet-backend-design.md`, decisions D1–D28) is the detailed authority; this constitution states the principles a story may never trade away.

## Core Principles

### I. Consumer contract is sacred (NON-NEGOTIABLE)
The Flutter client app, Vue Admin and Vue Provider are never modified. Every route keeps its host, path, verb, request encodings, response JSON (keys, types, nesting, nulls, order), status codes, error bodies, tokens, passwords and image URLs exactly as Laravel produces them. The only allowed differences are entries in the reviewed expected-delta registry (design D16, §4). A case that cannot stay compatible stops the story and produces a `frontend-handoff/FE-<n>-<slug>.md` (D21) — backend code never assumes a consumer change.

### II. Proven against Laravel, not against our reading of it
Every route ships with golden scenarios recorded from the real Laravel (`origin/release`) on the hand-built seed snapshot: body, status, contract headers, DB row changes, Redis changes and side effects. Normalisation is path-specific and validating (D16). The route table equals Laravel's `route:list` plus the approved-additions list (D23). Every reachable Laravel branch and compat rule maps to a scenario in the traceability matrix (S-005).

### III. The new schema is owned by migrations
*Amended 2.0.0 (rev 4, owner approval 2026-12-04, design `docs/design/R-01-schema-design.md`).* Ewan is not in
production, so the Laravel schema is replaced by a clean schema owned by EF Core code-first migrations in
`src/Ewan.Infrastructure/Data/Migrations` for `AppDbContext` only. Every model change ships a migration whose generated
SQL is read before commit; integrity rules the design states (uniqueness, idempotency keys, restrict/cascade) live in
the database. The legacy `EwanDbContext` stays database-first with no migrations until R-04 removes it. The API
contract (principle I) is unaffected by the schema.

### IV. Clean Architecture, one route ↔ one folder
`Ewan.Domain / Application / Infrastructure / API` with compiler-enforced references (D6). Each Laravel route has one feature folder (`Features/{Consumer}/{Module}/{UseCase}/`) and one thin Minimal-API endpoint (D23). All request binding, serialization, envelopes, errors, pagination and localization go through the shared Compat layer (D8) — never hand-rolled in an endpoint. Mediator is the source-generated `Mediator` (D22); no AutoMapper; raw SQL only through the registered Dapper list (D24).

### V. Test-first, 100% logic coverage, real database
Unit tests cover 100% line + branch of Domain, Application and API/Compat. Integration tests run against MySQL in Testcontainers with per-class reset (D17). Red-first: a test is counted only after it has been seen failing for the right reason and passing unmutated. Fault-injection proves commit points and side-effect order match Laravel (D22).

### VI. Bug policy
Fix silently only what cannot change anything a working consumer sees or any observable business outcome; reproduce every quirk a consumer depends on; escalate (E1–E9) anything that changes a business outcome and port it as-is until the owner signs off (§4). Every fix is a registered delta with a regression test.

### VII. Coexistence safety — retired
*Amended 2.0.0 (rev 4).* Laravel is not in production and .NET deploys fresh, so nothing is shared at runtime. The
coexistence code (shared revocation/limiter formats, `laravel-compat/`) is removed in R-04; until then it must keep
building and passing its tests.

## Constraints
- .NET 10 LTS; MySQL 8; Redis.
- No secret in any committed file (D19).
- Laravel-side changes are limited to the list in design §8.

## Governance
This constitution and the master design outrank story specs. Changing a principle requires the owner's approval and a design revision recorded in the design's review log. Every deep review checks compliance with I–VII.

**Version**: 2.0.0 | **Ratified**: 2026-12-04 | **Last Amended**: 2026-12-04 (rev 4: III redefined, VII retired)
