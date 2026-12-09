# Deep review: Q-03 small backend fixes (self-review, loop policy)

Scope read: `LaravelPaginator.cs` (`PageUrl`), the 28 paginated endpoints' call sites, `SettingFeatures.cs`,
`CategoryFeatures.cs` (search filter, `DestroyCategory`), `CategoryEndpoints.cs`, `FeatureFeatures.cs`,
`ClientAccountFeatures.cs` / `ClientAccountEndpoints.cs` (`fcm_update`), `LaravelErrors.cs` and its callers
(`LaravelExceptionMiddleware`, `LaravelRouteMatchMiddleware`, `LaravelLocaleMiddleware`, `WebEndpoints`),
`ProductVerificationFeatures.cs` / `ProductVerificationEndpoints.cs` / `OwnProductEndpoints.cs`, both lang files,
`SmallFixesTests`, `PageUrlTests`, `LocalizationCoverageTests`, the adjusted unit and integration tests,
`deltas/Q-03.json` and the updated Q-01/Q-02 deltas, the matrix rows. Laravel: `ProductController` and the other
`paginate` sites, `SettingRequest`, `Dashboard/Category/CategoryController`, `Dashboard/Feature/FeatureController`,
`Exceptions/Handler.php`, `resources/lang/{ar,en}`, `routes/api/*.php`. Consumers: Flutter `release`
(`firebase_notifications.dart`, `server_gate.dart`, list paging), Vue Admin / Vue Provider `feature/ui-unified-shell`
(`web-settings/index.vue`, `Deleter.vue`, `CategoryList.vue`, `order.js`, `orders/index.vue`, `EwStoreAnalytics.vue`).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | Vue Admin `Deleter.vue` reads only `message` on failure, so the category in-use refusal (`messages`, the FE-3/4/5 shape) shows an empty fail modal. | FE-35 item 2 (open row FE-35 → Z-01). Kept `messages` so every dashboard delete refusal has one shape. |
| 2 | MEDIUM | Dropping 146 English attribute names changes the English text of every validation message that named one of those fields (112 golden steps registered in `deltas/Q-03.json`, plus 2 updated Q-01 deltas). | Intended (F308): the new text is Laravel's own fallback for unnamed fields; each step is a measured delta in `deltas/Q-03.json`. No consumer compares validation texts (Flutter shows the first message; Vue shows them as received). |
| 3 | LOW | The delta comparer matches deltas by scenario name across stories; S-026 and S-028 share `register-verify-login` / `edit-number` with identical differences, so the S-028 copies were reported stale. | Kept one entry (S-026) whose reason names both; the harness itself is unchanged. |
| 4 | LOW | `fcm_update` keeps the account's other device tokens (as login does); stale tokens are never pruned. | Same as login (S-026 decision 2); pruning needs FCM feedback (push send errors), outside Q-03. |
| 5 | LOW | F213 and F513 were registered to Q-05 but are the same class as F308 (English-only literals). | Fixed and closed under Q-03 (decision 5); register rows moved to Q-03. |
| 6 | INFO | Compat rules R03/R26 described "fixed Arabic strings" for the handler texts. | Now true for Arabic requests only; recorded in `analysis.md`. |

Red demos R1–R8 (`evidence/red/`): each restores Laravel's behaviour at one site and fails its target tests; sources
restored and rebuilt.
