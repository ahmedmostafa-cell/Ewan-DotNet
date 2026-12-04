# Feature Specification: New Database Schema (R-01)
**Branch**: `r01-schema-implementation` · **Created**: 2026-12-04 · **Input**: rev 4 direction change
(`docs/superpowers/specs/2026-12-04-ewan-rev4-direction-change.md` Phase R row R-01) and the approved, Codex-signed
design `docs/design/R-01-schema-design.md` (§3 tables, §4 old→new map, §7–§9 revisions).

> **Retroactive artifacts.** The R-01 code was written directly from the signed design before these artifacts existed
> (process deviation, raised by the owner on 2026-12-04). The artifacts were produced afterwards from the design and a
> ground-check of the branch, and the analysis below drove a real fix (provider image column). From R-02 on, every
> story runs the full pipeline before code.

## Context & ground-check
- Owner direction (2026-12-04): Ewan is not in production; the old 80-table Laravel schema is replaced by a clean
  schema the team can seed and simulate; the API contract (URLs, fields, shapes) is unchanged for the two Vue
  dashboards and the Flutter app.
- Measured on the branch: the domain model (`src/Ewan.Domain/Model/*.cs`), `AppDbContext`, design-time factory,
  `TimestampInterceptor`, migration `InitialSchema` (81 tables), and tests existed. Missing: these artifacts, the rev 4
  update of `docs/STORY-LOOP.md` / `.speckit/project.yml` (still saying "no migrations, ever", rev 3 rule D3), and the
  provider store image column (design §7.3).
- The legacy `EwanDbContext` (S-002, database-first over the Laravel schema) stays until R-04 removes it.
- **Scope**: hybrid (code present; artifacts, rule update and one schema gap missing).

## User scenarios
- **US1 (P1) — the team gets a database it can build and trust.** A developer runs the migrations on an empty MySQL 8
  and gets the full new schema; rolling back leaves an empty database.
- **US2 (P1) — the schema itself refuses bad data.** Duplicate live accounts, double-recorded money operations,
  duplicate receipt codes and duplicate translations are rejected by the database, not only by code.
- **US3 (P2) — every later story builds on it.** R-02 (seeder), R-03 (permissions), Phase P route ports and Phase F
  features find every table they need (people, geography, catalogue, cart/coupons/orders, delivery, money, content).

## Requirements
- FR-001 One EF Core code-first model + migrations owns the new schema (MySQL 8, utf8mb4, snake_case plural tables).
- FR-002 Every table in design §3 as revised by §7–§9 exists, including: product revisions as `products` rows (§7.1),
  `return_images` and every `app_media` owner (§7.3, incl. provider image), permission labels → categories →
  permissions with editor attributes and one role per staff user (§7.4), payments / allocations / events / refunds
  (§7.6, §8.4–8.5), vendor ledger + payouts separate from the provider deposit wallet (§8.6), cash collections (§7.8),
  delivery fields on orders (§3.5, §7.9), coupon audience vs scope (§7.10), checkout representative order (§8.1–8.2).
- FR-003 Uniqueness among live users via the generated `is_live` marker (§8.3): (account_type, phone_code, phone) and
  email; soft-deleted rows never collide.
- FR-004 Unique keys that make money operations idempotent: payment idempotency key, (gateway, gateway reference),
  (payment, order) allocation, refund operation key, ledger source key, (gateway, event id).
- FR-005 Money is `decimal(18,2)` (percentages `decimal(5,2)`), coordinates `decimal(10,7)`, zones `polygon`.
- FR-006 Deletes cascade only from a parent to its own translations, a cart to its lines, a role to its permission
  links; everything else is restricted.
- FR-007 Soft delete only on users, products, variants, categories, hidden by default query filters.
- FR-008 `created_at` / `updated_at` stamped in UTC from an injectable clock.
- FR-009 Migrations roll back to an empty database.

## Clarifications
### Session 2026-12-04 (loop policy: answered with recommendation)
- Q: Does the provider store image need its own column? → A: Yes, `providers.image_file` (Laravel `Provider::image`
  reads `images/providers/…`; design §7.3 lists it).
- Q: Should the new schema reuse the legacy connection options (TreatTinyAsBoolean=false, GuidFormat=None)? → A: No;
  the new context uses the raw connection string so `bool` and `Guid` map natively. The legacy context keeps them.
- Q: Stock concurrency — row version or integer? → A: integer `version` concurrency token incremented by the stock
  writer (MySQL has no rowversion).

## Success criteria
- SC-001 Migrations apply on a fresh MySQL 8; no pending model changes; 81 tables; all text columns utf8mb4 (GUID
  columns ascii by design).
- SC-002 Live-user uniqueness holds and is released by soft delete.
- SC-003 All six money/event uniqueness keys reject a second write.
- SC-004 Restrict vs cascade behaves per FR-006.
- SC-005 Decimal money and polygons round-trip exactly.
- SC-006 Rollback to migration `0` leaves no tables.
- SC-007 Red-first demos show the tests catch a removed `is_live` index and a removed idempotency key.

## Out of scope
Seed data (R-02), permission enforcement (R-03), deleting the legacy context and Laravel coexistence code (R-04),
deployment (R-05), any endpoint.
