# Plan: R-05

- `src/Ewan.API/Hosting/HostCommands.cs`: `Parse`, `SettingProblems`, `SettingWarnings`, `RunAsync` (`migrate`, `ready`); wired at the top of `Program.cs` (one-shot, no Kestrel).
- `src/Ewan.API/Hosting/StaticAssets.cs`: `UseLaravelStaticFiles` (wwwroot + `/storage` from `{StorageRoot}/public`), first in the pipeline as nginx was.
- `src/Ewan.API/wwwroot/dashboardAssets/...`: 9 files copied from Laravel `origin/release` `public/dashboardAssets`.
- `Dockerfile` (seeder publish, storage dir, env defaults, `HEALTHCHECK`), `docker/entrypoint.sh` (migrate then exec), `docker-compose.yml` (settings + volumes), `.env.example`.
- Tests: `HostCommandsTests` (unit), `DeploymentCommandTests` (Testcontainers MySQL + Redis, static files).
- `docs/deploy/README.md` runbook.
