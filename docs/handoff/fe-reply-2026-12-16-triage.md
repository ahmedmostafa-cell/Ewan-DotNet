# Front-end message (2026-12-16): backend triage

Source: the front-end dev's message of 2026-12-16 and ticket E18 (`Front end reply/E18-post-g08-followups.md`). Each point
was re-checked against `main` @ 0107fed. Decisions follow the owner's standing rule (decide by recommendation, record the reason).

| # | Verified in code | Decision | Where |
|---|---|---|---|
| E18-1 unknown store → 500 | `DeleteProviderCategory` throws for an unknown account (Laravel parity) | **Accept.** 422 `fail`, same body as a missing link | G-09 decision 1 |
| E18-2 `order: null` | Dashboard resource hard-codes null (as Laravel); client/provider resources have no order key at all (the message said they print null: they print nothing) | **Accept.** `order` = `{"id"}` or null on all three resources (no order code exists) | G-09 decision 2 |
| E18-3 C10 e2e | AD-FN-11 waits for the 403 response and expects `/402`; three `test.fail` marks | **Applied here** | G-09 decision 4 |
| Demo uploads | Runtime image cannot unzip; Railway volume only reachable from the service shell | **`import-storage` command** + deploy guide step; `APP_URL` = public Railway URL | G-09 decision 3 |
| Admin #62, Provider #55 | Read and built | **Merged** into `feature/dotnet-integration` | G-09 decision 6 |
| Re-test of G-08 | D15 422, ban message, cash return credit 40.25, delete_provider_category 200/422 confirmed by the front-end | Nothing to do | — |

## Stories

| Story | Scope | Priority |
|---|---|---|
| G-09 | E18 items 1–3, storage import, PR merges — `specs/G09-post-g08-followups/`, FE-55 | Low; final story of the G phase |
