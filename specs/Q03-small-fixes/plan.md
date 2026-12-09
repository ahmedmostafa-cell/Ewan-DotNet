# Plan: Q-03

- `API/Compat/Output/LaravelPaginator.cs` — the one declaration for F107: `PageUrl(Path, Query)` with `Of(http)` (path
  from `LaravelAuth.RequestUrl`, query from the transformed Laravel input bag) and `Page(n)` (Laravel's
  `withQueryString` + `http_build_query`). `ResourceCollection` takes a `PageUrl`; the 28 paginated endpoints pass
  `PageUrl.Of(http)`.
- `Features/Settings/SettingFeatures.cs` — `MinProviderWalletRule` (F406).
- `Features/Categories/CategoryFeatures.cs` — `DestroyCategory` returns false when the category has a child or a product
  link (F412); search filter `scope && (name || desc)` (F413). `CategoryEndpoints.Destroy` prints the 422 refusal.
- `Features/Categories/FeatureFeatures.cs` — `%keyword%` (F414).
- `Features/Account/ClientAccountFeatures.cs` `UpdateDeviceToken` + `ClientAccountEndpoints` `POST /api/contributor/fcm_update`
  (F122); `docs/architecture/approved-route-additions.md` row (owner S-027).
- `API/Compat/Errors/LaravelErrors.cs` — handler texts from `api.errors.*` in the request language; `Locale(HttpContext)`
  shared with `LaravelLocaleMiddleware`; callers (exception middleware, route-match 404/405, web endpoints) pass it (F503).
- `Localization/Lang/{ar,en}.json` — the instances in spec.md (F308, F403, F404; F213, F513 literals → keys in
  `ProductVerificationFeatures` / `ProductVerificationEndpoints` / `OwnProductEndpoints`).
- Tests: integration `Api/SmallFixesTests.cs` (Trait Q03, 7 facts); unit `Compat/PageUrlTests.cs` and
  `Localization/LocalizationCoverageTests.cs` (Trait Q03, structural fence on both lang files); adjusted unit tests that
  asserted Arabic English-attribute names or a raw key; adjusted integration tests that asserted Arabic/raw English text.
- Goldens: none edited; `deltas/Q-03.json` measured from the S-003 replay; stale `.NET` sides of earlier deltas updated.
- Docs: `branch:Q-03:*` matrix rows, `frontend-handoff/FE-35-small-fixes.md`, open-points (ten rows + F213, F513 closed,
  delivered line, counts).
