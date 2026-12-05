# Implementation Plan: S-026
| Path | Content |
|---|---|
| `Validation/LaravelValidator.cs`, `LaravelValidationMessages.cs` | `regex`, `required_with`, `phone_number_by_country` (+ rule-object message) |
| Domain + migration `ClientLocation` | users `lat`, `lng`, `location_description` |
| `Features/Auth/ClientAuthInput.cs` | phone normalisation, phone code from country, overlay input, SQL/PHP equality |
| `Features/Auth/ClientAuthFeatures.cs` | 9 handlers, device (decision 2), guest merge |
| `Endpoints/Auth/ClientAuthEndpoints.cs` | 9 routes, bodies, SimpleUserResource |
| Goldens `S-026/client-auth/{register-verify-login,edit-number}` | recorded from Laravel, seed-agnostic |
| `UnitTests/Validation/AuthRuleTests.cs`, `IntegrationTests/Auth` | rules; merges, SMS, branches, rollbacks, logout |
