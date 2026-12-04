# Approved route additions (design D23)

Routes .NET may serve that Laravel's `route:list` does not contain. Each needs a design reference. The route-table gate
(`Ewan.ContractTests.Traceability.RouteTableGateTests`) reads the table below.

| Method | Path | Owner | Reason |
|---|---|---|---|
| GET | `/health` | S-001 | Railway health check (served by nginx in Laravel's image, not a Laravel route) |
| GET | `/api/v2/client/products/{id}` | S-039 | Flutter `release` builds call it; no Laravel branch ever defined it (404 today) — alias of the v1 product details (analysis 10 §0) |
