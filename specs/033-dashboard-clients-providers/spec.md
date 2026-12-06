# Feature Specification: Dashboard clients and providers (S-033)
**Branch**: `p17-dashboard-people` · **Created**: 2026-12-06 · **Input**: route manifest S-033 (16 routes), analysis `04-api-dashboard.md` (Clients, Providers).

## Context & ground-check (Laravel origin/release)
- `ClientController`:
  - `index`: clients `whereHas('profile')` with filters `country_id` (profile), `keyword` (grouped LIKE on full_name/email/phone), `start_date`+`end_date` (whereBetween created_at) and `status` active/not_active. `latest()->paginate()` (15). SimpleClientResource; `status` before `message`.
  - `getClientsWithoutPagination`: every client, latest.
  - `show`: findOrFail among clients; ClientResource.
  - `store` / `update` (ClientRequest):
    - `getValidatorInstance` normalises the phone and builds `profile_date` from lat/lng/location_description/country_id, **null when not sent**.
    - `User::create/update($request->safe()->except(['avatar','profile_date']))`; profile create / updateOrCreate; wallet on store.
    - A caught exception answers 422 `{"status":"fail","data":null,"messages":…}`.
  - `destroy`: soft delete (`messages` key).
- `ProviderController`:
  - `index`: providers `whereHas('provider')` with store `country_id`/`city_id` plus the same filters; SimpleProviderResource (= SimpleClientResource shape).
  - `getProvidersWithoutPagination`, `destroy` (soft).
  - `delete_provider_category(user_id, category_id)`: removes a `provider_categories` (parent) link. 422 when there is none; 500 when the user is missing.
  - `show` / `store` / `update` use ProviderResource, which nests `SimpleProductResource::collection(providerProducts)`.
  - `providerOrders` / `clientOrders` print the provider/client app OrderResource; `products` prints the provider app SimpleProductResource.
- **.NET (exists vs missing)**:
  - Exists: users (profile fields on `users`), providers, `provider_categories` (one table, S-028 decision 4), wallets, orders (counts), `CategoryEndpoints.SimpleUser` (= SimpleClientResource, S-030), phone/password/avatar helpers.
  - Missing: the routes.
- **Scope: extend-only** (no migration).

## Clarifications (self-answered, loop policy — owner may revisit)
- Q: Six routes print resources owned by later stories (order resources: S-044 client, S-045 provider; provider product resources: S-034). → **Decision 1:** `client_orders` moves to S-044, `provider_orders` to S-045, and `provider_products` plus provider `show`/`store`/`update` (ProviderResource nests products) to S-034. Route manifest and matrix owners are updated; S-033 delivers the other 10 routes. (Same approach as S-021 sliders.)
- Q: A client update without `country_id`/`lat`/`lng`/`location_description` nulls them (profile_date is rebuilt from the request). → **Decision 2:** an update keeps the location fields it does not send; a sent value (including empty) is written.
- Q: `except(['avatar'])` drops the uploaded avatar on store and update. → **Decision 3:** the uploaded avatar is stored (the replaced file is deleted, as on the other profile routes).
- Q: delete. → Soft delete (S-027/S-030 precedent).
- Q: `delete_provider_category` on the one-table schema. → A parent link is a root-category row of the account (S-028 decision 4); chosen sub-categories are untouched.

## Requirements
- FR-001: The 10 routes match Laravel's statuses, envelopes, resources, filters and messages.
- FR-002: Decisions 1–3.

## Success criteria
- SC-001: S-033 goldens (recorded from Laravel) and every earlier replay pass.
- SC-002: The coverage gate is at 100%.
- SC-003: Red demos prove decisions 2–3, the filters and the parent-only category delete.
