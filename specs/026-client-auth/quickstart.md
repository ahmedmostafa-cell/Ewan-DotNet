# Quickstart: S-026
`--filter-trait "Category=S026"` (unit + integration); replays `Category=S003`; record with `--scenario tests/Ewan.ContractTests/Goldens/S-026/client-auth/<name>.scenario.json` (not `--story`, which would re-record the S-012 `forgot-sms` reference).
Red demos: R1 register `dev_message` as a string · R2 login failure answers 401 · R3 regex parameter split on commas · R4 reset with a no-branch code answers 422.
