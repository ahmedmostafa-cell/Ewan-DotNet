# Plan: S-014
## Clarifications (loop-answered)
- Q: How is "Laravel-identical SQL" proven? → A: recorder `--primitives-protocol` runs origin/release code as php-fpm's user in the container with DB::listen on the full seed (+ fixture) and records statements + row diff (tests/Ewan.ContractTests/Writes/primitives.recorded.json); the .NET primitives replay against the same seed and are compared statement- and row-wise.
- Q: Ids diverged (5 vs 4)? → A: harness bug — Respawn reset kept InnoDB AUTO_INCREMENT counters while the recorder starts on a fresh database; `WithReseed = true` fixes replay ids for every story.
## Accepted / deferred
- **Transactions**: Laravel's checkout runs stock/coupon writes inside the route's transaction; the primitives open their own connection today — the first checkout story adds transaction-joining overloads (design S-014 row note).
- Eloquent's information_schema look-ups (mass-assignment guard) are metadata reads, not reproduced.
- Read-then-assign without locks is reproduced on purpose (design R1-3).
## Structure
Application/Writes `ILaravelWrites`; Infrastructure/Writes `LaravelWrites` (Dapper, Riyadh timestamps); recorder `PrimitivesProtocol`; contract test `WritePrimitivesParityTests`; Ewan.Golden `SharedMySql` reseed.
