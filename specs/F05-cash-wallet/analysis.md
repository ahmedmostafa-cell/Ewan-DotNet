# Analysis: F-05

| Check | Result |
|---|---|
| Ground check | wallet flows were already in the ledger: checkout by wallet writes a captured payment allocated to its orders and a wallet transaction (S-043), cancellations refund the wallet, top-ups and admin adjustments write transactions (S-049); cash orders had no recording route; withdrawals lacked the requester's list and notices (F206/F207) and a provider's request notified no staff (F228) |
| Spec ↔ tasks | each decision has a task and a test; red demos on the live-row rule, the check under the lock, the pending set, the note rule and the decision notice |
| One declaration | live row: `CashCollectionHandlers.Live` (pending, list, record, correct); collectable statuses: `Collectable`; keys: generator `ADDITIONS` |
| Money | one live collection per order: checked in validation and again after locking the order row, so two submissions cannot both record; rows are never edited (corrections point to the row they replace, R-01 §7.8); the F-04 statement already counts only live rows |
| Consumer contract | additive: four dashboard routes, two app routes (`GET {side}/withdrawals` next to the existing POST), a new notification type; S-050 change_status goldens gain a notification + push (deltas) |
| Migration | none |
| Scope moved | Tabby / Tamara → F-06 / F-07 |

No CRITICAL/HIGH findings open.
