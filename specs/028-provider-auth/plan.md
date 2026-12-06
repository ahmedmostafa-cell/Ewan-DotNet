# Implementation Plan: S-028
| Path | Content |
|---|---|
| `Validation/LaravelValidator.cs` | `digits` rule; `messages` overrides (`<attribute>.<snake rule>`) |
| `Features/Common/PhpInput.cs` | `IntVal` (PHP 8 `intval`), `IsNumeric` |
| `Features/Auth/ProviderAuthFeatures.cs` | 10 handlers; derived step (decision 1); store + categories + wallet (decisions 2, 4) |
| `Features/Auth/ProviderViews.cs` | `ProviderArrears` + `ProviderArrearsRule`; `FindProviderStore` |
| `Endpoints/Auth/ProviderAuthEndpoints.cs` | 10 routes; SimpleUser / User / Provider resources (`CategoryEndpoints.App` made internal) |
| `Seeding/SimulationSeeder.cs` | `RegisterCompleteStep = 2` (decision 3) |
| Goldens `S-028/provider-auth/{register-verify-login,edit-number}` | recorded from Laravel, seed-agnostic (own accounts; country 1, city 1, district 1, category 2 → parent 1 match both seeds) |
| Unit `AuthRuleTests` (digits, messages), `ProviderArrearsRuleTests`, `PhpInputTests` (IntVal); integration `Auth/ProviderAuthEndpointTests` | branches the goldens cannot reach (staff, banned, inactive, SMS, arrears, re-run of step 2) |
