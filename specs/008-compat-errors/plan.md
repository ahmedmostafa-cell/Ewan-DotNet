# Plan: S-008
## Clarifications (loop-answered)
- Q: Requests without `Accept: application/json` (Laravel: Blade HTML 404, 302/500 variants)? → A: always JSON — D9 "no HTML"; no consumer sends them (analysis 02 §1, 04 §5, 09). Registered delta `deltas/S-008.json`.
- Q: Where do translator and validation messages live? → A: `Ewan.Application` (Localization/, Validation/) — handlers and validators need them; the formatter reads data through a path accessor so Application does not depend on API's `PhpMap`.
- Q: How are lang files ported? → A: exported by booting Laravel (`tools/compat/lang-export.php`) because `validation.php` calls `config()`/`trans()` at load; embedded JSON.
- Q: CORS via ASP.NET's middleware? → A: no — its headers differ (Max-Age, Vary, Allow-Headers); a 60-line port reproduces fruitcake exactly, split outer (headers on every response, incl. handler output) / inner (preflight after method override).
- Q: Locale value with `/` or `\` (Laravel 500)? → A: kept as an unknown locale → English (D12 safe fix); delta registered when a route golden exercises it.
## Accepted / deferred
- Rule *evaluation* (which rules fail, `bail`, implicit rules, DB rules) is not ported here: route stories express FormRequest rules as Laravel rule strings and format failures with `LaravelValidationMessages`; the first FormRequest story (S-026 login) introduces the shared evaluator (design note added under D9).
- Wrong verb on a case-mismatched path: ASP.NET's 405 rejection endpoint carries no pattern → .NET 403 where Laravel 404s. No consumer sends wrong-case paths; accepted.
- `/health` other verbs: nginx answers 200 for any verb; .NET 403 (wrong verb). Railway calls GET only; not a consumer route; accepted.
- `strtotime` validity for before/after parameters is ported for the shapes Ewan uses (field names, `Y-m-d`, `now()` strings, relative keywords); new shapes must be added to the probe.
## Structure
API: `Compat/Errors/{LaravelErrors,LaravelExceptionMiddleware}`, `Compat/Http/{LaravelCors (+middlewares),LaravelRouteMatchMiddleware,LaravelLocaleMiddleware}`; Application: `Errors/LaravelExceptions`, `Localization/{LaravelStr,LaravelTranslator,RequestLocale,Lang/*.json}`, `Validation/LaravelValidationMessages`. Probes: `tools/compat/{lang-export,validation-parity-probe}.php`.
