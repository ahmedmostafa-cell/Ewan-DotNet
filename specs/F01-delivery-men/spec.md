# Feature Specification: F-01 — delivery men (admin CRUD)

**Story:** F-01 · **Branch:** `f01-delivery-men` (from main 6adff60) · **Scope:** extend-only (table exists), no
migration · **Input:** rev 4 §3 (F-01 "Delivery men: admin CRUD"), R-01 design (`delivery_agents`: name, phone, active —
no login, no app), owner voice notes 2026-12-04 ("admin CRUD delivery men; no live tracking, no courier app"); owner
delegation 2026-12-09.

## Ground check (exists vs missing)
.NET at 6adff60; Laravel never had delivery men (its `driver` scaffold is dead code, analysis 02); consumers: Vue Admin
`feature/ui-unified-shell` (55cb22a) has no delivery-men screen; Flutter and Vue Provider do not touch them.

| Item | Exists | Missing |
|---|---|---|
| Table `delivery_agents` | `DeliveryAgent` (name, phone_code, phone, is_active, timestamps; no soft delete), unique index on `phone`, FKs from `orders.delivery_agent_id` and `cash_collections.delivery_agent_id` (`AppDbContext.cs:368-377,404,469`) | — |
| Seed data | `SimulationSeeder` creates agents (last one inactive) and assigns some delivered orders | — |
| Data access | `IAppDb` has `CashCollections`, not `DeliveryAgents` | `IAppDb.DeliveryAgents` |
| Routes | — | list, show, store, update, destroy |
| Permissions | catalog = Laravel dashboard routes only (`dashboard-permissions.json`, generated) | keys `delivery_agents.*`, side-bar category |
| Route-table gate | `docs/architecture/approved-route-additions.md` | rows for the new routes |
| Front end | — | admin screen (FE-39) |

Classification: extend-only (new routes on an existing table). No consumer contract changes.

## Clarifications (self-answered under the owner's delegation, 2026-12-09)
- **Decision 1 (routes):** Laravel-style dashboard resource `/api/dashboard/delivery_agents` (`GET` list, `POST` store,
  `GET /{delivery_agent}` show, `PUT|PATCH /{delivery_agent}` update, `DELETE /{delivery_agent}` destroy) plus
  `GET /api/dashboard/delivery_agents_without_pagination` (active agents, for the F-02 assign picker), the same pattern
  as cities. Response envelopes follow the house dashboard resources (`data/status/message`, paginator with
  `links`/`meta`, 10 per page) so the admin front end reuses its list/form components.
- **Decision 2 (fields):** `name` required string ≤ 255; `phone_code` required digits 1–5; `phone` required, numeric,
  the country's digit rule (`PhoneDigits.ByCountryLimitAsync`, Q-01), unique among delivery men (plain unique index on `phone`);
  `is_active` optional boolean (default true on store, unchanged on update when absent). Printed: `id, name, phone_code,
  phone, is_active, orders_count` (orders assigned, all statuses), `created_at` (`Y-m-d`).
- **Decision 3 (list filters):** `keyword` (name or phone contains), `is_active` (`0`/`1`), newest first.
- **Decision 4 (delete):** a delivery man who has ever been assigned an order or recorded on a cash collection is
  refused (422 house `fail` body, like in-use deletes since S-016) — history must keep its courier; deactivate instead.
  Otherwise the row is deleted (nothing references it; the table has no soft delete and the phone becomes free).
- **Decision 5 (permissions):** new catalog keys `delivery_agents.index|store|show|update|destroy`, gated like every
  dashboard route; the list-without-pagination uses `delivery_agents.index`. Catalog entries come from the generator's
  new "approved additions" list (not the Laravel manifest). Side bar: category "Delivery men" under the Orders label.
  Seeded grants: superadmin and admin everything, accountant `index`/`show` (F-04 statements filter by courier).
  Existing databases get the permission rows from the seeder only (the dev server reseeds; no production yet — R-05).
- **Decision 6 (deactivation):** an inactive delivery man stays listed (with `is_active` false) and keeps his history;
  F-02 refuses assigning orders to him. F-01 only stores the flag.

## Requirements
- FR-001 Five resource routes + the active list, behind `MapDashboard().RequireLaravelAuth()` and the catalog gate.
- FR-002 Validation per decision 2 with Laravel's message format (`LaravelValidator`), en/ar attribute names.
- FR-003 Delete refused while history exists (decision 4); row deleted otherwise.
- FR-004 Permission catalog, seeder labels/titles/grants, approved route additions, traceability rows.
- FR-005 FE-39 handoff for the admin screen.

## Success criteria
- SC-001 Integration tests cover every route, each validation rule, the refused delete and the permission gate (403
  without the key, 200 with it).
- SC-002 Route-table gate, traceability matrix and open-points register stay green.
