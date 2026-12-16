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
| `Laravel__AuthenticatedRateLimit` | `AUTHENTICATED_RATE_LIMIT` | no | Requests per minute per signed-in user (default `240`; E-01, finding E2E-01). Requests counted per client IP (public routes, sign-in) stay at 60. Over the limit the API answers 403 as before |
| `Laravel__TrustedProxies` | `TRUSTED_PROXIES` | no | `*` behind Railway's proxy, so the client IP and HTTPS scheme are read from forwarded headers |
| `Laravel__FirebaseCredentials` | `FIREBASE_CREDENTIALS` | no | Base64 of the Firebase service-account JSON; empty = no push |
| `Laravel__SmsToken` / `Laravel__SmsSource` | `SMS_TOKEN` / `SMS_SOURCE` | no | OurSMS; empty token = SMS fails unless SMS is switched off in settings |
| `Tap__SecretKey` | `TAP_SECRET_KEY` | no | Tap secret API key. Set = every card payment (`is_payment`) and wallet top-up (`charge`) is checked with Tap (`GET /v2/charges/{id}`: captured, same amount and currency, id unused) and refused otherwise; empty = trusted and flagged `needs_review` (QC F114 / E1, Q-04). See **Tap payment verification** below before setting it |
| `Tap__Currency` / `Tap__BaseUrl` / `Tap__TimeoutSeconds` | — | no | Defaults `SAR` (the app's charge currency), `https://api.tap.company/v2/`, `10` |
| `Tabby__SecretKey` | — | no | Tabby secret key. Empty = Tabby is not offered (checkout refuses `pay_type=tabby`). See **Tabby** below (F-06, BA-05) |
| `Tabby__MerchantCode` / `Tabby__WebhookSecret` / `Tabby__WebhookHeader` | — | with the key | Merchant code from Tabby; the webhook secret and the header name (default `X-Tabby-Secret`) registered with Tabby's webhook |
| `Tabby__SuccessUrl` / `Tabby__CancelUrl` / `Tabby__FailureUrl` | — | no | Pages Tabby returns the buyer to (defaults `https://ewan.sa/payments/tabby/{success,cancel,failure}`); the app's web view watches them (FE-44) |
| `Tabby__BaseUrl` / `Tabby__Currency` / `Tabby__TimeoutSeconds` | — | no | Defaults `https://api.tabby.ai/api/v2/`, `SAR`, 10 |
| `Tamara__ApiToken` | — | no | Tamara API token. Empty = Tamara is not offered (checkout refuses `pay_type=tamara`). See **Tamara** below (F-07, BA-06) |
| `Tamara__NotificationKey` / `Tamara__NotificationUrl` | — | with the token | The key Tamara signs notifications with (HS256) and the API's `https://<api>/api/webhooks/tamara` |
| `Tamara__SuccessUrl` / `Tamara__CancelUrl` / `Tamara__FailureUrl` | — | no | Defaults `https://ewan.sa/payments/tamara/{success,cancel,failure}`; the app's web view watches them (FE-45) |
| `Tamara__BaseUrl` / `Tamara__Currency` / `Tamara__CountryCode` / `Tamara__Instalments` / `Tamara__TimeoutSeconds` | — | no | Defaults `https://api.tamara.co/` (sandbox `https://api-sandbox.tamara.co/`), `SAR`, `SA`, 3, 10 |
| `Payments__RefundIntervalSeconds` | — | no | How often Tabby/Tamara refunds are sent (default 60; 0 = worker off) |
| `Laravel__JwtTtlMinutes` | `JWT_TTL_MINUTES` | no | Token lifetime in minutes, default `43200` (30 days). Tokens carry `exp`; tokens Laravel issued (no `exp`) expire this long after their `iat`, so the first deploy signs out sessions older than this (escalation E7, Q-05) |
| `Otp__ExposeCodes` | `OTP_EXPOSE_CODES` | no | `true` = verification and reset codes appear in `dev_message` / `data.code`; default `true` everywhere but `Production`, where codes reach users **only by SMS** (escalation E5, Q-05). See **Codes and SMS** below |
| `Otp__FixedCode` | — | no | Development only (`appsettings.Development.json`: `1111`): every code is this one. Ignored in `Production` |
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
6. **Demo package instead of the seed** (G-09): import the SQL dump into the MySQL service (no `seed`), then restore
   the uploads into the volume from the Railway shell of **api**:
   `dotnet Ewan.API.dll import-storage <URL or path of ewan-storage.zip>`. It unpacks into `/data/storage/public`
   (a leading `storage/app/public/`, `app/public/` or `public/` is dropped, existing files are overwritten, an entry that
   would land outside the disk refuses the whole archive) and prints `Imported N file(s)`. The URL must download the
   zip itself: for Google Drive use `https://drive.google.com/uc?export=download&confirm=t&id=<file id>` (a viewer
   page is reported as "not a zip"). `Laravel__AppUrl` must be the service's **public** URL (`https://….up.railway.app`),
   because image links are built from it. Check: `GET <AppUrl>/storage/<an image path from the dump>` answers 200.
7. Point the apps at the API:
   - Flutter reads its base URL from Firebase RTDB at runtime;
   - Vue Admin and Vue Provider use their `.env` API URL (frontend team).

## Tap payment verification (Q-04, owner action BA-04)
The key is the owner's and is never committed. Until it is set, card payments and top-ups behave as before (trusted,
`payments.needs_review = 1`, a warning in the log per payment).

1. **First** ship the app change in `frontend-handoff/FE-36-money-correctness.md`: the `release` app sends the payment
   SDK's `source_id` (not a charge id), which Tap cannot look up — with the key set, every card payment would be refused.
2. Use a **new** secret key from the Tap dashboard (the keys built into the current app must be treated as exposed — FE-36
   item 3). Live key on the production service only; a test key (`sk_test_…`) on the dev server together with a sandbox app.
3. On Railway, service **api** → Variables: set `Tap__SecretKey` to that key and redeploy. Nothing else changes.
4. Check: one real top-up of 1 SAR is credited and its `payments` row has `needs_review = 0` and `gateway_response` filled;
   a `transaction_id` Tap does not know answers 422 `fail` and credits nothing (log: "is not a captured charge").
5. To switch verification off again, remove the variable and redeploy.

Money Tap took but the API refused (another amount or currency, a top-up outside the limits, a capture for an order that
was already paid) is kept as a `payments` row with `scope = 'unallocated'`, `needs_review = 1`, for the accountant to refund.

## Tabby (F-06, owner action BA-05)
Built and proved against a fake Tabby; going live is configuration only. The keys are the owner's and never committed.

1. Ship the app part first (`frontend-handoff/FE-44-tabby.md`): without it nobody can choose Tabby.
2. In the Tabby merchant dashboard (sandbox first): copy the secret key and merchant code; register the webhook
   `https://<api>/api/webhooks/tabby` with a header named `X-Tabby-Secret` (or your `Tabby__WebhookHeader`) carrying a
   long random value.
3. On Railway, service **api** → Variables: `Tabby__SecretKey`, `Tabby__MerchantCode`, `Tabby__WebhookSecret`; redeploy.
4. Check in the sandbox: a Tabby checkout opens Tabby's page; after approval the order is `paid` and its `payments` row
   (method `tabby`) is `captured`; cancelling it writes a `refunds` row `requested` that turns `succeeded` within a minute.
5. A refund Tabby refuses (`failed`) notifies every staff account; handle it from the Tabby dashboard.
6. The refund worker runs inside the API: keep **one** API instance (or set `Payments__RefundIntervalSeconds=0` on all
   but one), so a refund is never sent twice.

The request and answer shapes follow Tabby's public API v2; if the sandbox differs, the only file to change is
`src/Ewan.Infrastructure/Payments/TabbyGateway.cs`.

## Tamara (F-07, owner action BA-06)
Same flow as Tabby (one shared code path); going live is configuration only. The keys are the owner's and never committed.

1. Ship the app part first (`frontend-handoff/FE-45-tamara.md`).
2. In the Tamara partner portal (sandbox first, `Tamara__BaseUrl=https://api-sandbox.tamara.co/`): copy the API token and
   the notification key; the notification URL is `https://<api>/api/webhooks/tamara`.
3. On Railway, service **api** → Variables: `Tamara__ApiToken`, `Tamara__NotificationKey`, `Tamara__NotificationUrl`; redeploy.
4. Check in the sandbox: a Tamara checkout opens Tamara's page; once approved the API authorises and captures it (order
   `paid`, `payments` row method `tamara` `captured`); cancelling it writes a `requested` refund that turns `succeeded`.
5. Refused refunds (`failed`) notify every staff account; handle them in the Tamara portal.

All request/answer shapes live in `src/Ewan.Infrastructure/Payments/TamaraGateway.cs`.

## Codes and SMS (Q-05, escalation E5)

Every verification and reset code is random (1111–9999) and the code stored is the code sent. In `Production` the
answers no longer carry it (`dev_message` / `data.code` are `null`), so **SMS must be working before go-live**: set
`Laravel__SmsToken` and keep the dashboard setting `use_sms_service` on. On the dev server (`Staging`) codes are still
shown, so testers can sign up without a phone; set `Otp__ExposeCodes=false` there to rehearse production.

## Rollback
- **Code:** redeploy the previous successful Railway deployment (Deployments → Redeploy).
- **Migrations:** they are forward-only. A rollback to an image older than the newest migration still starts, but `ready` keeps passing only if the older model matches. For a schema rollback, restore the MySQL plugin's backup taken before the deploy. **Take a backup before every deploy that adds a migration** (`git diff --stat origin/main -- src/Ewan.Infrastructure/Data/Migrations`).

## Before go-live
- **Pending revisions from before G-01** (`docs/open-points.md` G01-GL): a provider edit made before G-01 that is still
  pending holds only its new photos, and approving it replaces the product's photos. Before switching traffic, list them
  (`SELECT id, revision_of_product_id, created_at FROM products WHERE revision_of_product_id IS NOT NULL AND verification_status = 'pending' AND deleted_at IS NULL`)
  and have the admin reject them with a "please submit again" reason, or check their photos before approving.
- **Recommended follow-up** (G01-P1): upload names are `<unix seconds>___file_<client name>` as in Laravel, so two files
  with the same client name uploaded in the same second overwrite each other. A unique suffix in `LaravelUploads` fixes it.

## Waiting on the owner
- Railway access to create the services and run the first deploy (rev 4 open item 4).
- Firebase service-account credentials (push) and the OurSMS token (SMS).
- SMS (OurSMS token) before production: from Q-05 codes reach users only by SMS in `Production` (**Codes and SMS**).
- Tap secret key for payment verification: the slot `Tap__SecretKey` exists (Q-04); set it as in **Tap payment verification** once FE-36 has shipped.
- Tabby keys: the slots exist (F-06); set them as in **Tabby** once FE-44 has shipped.
- Tamara keys: the slots exist (F-07); set them as in **Tamara** once FE-45 has shipped.
