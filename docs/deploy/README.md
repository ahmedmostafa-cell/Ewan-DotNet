# Deploying the Ewan API (R-05)

One container image (`Dockerfile`) serves the whole API. MySQL 8.0 and Redis 7 are separate services. Uploaded images
live on a volume mounted at `/data/storage`. Rev 4 retired Laravel: nothing runs beside it, and there is no gateway.

## What the image does on start
1. `docker/entrypoint.sh` maps `PORT` (Railway) to Kestrel.
2. It runs `dotnet Ewan.API.dll migrate`, which:
   - checks the settings below and refuses to start on a missing or weak value;
   - prints warnings for optional features that are off (push, SMS);
   - applies pending EF Core migrations. This is idempotent ("Schema up to date." when there is nothing to apply) and never seeds.
3. It starts the API. If step 2 fails, the container exits and the deploy fails visibly; it never serves a half-configured API.

Set `EWAN_MIGRATE_ON_START=false` only if another step applies the migrations.

**Health.** The consumer route `GET /health` stays Laravel's static `200 ok`. The container `HEALTHCHECK` runs
`dotnet Ewan.API.dll ready` every 30 s. It passes when the settings are valid, the database answers with no pending
migration, and Redis answers. No new HTTP route was added.

**Static files nginx used to serve.** `/storage/*` serves the public disk (`{StorageRoot}/public`), which holds uploaded
images. `/dashboardAssets/*` serves the placeholder and order-status images the responses link to (`src/Ewan.API/wwwroot`).

## Settings
| Variable (container) | compose `.env` | Required | Meaning |
|---|---|---|---|
| `ConnectionStrings__Ewan` | built from `MYSQL_*` | yes | MySQL connection string |
| `ConnectionStrings__Redis` | `redis:6379` | yes | Redis (token revocation, rate limits) |
| `Laravel__JwtSecret` | `JWT_SECRET` | yes, ≥ 32 chars | HMAC key of every app token. One per environment; changing it signs everybody out. |
| `Laravel__StorageRoot` | image default `/data/storage` | yes | Upload volume mount point |
| `Laravel__FilesystemDriver` | image default `public` | yes | `public` = uploads under `/storage/*` with `APP_URL` links |
| `Laravel__AppUrl` | `APP_URL` | yes (public driver) | Public base URL of the API, no trailing slash, e.g. `https://api.example.com` |
| `Laravel__AssetUrl` | `ASSET_URL` | no | Only for the `local` driver |
| `Laravel__TrustedProxies` | `TRUSTED_PROXIES` | no | `*` behind Railway's proxy, so the client IP and HTTPS scheme are read from forwarded headers |
| `Laravel__FirebaseCredentials` | `FIREBASE_CREDENTIALS` | no | Base64 of the Firebase service-account JSON; empty = no push |
| `Laravel__SmsToken` / `Laravel__SmsSource` | `SMS_TOKEN` / `SMS_SOURCE` | no | OurSMS; empty token = SMS fails unless SMS is switched off in settings |
| `ASPNETCORE_ENVIRONMENT` | `ASPNETCORE_ENVIRONMENT` | — | `Staging` on the dev server (the seeder may run); `Production` makes the seeder refuse |
| `EWAN_MIGRATE_ON_START` | same | — | `true` (default) |

Never commit a real value. `.env` is git-ignored, and the secret-scan tests fail on committed credentials.

## Local run (docker compose)
```bash
cp .env.example .env      # fill MYSQL_*, JWT_SECRET (e.g. `openssl rand -hex 24`), APP_URL=http://localhost:8080
docker compose up -d --build
docker compose ps         # api becomes "healthy" once `ready` passes
docker compose exec api dotnet /seeder/Ewan.Seeder.dll seed      # needs ASPNETCORE_ENVIRONMENT != Production
docker compose down       # add -v to drop the database and upload volumes
```
The seeder prints the demo accounts (superadmin, admin, accountant, provider, client) and their test-only password.

## Dev server on Railway (needs the owner's Railway access)
1. Create a project with three services: **MySQL** (Railway plugin, 8.x), **Redis** (plugin), and **api** (this repo, Dockerfile build).
2. On **api**, attach a **volume** at `/data/storage`.
3. Set the variables in the table above on **api**:
   - `ConnectionStrings__Ewan` from the MySQL plugin's host, port, database, user and password (`Server=…;Port=…;Database=…;User ID=…;Password=…`);
   - `ConnectionStrings__Redis` from the Redis plugin's `host:port,password=…`;
   - `ASPNETCORE_ENVIRONMENT=Staging`;
   - `Laravel__TrustedProxies=*`;
   - `Laravel__AppUrl` = the service's public domain.
4. Set the health check path to `/health`. Deploy health is also guarded by the migrate step: a bad setting or an unreachable database fails the deploy.
5. First deploy creates the schema. Seed once from the Railway shell: `dotnet /seeder/Ewan.Seeder.dll seed`. To start over: `reset --yes` (drops the whole database).
6. Point the apps at the API:
   - Flutter reads its base URL from Firebase RTDB at runtime;
   - Vue Admin and Vue Provider use their `.env` API URL (frontend team).

## Rollback
- **Code:** redeploy the previous successful Railway deployment (Deployments → Redeploy).
- **Migrations:** they are forward-only. A rollback to an image older than the newest migration still starts, but `ready` keeps passing only if the older model matches. For a schema rollback, restore the MySQL plugin's backup taken before the deploy. **Take a backup before every deploy that adds a migration** (`git diff --stat origin/main -- src/Ewan.Infrastructure/Data/Migrations`).

## Waiting on the owner
- Railway access to create the services and run the first deploy (rev 4 open item 4).
- Firebase service-account credentials (push) and the OurSMS token (SMS).
- Tap/Tabby/Tamara keys (F-06/F-07). Card payments are not verified with Tap today (escalation E1).
