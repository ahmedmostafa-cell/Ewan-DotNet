# Analysis: F-03

| Check | Result |
|---|---|
| Ground check | `receipt_code` (unique), `receipt_confirmed_at`, `delivered_at` exist since R-01; F-02 prints the code and QR; S-045 refuses the store's `delivered` for courier orders, so until F-03 those orders could never be delivered; the timeline read only the client's own history rows (F222/E8) |
| Spec ↔ tasks | each decision has a task and a test; risk-based red demos on the code check, the repeat (idempotence), the override permission, the timeline and the confirmable statuses |
| One declaration | confirmable statuses: `OrderDelivery.WithCourier` (check, write, `can_confirm_receipt`); vendor earnings: `OrderDelivery.VendorEarnings` (store, client and staff paths); key: generator `ADDITIONS` |
| Money | delivery writes the vendor's sale and commission once (unique source keys, conditional update); `is_payment = paid` as the store's path (S-045 decision 4); cash recording stays in F-05 |
| Consumer contract | additive: three keys at the end of the client order resource, two routes (FE-41); the timeline's `done` marks change (owner-approved escalation E8) → golden deltas |
| Migration | none |
| Concurrency | one conditional `UPDATE … WHERE status IN (with courier) AND receipt_confirmed_at IS NULL`; a request that lost the race is refused like any order not with the courier, through the same `Refuse` call (no unreachable branch) |
| Scope moved | cash collected by the courier → F-05; courier app → none (the courier carries the printed sheet, rev 4 §3) |

No CRITICAL/HIGH findings open.
