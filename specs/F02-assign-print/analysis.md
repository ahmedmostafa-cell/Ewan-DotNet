# Analysis: F-02

| Check | Result |
|---|---|
| Ground check | delivery fields and the unique receipt code exist since R-01; F-01 gives the delivery men and the active picker; dashboard orders (S-046) had no courier filter or keys; nothing in Laravel |
| Spec ↔ tasks | each decision has a task and a test; risk-based red demos on the assignable statuses, the active-man rule, the cash to collect, the permission and the sheet's order set |
| One declaration | assignable statuses: `DashboardOrderHandlers.Assignable` (validation, write and sheet); cash rule: `DashboardOrderEndpoints.AmountToCollect`; keys: generator `ADDITIONS` |
| Consumer contract | additive: three keys at the end of the dashboard order resource, one query parameter, three new routes (FE-40); goldens: 39 deltas on S-046 (the added keys only) |
| Migration | none |
| Concurrency | the write is one conditional `UPDATE … WHERE status IN (assignable)`; an order that moved on between the check and the write is skipped and not counted (decision 3) — no unreachable rollback branch |
| Scope moved | client confirmation by code/QR, delivery state rules (§7.9) → F-03; cash recording → F-05 |

No CRITICAL/HIGH findings open.
