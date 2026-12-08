# Feature Specification: S-050 — dashboard withdrawals (list, show, decide)

**Story:** S-050 · **Branch:** `p34-withdrawals` (stacked on S-049) · **Scope:** extend-only (R-01 `withdrawals`, `wallets`, `wallet_transactions` exist; no migration)

## Ground check (exists vs missing)
- Exists: R-01 `withdrawals` (user, amount, currency, bank data JSON, status, `reviewed_by_user_id`, `note`), `IAppDb.Withdrawals` and the request side (S-049: client/provider `withdrawals`, bank data `{iban, bank_name, city, branch, account_number}`), wallets and movements, `OrderPeople.LoadAsync` (dashboard `SimpleClientResource` view, S-046), permissions `withdrawals.index|show|store|update|destroy`, translations `dashboard.wallet.accepted|rejected`, `dashboard.messages.user_wallet_less_than_requested_amount`.
- Missing: the 6 routes.

Laravel (origin/release): `routes/api/dashboard.php:49-50` (`apiResource('withdrawals')` + `change_status/{Withdrawal_request_id}`), `Api/Dashboard/Wallet/WithdrawalController@index|show|changeStatus` (no `store`, `update`, `destroy` methods → 500), `Requests/Api/Dashboard/Wallet/WithdrawalRequest` (`status` required in accepted,rejected; `rejected_reason` nullable string min 3 max 255 required_if rejected), `Resources/Api/Dashboard/Wallet/WithdrawalResource` (`client` = `Dashboard/Client/SimpleClientResource`), `notifyUser` never called (commented out). R-01 §8.6: withdrawals debit the deposit wallet only. Frontend (`feature/ui-unified-shell`): Ewan-Vue-Admin `views/company/withdrawals/index.vue` (`withdrawals?status=&page=`, `change_status/{id}` with `status` + `rejected_reason`; reads every resource field incl. `rejected_reason`), `components/ew/EwOpsAlerts.vue` (`withdrawals?status=pending`).

## Clarifications (self-answered, loop policy — owner may revisit)
- **Decision 1 (reproduced):** list = `status` filter when given, newest first (`created_at`, then id), 10 a page with `links`/`meta`, `{status success, message ""}`; show 404 for an unknown id. Resource: `id`, `bank_name`, `branch`, `account_number`, `iban`, `city` (from the bank data; empty → null), `status`, `amount` float, `currency`, `rejected_reason` (null unless rejected), `client` (`SimpleClientResource` of the requester, null if gone), `created_at` `Y-m-d`.
- **Decision 2 (reproduced):** `POST withdrawals`, `PUT|PATCH withdrawals/{id}`, `DELETE withdrawals/{id}` answer Laravel's 500 after auth and permission (the controller methods do not exist; design row S-050 "500 reproduced unless signed off").
- **Decision 3 (integrity, class 1):** a request is decided once and a wallet cannot be overdrawn. In one transaction: a **conditional status change** (`status = pending` → the decision, else 404 as Laravel's `where status pending … findOrFail`), then for an acceptance a **conditional debit** (`balance >= amount` in the same statement) and the `withdrawal` movement (`bank_data` = `{bank_name, branch, account_number, iban}` JSON, as Laravel). A refusal after the status change (not enough balance, requester gone) rolls it back, so the request stays pending. Laravel read the balance, compared, then decremented — two concurrent acceptances (or an acceptance racing a checkout) could pay twice or overdraw. Not enough balance → 422 `{status fail, data null, message user_wallet_less_than_requested_amount}`.
- **Decision 4 (reproduced):** validation runs before the lookup (form request); a request that is not pending is 404; a requester without a wallet (or deleted) makes Laravel fail inside its `try` → 422 `{status fail, data null, messages: something_went_wrong_please_try_again}` (note the key `messages`, as Laravel).
- **Decision 5:** rejection stores `rejected_reason` (R-01 `note`) and prints it. The reviewer (`reviewed_by_user_id`) is recorded on both decisions (Laravel set `admin_id` on acceptance only; not printed, audit only).
- **Decision 6 (reproduced):** no notification to the requester (Laravel's `notifyUser` is commented out).
- **Decision 7 (R-01 §8.6):** a provider's withdrawal debits its deposit wallet, as a client's; vendor earnings are untouched (payouts are S-066).

## Requirements
- FR-1 the 6 routes with Laravel's URIs, permissions (`withdrawals.index|show|store|update|destroy`; `change_status` = `withdrawals.update`), shapes and messages.
- FR-2 golden from Laravel replays; integration tests cover every branch; 100% line + branch.
