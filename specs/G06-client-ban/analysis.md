# Analysis: G-06

| Check | Result |
|---|---|
| Sites | `DashboardPeopleEndpoints` (client routes), `DashboardPeopleHandlers`, `PeopleViews.LoadAsync` (the only `ClientView` builder in `src`), `CategoryEndpoints.SimpleUser` (shared, untouched) |
| Consumer | Vue Admin client screens read `SimpleClientResource` / `ClientResource`; added keys only. Flutter: the banned client gets the 403 it already handles at login (`is_ban`, message with the reason) |
| Spec ↔ plan ↔ tasks | FR-1 → T002; FR-2 → T003; FR-3 → T004; FR-4 → T009; FR-5 → T005, T006 |
| One declaration | ban state written in one place (`StandingAsync`); enforcement stays `AccountStanding.Of` |
| Contract | added keys on the client resources (deltas); two new routes (approved additions); a new key changes the super admin's permission list (Q-05 `superadmin-menu` deltas) |

## Findings applied
- **F1 (high, applied):** `SimpleUser` is shared by eight answers; adding the ban keys there would change orders, products and withdrawals. The keys are added in the client lists only (`Item(..., withBan)`).
- **F2 (medium, applied):** the contract route gate parses approved additions with owners `S-NNN|F-NN` only; G-06 rows would be silently ignored. Pattern widened to `[FG]-NN`, and G-06 activated so the gate checks the two routes are served.
- **F3 (medium, applied):** the register fence names G-05 as the final story; C17 would be an open row after it. Final story → G-07 (decision 6).
- **F4 (low, applied):** a pinned count of dashboard additions (18) in `DashboardAuthorizationTests` → 20.

No CRITICAL/HIGH findings open.
