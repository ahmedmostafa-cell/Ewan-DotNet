# Plan: S-050

- `Features/Wallets/WithdrawalFeatures.cs`: `ListWithdrawals` (status filter, 10 a page), `ShowWithdrawal`, `DecideWithdrawal` (decisions 3–5: validate, pending lookup, conditional debit + conditional status + `withdrawal` movement in one transaction).
- `Endpoints/Wallets/WithdrawalEndpoints.cs`: dashboard routes, `WithdrawalResource` (bank data JSON → fields; client via `OrderPeople`), the three missing-method routes answer 500 (decision 2). `Program.cs` maps them.
- Golden `S-050/withdrawals` (seed `full+checkout+media`; requests created through S-049's client/provider routes); `WithdrawalEndpointTests` (Trait S050).
