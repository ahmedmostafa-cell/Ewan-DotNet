# Analysis: Q-03

| Check | Result |
|---|---|
| Every site behind the ten rows found | paginator (28 endpoints, one `PageUrl`), `SettingFeatures` rule, `DestroyCategory`, category search filter, feature search, `fcm_update` (route + handler), `LaravelErrors` (exception middleware, route-match 404/405, web endpoints), lang files (instances in spec.md, found by `LocalizationCoverageTests`) |
| Spec ↔ plan ↔ tasks | each FR has a task; each fix has a Q03 integration fact (bug case + legitimate case) and a red demo (R1–R8) |
| One declaration | page URLs: `PageUrl`; handler texts: `LaravelErrors.Fail` with `api.errors.*`; request language for errors: `LaravelErrors.Locale` (shared with `LaravelLocaleMiddleware`); wallet rule: `SettingFeatures.MinProviderWalletRule` |
| Consumer contract | URLs, request fields and response shapes unchanged; one approved route addition (`fcm_update`, owner S-027, route gate); the category refusal reuses the FE-3/4/5 `messages` shape; one new message key (`category_in_use`); FE-35 |
| Compat rules touched | R03/R26 "fixed Arabic strings" now hold for Arabic only (English gets English, decision 5); R21 page links now keep the query (decision 1) |
| Migration | none |
| Goldens | recorded responses never edited; differences measured from the S-003 replay into `deltas/Q-03.json`; stale `.NET` sides of earlier deltas updated |
| Scope added | F213, F513 (English-only literals in Arabic, registered to Q-05) are the same class as F308 and closed here (decision 5) |
| Consumer follow-up | Vue Admin: min-wallet warning, `Deleter.vue` `messages` fallback (FE-35, open row FE-35 → Z-01) |

No CRITICAL/HIGH findings.
