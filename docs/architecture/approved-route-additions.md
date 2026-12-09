# Approved route additions (design D23)

Routes .NET may serve that Laravel's `route:list` does not contain. Each needs a design reference. The route-table gate
(`Ewan.ContractTests.Traceability.RouteTableGateTests`) reads the table below.

| Method | Path | Owner | Reason |
|---|---|---|---|
| GET | `/health` | S-001 | Railway health check (served by nginx in Laravel's image, not a Laravel route) |
| GET | `/api/v2/client/products/{id}` | S-039 | Flutter `release` builds call it; no Laravel branch ever defined it (404 today) — alias of the v1 product details (analysis 10 §0) |
| POST | `/api/contributor/fcm_update` | S-027 | Flutter `release` posts its refreshed push token here at start-up (`lib/config/firebase_notifications.dart:38`); no Laravel branch defines it (silent 404, analysis 10 §0 (b), FN-2) — records `type` + `device_token` for the Bearer account like login does; QC F122, Q-03 |
