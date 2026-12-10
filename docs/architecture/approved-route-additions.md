# Approved route additions (design D23)

Routes .NET may serve that Laravel's `route:list` does not contain. Each needs a design reference. The route-table gate
(`Ewan.ContractTests.Traceability.RouteTableGateTests`) reads the table below.

| Method | Path | Owner | Reason |
|---|---|---|---|
| GET | `/health` | S-001 | Railway health check (served by nginx in Laravel's image, not a Laravel route) |
| GET | `/api/v2/client/products/{id}` | S-039 | Flutter `release` builds call it; no Laravel branch ever defined it (404 today) — alias of the v1 product details (analysis 10 §0) |
| POST | `/api/contributor/fcm_update` | S-027 | Flutter `release` posts its refreshed push token here at start-up (`lib/config/firebase_notifications.dart:38`); no Laravel branch defines it (silent 404, analysis 10 §0 (b), FN-2) — records `type` + `device_token` for the Bearer account like login does; QC F122, Q-03 |
| POST | `/api/client/charge/check` | S-049 | QC F129, Q-04: the app charges the card before `client/charge` validates the top-up limits (charged but not credited). Checks `amount` with `charge`'s own rule and messages before Tap's payment sheet opens; answers the limits (FE-36) |
| POST | `/api/provider/charge/check` | S-049 | Same check for the provider wallet top-up (QC F129, Q-04; FE-36) |
| GET | `/api/dashboard/delivery_agents` | F-01 | Rev 4 §3 F-01 (delivery men admin CRUD; Laravel never had them): list, `keyword` / `is_active` filters, 10 per page; key `delivery_agents.index` (FE-39) |
| POST | `/api/dashboard/delivery_agents` | F-01 | Add a delivery man (`delivery_agents.store`, FE-39) |
| GET | `/api/dashboard/delivery_agents_without_pagination` | F-01 | Active delivery men for the F-02 assign picker (`delivery_agents.index`, FE-39) |
| GET | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Show one (`delivery_agents.show`, FE-39) |
| PUT | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Update (`delivery_agents.update`, FE-39) |
| PATCH | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Update (`delivery_agents.update`, FE-39) |
| DELETE | `/api/dashboard/delivery_agents/{delivery_agent}` | F-01 | Delete one without history, else 422 (`delivery_agents.destroy`, FE-39) |
