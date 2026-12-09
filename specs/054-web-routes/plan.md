# Plan: S-054

- `Endpoints/Web/WebEndpoints.cs` (`MapWebRoutes`): `/test` written directly (Laravel's `charset=UTF-8`), the 11 retired routes mapped to `LaravelErrors.ForStatus(404)`.
- Harness: the recorder and the .NET replay target no longer follow redirects, so a redirect is recorded and compared as answered (status + `Location`).
- Golden `S-054/web/test`; `WebEndpointTests` (Trait S054).
