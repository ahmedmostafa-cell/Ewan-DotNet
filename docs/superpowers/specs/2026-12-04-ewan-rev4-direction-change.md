# EWAN .NET Backend — Revision 4: Direction Change

**Date:** 2026-12-04 · **Status:** APPROVED by the owner 2026-12-04 · **Supersedes:** the coexistence parts of
`2026-12-04-ewan-dotnet-backend-design.md` (rev 3). Everything in rev 3 not contradicted here still applies.

## 1. What changed and why

The manager clarified (voice notes, 2026-12-04, transcribed by the owner):

- **Ewan is not in production.** The Railway server is a development server; there are no domains or DNS, and no
  real users. Work is built and tested locally, then deployed fresh to the dev server.
- **The old database structure is bad** (duplicated tables, models writing to the wrong tables). The manager could not
  seed data to simulate the system.
- **Roles and permissions are not enforced in Laravel** and must be enforced in the new backend — some endpoints will
  change.
- **Frontend changes must stay small** (the frontend developer's scope should not grow), but necessary changes are accepted.
- **New features:** a simple delivery flow (no live tracking, no courier app) and accounting with an accountant role,
  wallet/cash and the Tabby and Tamara payment gateways.

The owner approved (2026-12-04): **(1) a new, clean database design; (2) fix Laravel's bugs instead of copying them,
keeping the API URLs and response shapes the apps rely on.**

## 2. Decisions replaced

| Rev 3 | Rev 4 |
|---|---|
| D1/D2 gradual strangler switch-over, shared MySQL, gateway, shadow traffic | **One deployment** of the .NET backend to the dev server; Laravel retired. No coexistence. |
| D4 provisional schema, **no schema changes** | **New schema** designed for the domain: proper keys/foreign keys, no duplicate tables, translation tables kept where content is bilingual; EF Core code-first migrations. |
| D9/D15 reproduce bugs and quirks | **Fix bugs**; keep URLs, request fields and response shapes the apps use. Consumer-visible changes are limited to permission refusals, the new features and reviewed bug-fix deltas, each with a frontend handoff (`frontend-handoff/FE-<n>-<slug>.md`); a handoff never authorizes breaking an unrelated URL, request or response. |
| D11 shared JWT blacklist with Laravel; D26 shared rate limiter; D25 co-located image; §8 Laravel patches | Not needed. Token format stays (apps store it); blacklist and limiter use our own Redis keys. `laravel-compat/` is retired. |
| S-013 combined image + gateway; S-015 production qualification | Replaced by **R-05 deployment** (Docker image + dev-server deploy). |
| Goldens compare body, headers, DB diff, side effects | Goldens remain the **API contract reference** (status, headers, body shape recorded from Laravel); DB effects are verified by behaviour tests against the new schema, since the schema differs. |

**Kept:** the Compat layer (PHP-compatible JSON, paginators, dates, Laravel input parsing, errors, localization,
validation messages), JWT format, bcrypt, uploads/image pipeline, push/SMS services, test harness and gates
(100% coverage on Domain/Application/Compat, red-first demos, per-story branch → PR → CI → merge).

## 3. New backlog

### Phase R — Rebase the foundation
| Story | Scope |
|---|---|
| R-01 | **Domain & schema design**: map the 80 Laravel tables to a clean model; document it (entities, relations, what was merged/removed and why) — **owner review before migrations**; EF Core migrations. |
| R-02 | **Simulation seeder**: realistic generated data (users of every role, providers, catalog, carts, orders in every status, payments, deliveries, accounting entries) with configurable volume; one command to reset and seed. |
| R-03 | **Roles & permissions**: role/permission model, permission catalog per admin route, server-side enforcement, seeded roles (superadmin, admin, accountant, provider, client). Uses the existing role/permission screens' endpoints where they exist. |
| R-04 | **Harness and cleanup**: retire coexistence code (laravel-compat, shared revocation/limiter formats); goldens compare response contracts only. |
| R-05 | **Deployment**: Docker image + compose for the dev server; health/readiness; environment configuration. Needs Railway access only when we deploy. |

### Phase P — Port the APIs (rev 3 S-016…S-056 groupings, now on the new schema)
Same modules and order as rev 3 (reference data → identity → catalog → commerce → notifications). Each story: API
contract golden, behaviour tests on the new schema, permission rules, frontend handoff if anything visible changes.

### Phase F — New features
| Story | Scope |
|---|---|
| F-01 | Delivery men: admin CRUD. |
| F-02 | Assign orders to a delivery man; filter orders by delivery man; print-sheet data (orders, items, receipt code/QR per order). |
| F-03 | Receipt confirmation: per-order code + QR; client app endpoint to confirm by code or QR scan; stored: confirmed (yes/no), delivered at, created at. Courier hands over only after the scan (process rule). |
| F-04 | Accountant role + per-vendor accounting statement: taken, delivered, collected, paid to vendor. |
| F-05 | Wallet and cash payment flows in the ledger. |
| F-06 | Tabby integration (needs sandbox credentials). |
| F-07 | Tamara integration (needs sandbox credentials). |
| F-08 | Targeted coupons (from rev 3 Phase 6) — confirmed wanted (2026-12-04). |

Frontend handoffs expected: admin pages for delivery men, assignment/printing, accounting; client app receipt
confirmation (code entry / QR scan).

## 4. Open items for the owner
1. Tabby and Tamara sandbox accounts and keys (needed for F-06/F-07 only).
2. ~~Targeted coupons still wanted?~~ — yes (2026-12-04).
3. ~~Print sheet~~ — confirmed: the backend provides the data, the admin page prints it (2026-12-04).
4. Railway access when we reach R-05 deployment.
