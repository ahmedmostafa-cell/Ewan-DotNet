# FE-39 — Delivery men (F-01)

New admin screen. Nothing existing changes. All routes need a dashboard token; staff without the key get 403, any
other token 401 (FE-37).

| Route | Key | Body / query | Answer |
|---|---|---|---|
| `GET dashboard/delivery_agents` | `delivery_agents.index` | `keyword` (name or phone contains), `is_active` (`1` / `0`), `page` | 200 paginated like every dashboard list: `data[]`, `links`, `meta` (10 per page), newest first |
| `GET dashboard/delivery_agents_without_pagination` | `delivery_agents.index` | — | 200 `data[]`: **active** delivery men only, by name (for the assign picker of F-02) |
| `GET dashboard/delivery_agents/{id}` | `delivery_agents.show` | — | 200 `data`; 404 unknown id |
| `POST dashboard/delivery_agents` | `delivery_agents.store` | `name` (required, ≤ 255), `phone_code` (required, digits, e.g. `966`), `phone` (required, the country's digit count: 9 for 966, 10 for 20), `is_active` (optional `1`/`0`, default `1`) | 200 `{data, status: "success", message: "added successfully"}`; 422 `errors.<field>` (a phone already used is `errors.phone`) |
| `PUT` / `PATCH dashboard/delivery_agents/{id}` | `delivery_agents.update` | any of the store fields; absent fields stay as they are | 200 `message: "update successfully"`; 422 / 404 |
| `DELETE dashboard/delivery_agents/{id}` | `delivery_agents.destroy` | — | 200 `{status: "success", messages}`; **422 `{status: "fail", messages}` when he has ever had an order or collected cash** — deactivate him instead (`is_active` 0) |

Item shape (`data` / `data[]`): `{id, name, phone_code, phone, is_active, orders_count, created_at}` (`created_at`
`Y-m-d`, `orders_count` = orders ever assigned to him).

**Vue Admin (`feature/ui-unified-shell`):**
1. Add a "Delivery men" page (side bar group Orders; the permission category is `delivery_agents`, so it appears in the
   side bar of roles that hold `delivery_agents.index`): list with search and an active filter, add/edit form, an
   active toggle (PATCH `is_active`), delete with the 422 `messages` shown on failure (as `Deleter.vue` does, FE-35).
2. The accountant role can open the list and a delivery man but not change them; hide the buttons when
   `get_my_control_permissions` lacks the key.
