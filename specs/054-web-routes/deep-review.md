# Deep review: S-054 web routes (self-review, loop policy)

Scope read: `WebEndpoints.cs`, `Program.cs`, `LaravelTarget.cs` / `DotNetTarget.cs` (redirects), `WebEndpointTests.cs`, golden `S-054/web/test`, matrix rows. Laravel: `routes/web.php`, the three auth controllers and their traits, `BroadcastServiceProvider`, `routes/channels.php`, `config/broadcasting.php`, a recorded probe of all 12 routes (and their `/ar`, `/en` forms).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | The recorder and the replay target followed redirects, so a Laravel redirect to its `APP_URL` crashed the recorder (and could never be compared). | Both stop following redirects; status and `Location` are compared as answered. The full contract suite (112) replays unchanged. |
| 2 | MEDIUM | The 11 Blade-admin routes are dead in Laravel (302 into missing views → 500; POSTs 419; `broadcasting/auth` an empty 200 for a `null` driver, channels from another project) and offer a session-cookie login nobody uses. | Retired with Laravel's "page not found" (decision 2); FE-30. |
| 3 | LOW | `Results.Content` lower-cases `charset=UTF-8`; the golden compares `Content-Type`. | `/test` writes its response directly. |
| 4 | INFO | A wrong verb on `/test` (Laravel: its 404 page) answers ASP.NET's 405 here. | Not a Laravel route; no app sends it. Noted. |

Red demos R1–R4 (`evidence/red/`): each mutation fails its target test; sources restored.
