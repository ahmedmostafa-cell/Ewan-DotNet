# Quickstart: R-05

```
dotnet test --solution Ewan.sln --filter-trait "Category=R05"
cp .env.example .env   # fill placeholders
docker compose up -d --build && docker compose ps          # api: healthy
docker compose exec api dotnet /seeder/Ewan.Seeder.dll seed
docker compose down -v
```

## Red demos (§3)
- R1 accept a short `JwtSecret` → the unit and integration refusal facts fail.
- R2 `ready` ignores pending migrations → "an empty database is not ready" fails.
- R3 drop the `/storage` static files → the upload fetch answers 404.
