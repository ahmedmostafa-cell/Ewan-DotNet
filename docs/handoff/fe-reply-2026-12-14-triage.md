# Front-end reply (2026-12-14): backend triage

Source: the front-end dev's second reply — two new tickets (`B9-client-ban.md`, `C17-seed-order-limit-and-rating-titles.md`)
and the status of the first batch. Each ticket was re-checked against `main` @ `554bdc2`. Decisions follow the owner's
standing rule (decide by recommendation, record the reason).

## New tickets

| # | Verified in code | Decision | Story |
|---|---|---|---|
| B9 | Yes: `DashboardPeopleEndpoints.Client` prints `is_active` only, the lists use the shared `SimpleClientResource`; no ban route (Laravel had none either); no ban key | **Accept.** `is_ban` + `ban_reason` on the client lists and details; `POST dashboard/client/{client}/ban` (`ban_reason` required) and `/unban`, new key `client.ban`. The ban already applies on every app request (Q-02). | G-06 |
| C17 (1) | Yes: `SimulationSeeder.Building.cs:152`, `SimulationSeeder.cs:653` (catalogue) and `:571` (pending revisions) create `ProductVariant` without `LimitNum`; listing variants have 5 | **Accept.** `LimitNum = 5` on every seeded product variant (both catalogues and revisions). | G-07 |
| C17 (2) | Yes: `SimulationSeeder.cs:1101` picks the title and `Rate` independently | **Accept.** Title from the stars: 5 → Excellent, 4 → Good, 3 → Poor (the seeded titles' order). | G-07 |

## First batch status (from the reply)
- Web PRs applied (Provider #52, Admin #60) — nothing owed by the backend.
- **C10** still waits on Ewan-Vue-Admin PR #38 (FE-50 §C10); unchanged.
- **D15** 422 switch still waits on the Flutter developer (`G05-D15-422`); kept as is, as asked.
- **Images** (`images.csv`): the 209 product, category, store and rating pictures are content the owner supplies. The repo
  already ships the list and the copy script (`tools/Ewan.Seeder/catalogs/building/images.csv`, `place-images.sh`, merged
  in G-04). No code change; owed by the owner. G-07 keeps every seeded id and path unchanged, so the list stays valid.

## Stories

| Story | Scope | Priority |
|---|---|---|
| G-06 | B9 client ban / unban — `specs/G06-client-ban/`, FE-52 | Medium |
| G-07 | C17 seed order limit + rating titles — `specs/G07-seed-limits-titles/`, FE-53 | Medium / low; final story of the G phase |
