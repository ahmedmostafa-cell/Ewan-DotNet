# Deep review: R-05 deployment (self-review, loop policy)

Scope read: `HostCommands.cs`, `StaticAssets.cs`, `Program.cs`, `Dockerfile`, `docker/entrypoint.sh`, `docker-compose.yml`, `.env.example`, `docs/deploy/README.md`, tests, evidence. Cross-checked `DependencyInjection.cs` (every config key), `LocalPublicDisk` (URL rules), `SeedGuard`, the asset paths the API links to.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Uploaded images were unreachable: Laravel's nginx served `public/storage`; the .NET host served nothing at `/storage/*`. Every avatar, product and slider image link would 404 after the switch. | `/storage/*` served from `{StorageRoot}/public`; the deploy uses the `public` driver; evidence 03/04 fetch an upload before and after a container recreate. |
| 2 | HIGH | No step applied migrations on deploy; a fresh dev server would have had no schema. | `migrate` before Kestrel; idempotent (evidence 02). |
| 3 | MEDIUM | An empty `JwtSecret` or connection string failed at first use, not at start. | Refused by `migrate`/`ready` with the setting's name; container exits. |
| 4 | MEDIUM | Placeholder and order-status images (`/dashboardAssets/*`) were 404. | The 9 linked files are shipped in `wwwroot`. Two links that never existed in Laravel stay 404 (noted). |
| 5 | LOW | `HEALTHCHECK` builds the full host every 30 s (~1–2 s CPU). | Acceptable for one dev-server container; interval documented. |
| 6 | LOW | Migrations are forward-only; a code rollback past a migration needs a DB backup. | Runbook: back up before every deploy that adds a migration. |
| 7 | INFO | `TrustedProxies=*` behind Railway lets the API read the client IP and scheme from forwarded headers. | Documented in the runbook; the owner confirms when deploying. |
