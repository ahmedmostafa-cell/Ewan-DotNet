# Deep review: G-09 post-G-08 follow-ups

Read every changed file (`git diff main`): handler, wallet endpoints, `StorageImport`, `HostCommands`, `Program.cs`, tests, e2e specs, register, deltas, docs.

| # | Severity | Finding | Outcome |
|---|---|---|---|
| 1 | — | Unknown store: same 422 body as a missing link; the success and missing-link paths are untouched (S033 test). | Correct as built |
| 2 | — | `order` adds no query (the id is on the movement); the dashboard key keeps its place; client/provider key placed after `type`. | Correct as built |
| 3 | — | `import-storage` needs only `StorageRoot`; it does not touch the database or the settings check of `migrate`/`ready`. | Correct as built |
| 4 | Low | `order` carries only the id (no status/total): the front-end asked for "at least its id"; the order details route gives the rest. | Accepted (decision 2) |
| 5 | Low | The first full e2e run failed AD-FN-01 once (Orders table not visible within 15 s, first admin test after sign-in, cold Vite compile); 3× re-run and a second full run green. Same symptom as watch item E2E-04. | Watch only |

No CRITICAL / HIGH / MEDIUM findings.
