# FE-25 — Wallets (S-049)

Routes unchanged: `GET client|provider/wallet_transations`, `GET client|provider/all_transations`, `POST client|provider/charge`, `POST client|provider/withdrawals`, `GET dashboard/transactions/{user_id}`, `POST dashboard/charge/{user_id}`. Shapes, permissions (`wallet.index|update`) and messages unchanged.
Checked against `feature/ui-unified-shell`: Ewan-Vue-Provider `views/company/transactions/index.vue`, `transactions/withdrawals/Form.vue`; Ewan-Vue-Admin `views/company/users/Show.vue`, `providers/Show.vue`.

What changes:
1. **Top-up (`charge`):** a gateway `transaction_id` credits the wallet once. Sending the same id again answers `422 {"status":"fail","data":null,"message":"something went wrong, please try again"}` and credits nothing. Each top-up is recorded as a card payment flagged for the accountant's review. The provider panel's hidden charge form can stay hidden until the gateway check (E1) is done on the server.
2. Two staff debits at the same time can no longer overdraw a wallet; the second gets the usual "User balance is not enough".
3. A withdrawal request still does not hold the money (as before); the balance changes when the request is accepted (S-050).
