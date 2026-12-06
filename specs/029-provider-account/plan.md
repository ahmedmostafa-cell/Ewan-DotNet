# Implementation Plan: S-029
| Path | Content |
|---|---|
| `Features/Account/ClientAccountFeatures.cs` | `AddClientPhone` takes the account type (default client) |
| `Features/Account/ProviderAccountFeatures.cs` | counts, profile update, store update |
| `Features/Auth/ProviderViews.cs` | `FindProviderStore` nullable again (GET profile without a store) |
| `Endpoints/Auth/ProviderAuthEndpoints.cs` | UserResource/ProviderResource/Categories internal; `provider_data` null without a store; sent coordinates echoed raw |
| `Endpoints/Account/ProviderAccountEndpoints.cs` | 11 routes |
| Goldens `S-029/provider-account/{store-less,profile-and-store,account-settings}` | recorded from Laravel, seed-agnostic (own accounts); `data.provider_data` pinned only where it is null |
| Integration `Account/ProviderAccountEndpointTests` | counts vs seeded orders, files, nulls, code fallbacks, categories, duplicates, store-less |
