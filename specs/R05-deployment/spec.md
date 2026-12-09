# Feature Specification: R-05 — deployment

**Story:** R-05 (rev 4 §3; replaces S-013 combined image + gateway, S-015 production qualification and S-056 decommission) · **Branch:** `p41-deployment` · **Scope:** hybrid (extends the S-001 image/compose; no migration)

Rev 4: "Docker image + compose for the dev server; health/readiness; environment configuration. Needs Railway access
only when we deploy." Laravel is retired, so there is no gateway, nothing runs beside the API, and nothing is decommissioned.

## Ground check (exists vs missing)
| Item | Before | After |
|---|---|---|
| Multi-stage `Dockerfile`, non-root, `PORT` → Kestrel (S-001) | exists | kept; seeder published to `/seeder`; `/data/storage` volume dir; `HEALTHCHECK` |
| `docker-compose.yml` api + MySQL + Redis | exists, only DB/Redis wiring | every `Laravel:*` setting from `.env`; named volumes for uploads and MySQL |
| Migrations applied on deploy | **missing** (only the seeder migrated) | `migrate` command before Kestrel |
| Settings validation | **missing**: an empty `JwtSecret` or connection string failed at first use | `migrate`/`ready` refuse with the setting's name |
| Readiness | static `/health` only | container `HEALTHCHECK` = `ready` (DB, pending migrations, Redis) |
| Uploaded images reachable | **missing**: Laravel's nginx served `public/storage`; .NET served nothing at `/storage/*` | static files at `/storage/*` from `{StorageRoot}/public` |
| `dashboardAssets` placeholders linked by responses | **missing** (nginx served Laravel's `public/`) | the 9 files the API links to, in `wwwroot` |
| Seeding a dev server | only `dotnet run` from a checkout | `dotnet /seeder/Ewan.Seeder.dll seed` in the container |
| Runbook | missing | `docs/deploy/README.md` |

## Clarifications (self-answered, loop policy — owner may revisit)
- **D1 Migrations on deploy:** the entrypoint runs `dotnet Ewan.API.dll migrate` before `exec`ing the web host. It uses the app's own DI and configuration, so there is no second toolchain (EF bundle) or second connection setting. `MigrateAsync` is idempotent and holds EF's migration lock. A failure exits non-zero, so the deploy fails visibly. `EWAN_MIGRATE_ON_START=false` opts out. It never seeds.
- **D2 Settings refused, not guessed:** missing database/Redis connection, a `JwtSecret` under 32 characters (it signs every token), no `StorageRoot`, an unknown `FilesystemDriver`, or no `AppUrl` with the public driver. Firebase and SMS are optional, so their absence is a warning.
- **D3 Readiness without a new route:** the consumer `/health` stays Laravel's static answer. Readiness is the container `HEALTHCHECK` running `ready`. No new HTTP route, so the route-table gate (D23) is unchanged.
- **D4 Storage:** the image defaults to `FilesystemDriver=public` and `StorageRoot=/data/storage` (a volume). Uploads are written under `public/` and linked as `APP_URL/storage/...`, which the API itself now serves. With the `local` driver, files land in `storage/app`, outside Laravel's `public/storage` link (`storage/app/public`), so their `asset('storage/...')` URLs would not resolve. That is why the deployment uses `public`.
- **D5 Static placeholders:** only the files the .NET responses link to are shipped (order-status icons, avatar, banner, logo). Two paths Laravel's responses also linked to never existed in Laravel's `public/` (`global/images/cover/consult-cover2.jpg`, `images/cover/cover_sm.png`). They stay 404, as before.
- **D6 Dev-server environment:** `ASPNETCORE_ENVIRONMENT=Staging` (the API has no environment-dependent behaviour, and the seeder refuses only `Production`).
- **D7 Railway itself is not touched:** the runbook lists the steps; deploying needs the owner's access.

## Requirements
- FR-1 the image migrates, validates settings, serves, and reports health; compose runs it with every setting from `.env`.
- FR-2 uploads persist on a volume and are served at their `APP_URL/storage/...` links.
- FR-3 tests (Trait R05) and an evidence run (image → compose → seed → login → upload → fetch → recreate → teardown).
- FR-4 runbook with the env table, first deploy, seeding, rollback, and owner prerequisites.
