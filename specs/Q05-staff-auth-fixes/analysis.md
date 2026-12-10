# Analysis: Q-05

| Check | Result |
|---|---|
| Every site behind the eleven rows found | dashboard gate `DashboardGate.CheckAsync` + catalog access levels (F305); permission store/update `AccessFeatures` + `PermissionNames` (F307); `DeleteRole` (F309); profile rules `StaffFeatures` (F310); `PermissionsOfAsync` for permissions, control permissions and side bar (F317); `SettingFeatures.Rules` (F407); own-product `exists` (F415); every code site: client register/resend/login/edit-number/forgot, provider the same, `client/add_phone` → `OtpCodes` (E5); `LaravelJwt` encode/decode + `LaravelAuth` login/logout + `RedisRevocationStore` (E7); `LaravelAuthFilter` store-route guard (Q02-N1); City/District/Color/Size/Feature update handlers (S025-I7) |
| Consumer side read | Vue Admin permission form (offers Laravel-era names), roles list, settings form (lacks the six fields), 403 page handling; Vue Provider `OwnProductsList.vue:163`, `categories/index.vue:167` (read `provider/categories`, so it stays unfiltered, decision 8); Flutter apps read `dev_message` / `data.code` in development builds only |
| Spec ↔ plan ↔ tasks | each FR has a task; each row has a Q05 fact (bug case + legitimate case) and a red demo (R1–R11); names, codes and token lifetime have unit facts |
| One declaration | "may this account use the dashboard": `PermissionRules.IsActiveStaff`; legacy-name → key: `PermissionNames.Resolve`; codes: `OtpCodes`; lifetime: `LaravelIdentityOptions.JwtLifetime`; store-route test: `LaravelAuthFilter.IsStoreRoute` |
| Consumer contract | no URL or field renamed; refusals reuse existing answers (401 signed-out body, 403 page, 422 validation, ProviderMiddleware's 401 body); one new translation pair each for `dashboard/admin.role.deleted` and `api.auth.provider_account_required`; FE-37 |
| Configuration | `Laravel:JwtTtlMinutes` (default 30 days), `Otp:ExposeCodes` (default on outside Production), `Otp:FixedCode` (Development json only, ignored in Production); compose and `.env.example` slots; runbook "Codes and SMS" |
| Migration | none |
| Goldens | recorded responses never edited; differences measured from the S-003 replay into `deltas/Q-05.json` (7, all intended); harness accepts .NET tokens' `exp` and replays fixture tokens with a long lifetime |
| Scope moved | the 11 app-facing rows to Q-06 (decision 1); none added |

No CRITICAL/HIGH findings open.
