# Feature Specification: Simulation Seeder (R-02)
**Branch**: `r02-simulation-seeder` · **Created**: 2026-12-04 · **Input**: rev 4 Phase R row R-02 ("realistic generated
data — users of every role, providers, catalog, carts, orders in every status, payments, deliveries, accounting
entries — configurable volume; one command to reset and seed"); owner voice note: *the manager cannot seed data to
simulate the system easily*; schema = R-01 (`docs/design/R-01-schema-design.md`).

## Context & ground-check
- Measured: no seeder exists for the new schema (`grep -ri seeder src tools` → none). The only seeds are SQL fixtures
  for the **legacy** Laravel schema (`tests/Ewan.ContractTests/Seeds/{full,minimal}.sql`) used by goldens — untouched.
- Laravel's money rules (origin/release `app/Traits/OrderOperation.php`): `vat_price = vat% × items`;
  `total = max(items − coupon, 0) + shipping + vat`; app commission `= app% × items`.
- **Scope**: greenfield (a seeding library + a one-command console tool).

## User scenarios
- **US1 (P1) — one command gives a realistic system.** The manager runs one command against a local/dev database; it
  is wiped, migrated and filled with consistent data: staff (superadmin, admin, accountant), providers with stores,
  clients with addresses and wallets, a bilingual catalogue, carts and favourites, orders in **every** status,
  payments, delivery agents with assigned and confirmed deliveries, cash collections, vendor ledger entries and
  payouts, coupons of every audience, content and settings.
- **US2 (P1) — data is believable, not random noise.** Every total, balance and posting obeys the same rules the
  system will apply, so screens and the accountant's statement show numbers that add up.
- **US3 (P2) — volume and repeatability.** A scale (small / medium / large) and a random seed choose the volume; the
  same seed produces the same data.
- **US4 (P1) — it can never hit the wrong database.** It refuses to run in a Production environment and refuses to
  wipe a database without an explicit flag.

## Requirements
- FR-001 `Ewan.Seeder` console: `reset` (drop + migrate + seed) and `seed` (seed an empty, migrated DB); options
  `--scale small|medium|large`, `--seed <int>`, connection from `ConnectionStrings__Ewan`.
- FR-002 Refuses when `DOTNET_ENVIRONMENT`/`ASPNETCORE_ENVIRONMENT` is `Production`; `reset` requires `--yes`; `seed`
  refuses a database that already has users.
- FR-003 Deterministic: the same scale and seed yield identical rows (ids, values, timestamps relative to a fixed
  clock origin).
- FR-004 Coverage of US1: every account type and staff role; every order status (`pending`, `preparing`,
  `exit_from_the_store`, `in_the_way`, `delivered`, `finished`, `client_cancel`, `provider_reject`,
  `provider_cancel`); every pay type (`wallet`, `card`, `cash`, `tabby`, `tamara`); coupon audiences `everyone`,
  `users`, `segments`; product revisions pending and rejected; returns with items and images.
- FR-005 Money invariants (US2), per order: `items_total = Σ line totals`; `vat_price = round(vat% × items_total, 2)`;
  `total = max(items_total − discount, 0) + shipping + vat_price`. Paid orders are fully allocated by captured
  payments. Delivered/finished orders have ledger `sale = items_total` and `commission = −round(app% × items_total, 2)`
  with unique source keys; payouts never exceed the earned balance. Delivered cash orders have a cash collection of
  `total`. Wallet `balance` equals the last transaction's `balance_after`, and each transaction chains
  `balance_before → balance_after`.
- FR-006 Delivery: orders in `in_the_way` / `delivered` / `finished` with an agent have `assigned_at`; delivered ones
  have `receipt_confirmed_at = delivered_at`; every order has a unique receipt code.
- FR-007 Demo logins: one account per role with a documented **test-only** password (bcrypt), printed by the tool.
- FR-008 Scale small seeds in under 60 seconds on a local MySQL.

## Clarifications
### Session 2026-12-04 (loop policy: answered with recommendation)
- Q: Library for fake data? → A: none — curated Arabic/English name lists + `System.Random(seed)`; keeps it
  deterministic and dependency-free.
- Q: Seed permissions? → A: no — R-03 owns the permission catalog; R-02 seeds roles (superadmin, admin, accountant) and
  R-03 extends the seeder with permissions.
- Q: Where does the logic live? → A: `Ewan.Infrastructure/Seeding` (reused by tests and the console tool).

## Success criteria
SC-001 a fresh small seed passes every FR-004/005/006 invariant check. SC-002 two seeds with the same seed value are
row-identical (fingerprint). SC-003 Production and missing `--yes` are refused before any connection. SC-004 red demos.

## Out of scope
Permission catalog (R-03), API endpoints, the legacy SQL fixtures.
