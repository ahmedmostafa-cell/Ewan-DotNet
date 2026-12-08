# FE-26 — Dashboard withdrawals (S-050)

Routes unchanged: `GET /api/dashboard/withdrawals` (`status`, `page`; 10 a page), `GET /api/dashboard/withdrawals/{id}`, `POST /api/dashboard/change_status/{id}` (`status` accepted | rejected, `rejected_reason` required to reject). Shapes, permissions (`withdrawals.index|show|update`) and messages unchanged.
Checked against `feature/ui-unified-shell`: Ewan-Vue-Admin `views/company/withdrawals/index.vue`, `components/ew/EwOpsAlerts.vue`.

What changes:
1. **`rejected_reason` is now returned** after a rejection (Laravel validated it but the screen never got it back). The list already shows it when present — no change needed.
2. Two staff accepting the same request at the same time: one succeeds, the other gets `404` (the request is no longer pending). The screen should reload the list on a 404 from `change_status`.
3. Accepting a request whose requester's balance has dropped below the amount answers `422 "User balance is not enough"` and the request stays pending (unchanged message; now race-free).
4. `currency` prints what the request stored (`SAR` for requests made on the new backend; older Laravel rows say `EGP`).
5. `POST /withdrawals`, `PUT|PATCH|DELETE /withdrawals/{id}` still answer 500 (never implemented in Laravel); the screen does not call them.
