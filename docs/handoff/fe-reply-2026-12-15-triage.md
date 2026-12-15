# Front-end messages (2026-12-15): backend triage

Source: the front-end dev's messages of 2026-12-15 (demo package, dashboards complete, merge order) and the owner's two
notes (D15 answer from the Flutter code, ban message spacing). Each point was re-checked against `main` @ 68d38ba.
Decisions follow the owner's standing rule (decide by recommendation, record the reason).

| # | Verified in code | Decision | Where |
|---|---|---|---|
| D15 → 422 | `ProviderOrderEndpoints.ChangeStatus` answers 200 `fail` (G-05 decision 2); the owner confirmed the Flutter app is client-only and never calls `provider/change_status` | **Accept.** 422, same body. Closes `G05-D15-422` | G-08 decision 1 |
| Ban message spacing | `ar.json` `api.auth.account_banned_by_admin` = «…بسبب:ban_reason» (no space; «الإدارى» typo) | **Accept.** «الحساب محظور من الإدارة بسبب: :ban_reason» | G-08 decision 2 |
| Cash order returns | `ReturnHandlers.AcceptAsync` skips the credit for `cash` (Laravel credited card/wallet only); the sale is still reversed | **Credit the client's wallet** with the line's credited price | G-08 decision 3 |
| F515 screens | Home uses `statistics`; withdrawals and ratings lists show everything; the provider form cannot drop a main category | **One action:** remove a main category (`delete_provider_category`) on the provider edit form; no new screens | G-08 decision 4, FE-54 |
| Demo server | Drive package checked: dump imports into MySQL 8.0, `migrate` → "Schema up to date" | **Railway** (owner's account, `docs/deploy/README.md`), `main` after G-08, files via the Drive link; change dashboard passwords before sharing | G-08 decision 5 |
| Merge order | Admin #38, #40–#61 and Provider #44–#52, #54 merged into `feature/dotnet-integration` in order (merge commits, branches deleted, each next PR retargeted first); integration tips equal the built branch tips (`npm run build` exit 0) | Done. Admin #39 and Provider #53 (→ `main`) are approved; `main` accepts pushes from admins only, so the owner merges them | — |
| C10 | Waited on Admin PR #38, now merged | The front-end can apply the e2e change in FE-50 §C10 | — |
| Images | Products, categories, stores done by the front-end; sliders, content pages, returns, ratings, certificates have no files | Content from the owner; no code change | — |

## Stories

| Story | Scope | Priority |
|---|---|---|
| G-08 | D15 422, ban message, cash return credit, F515 answer — `specs/G08-reply-followups/`, FE-54 | Medium (money); final story of the G phase |
