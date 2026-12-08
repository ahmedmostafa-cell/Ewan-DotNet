# Plan: S-049

- `IAppDb.Withdrawals`.
- `Features/Wallets/WalletFeatures.cs`: `ListWalletTransactions` (latest four / all, balance), `ChargeWallet` (decision 1: `wallet_topup` payment + atomic credit + linked `charge` movement in one transaction; a recorded or racing reference posts nothing), `RequestWithdrawal` (decision 3: Laravel's pre-checks, client/provider rules, staff to notify), `ShowUserWallet` (15 a page), `AdjustWallet` (decision 4: validated first, conditional debit).
- `Endpoints/Wallets/WalletEndpoints.cs`: client and provider routes (same handlers; `ManagementNotification` for the client's withdrawal), dashboard `transactions/{user_id}` and `charge/{user_id}`; client/provider and dashboard `WalletTransactionResource`. `Program.cs` maps them.
- Golden `S-049/wallets` (seed `full+checkout+media`); `WalletEndpointTests` (Trait S049).
