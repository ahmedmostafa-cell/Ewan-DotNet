# Feature Specification: Seed Snapshot & Shared Test Database (S-004)

**Branch**: `004-seed-snapshot` · **Created**: 2026-12-04 · **Input**: design §6.1 row 4 (+ D17 container work moved from S-002), owner decision "no production data copy" (§10).

## Context & ground-check
Route stories need realistic, internally consistent data to record Laravel behaviour and replay it on .NET; production data may not be used. Exists: schema of record (S-002), harness + `minimal` seed (S-003), per-class containers (S-002). Missing: full seed, setting-branch overlays, shared container + reset. Reference data that exists only in production (roles, permission tree, settings, rate titles, reject reasons, locations) is reconstructed from code and the frontends' usage (analysis 05 §4–5). **Scope**: greenfield.

## User stories
- **US1 (P1)** A story author picks seed `full` and gets every business table populated consistently: users of each type (superadmin, admin with role, clients incl. banned/inactive, providers incl. incomplete registration), permission tree, locations (with a polygon), settings, content pages, sliders, catalog (categories tree, colors, sizes, features, verified/pending/pending-copy products, media), provider listings, carts (user + guest), favourites, coupons (active/expired/targeted/inactive), orders in **every stored status** with items/prices/coupon/return/rating, wallets/transactions/withdrawals, notifications. *AS*: the seed loads in strict SQL mode with no error; only infrastructure tables (`jobs`, `failed_jobs`, `password_resets`) stay empty; **production Laravel accepts it** (a seeded user logs in, 200, valid token).
- **US2 (P1)** A scenario can switch setting branches with overlays: `full+sms-on`, `full+shipping-city`, `full+no-commission`, `full+verification-email`.
- **US3 (P1)** Integration and replay tests share **one MySQL container per run** (schema loaded once); every test class / scenario starts from a known state via Respawn + seed; DB classes are serialised (D17).

## Requirements
FR-001 `tests/Ewan.ContractTests/Seeds/full.sql` (documented header; test-only password; no production data). FR-002 overlays in `Seeds/overlays/`; `SeedLoader` composes `base+overlay+…`. FR-003 `SharedMySql` (harness): single container, schema once, `ResetAsync` = Respawn delete + seed. FR-004 integration and replay fixtures use it; collections serialise DB classes. FR-005 proof goldens recorded from production Laravel with seed `full` (client login S-026, countries S-016), stored as pending.

## Success criteria
SC-001 seed loads in strict mode; 76/79 tables populated. SC-002 Laravel login with a seeded user returns 200 and a token passing the JWT rule. SC-003 full suite uses one shared container per run and stays green. SC-004 every overlay resolves.

## Assumptions
Seeded values are representative, not exhaustive; route stories add scenario-specific rows in their own scenario setup or overlays.
