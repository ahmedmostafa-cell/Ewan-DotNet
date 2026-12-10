# Deep review: Q-05 staff, authentication and dashboard fixes (self-review, loop policy)

Scope read: `PermissionRules.cs` (gate), `DashboardPermissionCatalog.cs`, `permission_catalog.py` + regenerated
`dashboard-permissions.json`, `PermissionNames.cs`, `AccessFeatures.cs` / `AccessEndpoints.cs`, `StaffFeatures.cs`,
`StaffEndpoints.cs`, `SettingFeatures.cs`, `OwnProductFeatures.cs`, the City/District/ColorSize/Feature handlers,
`OtpCodes.cs`, `ClientAuthFeatures.cs`, `ProviderAuthFeatures.cs`, `ClientAccountFeatures.cs`, both auth endpoint files,
`LaravelJwt.cs`, `LaravelAuth.cs` (filter), `IRevocationStore.cs`, `RedisRevocationStore.cs`, DI and `Program.cs`, lang
files, compose / `.env.example` / runbook, every changed test, matrix rows, FE-37. Laravel: `CheckPermission`,
`PermissionRequest`, `RoleController@destroy`, `ProfileRequest`, `SettingRequest`, provider `ProductRequest`,
`ProviderMiddleware`, `config/jwt.php`, the auth controllers' code handling.

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | In Production codes are no longer in answers: if SMS is off (no `SmsToken`, or `use_sms_service` disabled) nobody can verify a phone or reset a password. | Decision 9: intended (codes in answers defeat verification). Runbook "Codes and SMS" and "Waiting on the owner": SMS must work before go-live; Staging keeps codes shown. |
| 2 | MEDIUM | First test draft expected the 401 text `Unauthenticated.`; the API's signed-out answer is "Please log in first". | Test and FE-37 corrected; the gate reuses the existing signed-out answer, so every app already handles it. |
| 3 | MEDIUM | The first deploy signs out every Laravel-era session older than 30 days (tokens never expired before). | Decision 10: intended; one sign-in per user; runbook row for `Laravel__JwtTtlMinutes`. |
| 4 | MEDIUM | Vue Admin turns 401 into a sign-out only if it handles 401 on dashboard routes. | FE-37 item 1 (row FE-37 → Z-01). The 403 page stays for staff without the permission. |
| 5 | MEDIUM | Q-02 answered a client token on `second_step_for_register` with 403; the store-route guard now answers 401 before the handler, leaving the handler's check dead (100% coverage gate). | The handler check is removed with a comment pointing to the guard; `ProviderAccessTests` asserts the 401 body; FE-37. |
| 6 | LOW | Permission rows already saved under names that are not keys still grant nothing. | Seeded rows are keys (catalog-generated); the form can now only save keys. Editing such a row requires a valid name (422 otherwise), which is the fix. |
| 7 | LOW | A token with neither `exp` nor `iat` used to live forever with a lifetime set. | Counts as issued at the epoch (expired); unit fact `Laravel_era_tokens_without_exp_live_one_lifetime_from_iat`. tymon always wrote `iat`, so no real token is affected. |
| 8 | LOW | A revoked token's Redis key used to live forever. | Expires with the token (`until` = token expiry, at least 1 s); unit fact asserts the expiry passed. |
| 9 | MEDIUM | The golden harness mints Laravel-era fixture tokens (`iat` 2025-12-01, no `exp`) and refused any `exp`: with E7 every authenticated replay step became 401. | Harness only: the replay host sets a ten-year lifetime (token age is not under replay; the E7 facts test it) and the validator accepts an `exp` that is a number after `iat` (unit facts for each malformed shape). Recorded responses untouched. |
| 10 | INFO | `provider/categories` still lists categories closed to stores. | Decision 8: Vue Provider's product lists read it; only adding a product is refused. |

Red demos R1–R11 (`evidence/red/`): each restores the old behaviour at one site and fails its target tests; sources
restored and rebuilt.
