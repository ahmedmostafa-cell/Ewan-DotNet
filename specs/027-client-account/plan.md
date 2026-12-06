# Implementation Plan: S-027
| Path | Content |
|---|---|
| `Validation/LaravelValidator.cs` | `custom` closure rule (`CustomRule` delegate) |
| `Features/Auth/ClientDevices.cs` | device firstOrCreate shared by S-026 verify/login and S-027 profile |
| `Features/Account/ClientAccountFeatures.cs` | lang, toggle, counts, password, profile, add/verify phone, delete (decision 1) |
| `Features/Account/ClientAddressFeatures.cs` | address CRUD + is_default, `checkAddresses`, view timing |
| Infrastructure `AppDbContext` + migration `OrderAddressSetNull` | decision 2 |
| `Endpoints/Account/ClientAccountEndpoints.cs` | 15 routes, UserResource, AddressResource; `ClientAuthEndpoints.UserHead` shared with SimpleUser |
| Goldens `S-027/client-account/{profile-flow,phone-and-delete}`, `S-027/client-addresses/address-flow` | recorded from Laravel, seed-agnostic (own accounts) |
| Unit `AuthRuleTests` (custom rule), integration `Account/*` | avatar replace, counts, soft delete, FK set null, null is_default, foreign ids |
