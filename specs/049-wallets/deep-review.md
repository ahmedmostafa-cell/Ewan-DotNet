# Deep review: S-049 wallets (self-review, loop policy)

Scope read: `WalletFeatures.cs`, `WalletEndpoints.cs`, `IAppDb.cs`, `Program.cs`, `WalletEndpointTests.cs`, golden scenario `S-049/wallets`. Frontends: Ewan-Vue-Provider `transactions/*`, Ewan-Vue-Admin `users/Show.vue`, `providers/Show.vue` (`feature/ui-unified-shell`).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | Test `Withdrawal_requests_need_the_balance_and_one_pending_request_and_hold_nothing` asserted "no withdrawal notification since now − 1 s" after the provider request; the client's notifications written a moment earlier fall in that window (failed on a fast run). | Fixed: compare the count of withdrawal notifications before and after the provider request. |
| 2 | LOW | Two simultaneous withdrawal requests of one user can both pass the "another pending request" pre-check (Laravel has the same read-then-insert). | Accepted: a request holds no money; S-050 accepts with a conditional debit, so a duplicate cannot overdraw. Noted for the owner. |
| 3 | INFO | E1 (gateway verification of a top-up) still open; each top-up is a `needs_review` payment. | Escalation kept open (as S-043). |

Red demos R1–R6 (`evidence/red/`): each mutation fails its target test; sources restored and rebuilt.

## Findings from the golden replay
| # | Severity | Finding | Resolution |
|---|---|---|---|
| 4 | HIGH | A first top-up printed `balance_before: -0`: .NET decimal subtraction of equal values of different scale (150.50 − 150.5) yields a negative zero, which survives the cast to double and prints as PHP's `-0`. | `OrderMath.Less` (one declaration, unit-tested) for every "balance before" computed by subtraction (top-up, staff credit, order refund). |
| 5 | MEDIUM | The client's top-up words its bounds itself (`min_charge_value`, `max_charge_value`); the provider's uses the default messages. | `ChargeWallet.AsProvider`; integration test asserts both. |
| 6 | INFO | Seeds differ in `max_charge` (Laravel 5000, .NET 10000), so golden steps that hit the maximum compare seed data, not behaviour. | Those steps removed from the scenario; the bound is covered by `WalletEndpointTests`. |
