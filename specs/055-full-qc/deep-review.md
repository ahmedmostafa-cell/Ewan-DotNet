# Deep review: S-055 full QC (self-review, loop policy)

Scope read: `Flows/AppJourneyTests.cs`, `ClientAuthFeatures.VerifyClient`, `ClientCatalogEndpoints` (v2 alias), `FcmPushNotifier`, `SideEffectDatabaseTests`, `RouteTableGateTests`, delta `S-026.json`, the two re-recorded S-026 goldens, `docs/qc/` (README, smoke, coverage matrix, findings).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | Q1: the app's own verify request (no `phone_code`) always answered 404 — sign-up could not complete in Laravel or the port. | Fixed; golden scenario split and re-recorded; delta cites rev 4 §2. |
| 2 | HIGH | Q2: the approved v2 product-details alias (S-039) was never served; the route gate did not demand approved additions. | Served; gate fact added. |
| 3 | HIGH | Q3: a push failure (no/invalid Firebase credentials, OAuth answer without token) turned a committed action into a 500. | Logged and not sent; one place covers every push call site. |
| 4 | MEDIUM | S-021 (sliders, 7 dashboard routes) was never ported; the admin Sliders screen fails for every role (QC F410). | Out of S-055's scope; S-021 run as its own story (PR #59). |
| 5 | MEDIUM | Catching a fixed list of exception types in the notifier could miss a new failure mode. | The list covers every throw site in `AccessTokenAsync` (base64, JSON, PEM import, missing key); transport errors were already handled. Kept narrow on purpose so programming errors still surface. |
| 6 | LOW | Flow suites depend on the seeded `provider1` having a verified, stocked listing. | R-02 seed is deterministic (seed 42); the query fails loudly if the seed changes. |
| 7 | INFO | 123 manual-QC findings (`docs/qc/README.md`); most are Laravel parity, front-end, or known escalations. | Triaged in the verification record; backend bug candidates listed for the owner. |
