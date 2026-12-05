# Implementation Plan: Settings & Help Pages (S-020)
| Path | Content |
|---|---|
| `src/Ewan.Application/Validation/LaravelValidator.cs` | `integer`, `url`, `email`, `max` |
| `src/Ewan.Domain/Model/Content.cs` + migration `ContactPhoneCode` | `Contact.PhoneCode` |
| `src/Ewan.Application/Features/Help/HelpFeatures.cs` | content lists, contact info, return policy, contact store |
| `src/Ewan.Application/Features/Settings/SettingFeatures.cs` | settings page (25), store |
| `src/Ewan.API/Endpoints/Help/HelpEndpoints.cs`, `Endpoints/Settings/SettingEndpoints.cs` | 13 routes |
| `tests/Ewan.ContractTests/Goldens/S-020/*` | recorded from Laravel |
