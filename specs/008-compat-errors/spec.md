# Feature Specification: Compat Errors + Localization (S-008)
**Branch**: `008-compat-errors` · **Created**: 2026-12-04 · **Input**: design §6.1 row 8, D9, D12; analysis 10 §7 rules 3, 4, 18, 19, 20, 26, 36; analysis 06 §2–3.

## Context & ground-check
Measured in Ewan-Laravel: `app/Exceptions/Handler.php` (wantsJson branches, fixed Arabic strings, ModelNotFound, AuthenticationException), Laravel default rendering (ValidationException 422, SuspiciousOperation → "Bad hostname provided.", 500 "Server Error" with APP_DEBUG=false), `Fruitcake\Cors\HandleCors` global middleware + `config/cors.php`, `setLocale` on every API route group (`routes/api*.php`), `resources/lang/{ar,en}` (validation.php computes attribute names with `config()`/`trans()` at load), Laravel 8.83 `FormatsMessages`/`ReplacesAttributes`/`Translator`. **Scope**: greenfield (S-006 left a provisional invalid-override 404).

## Requirements
- FR-001 Unknown route → 404 `{"status":"fail","message":"الصفحة غير موجودة","data":null}`; literal segments case-sensitive; wrong verb → 403 same body; plain OPTIONS on a known path → 200 empty `text/html; charset=UTF-8` + Allow; HEAD has no body.
- FR-002 Handler mapping: HttpStatus 404/403/other→403; ModelNotFound 404; Unauthenticated 401; validation 422 `{"message":"The given data was invalid.","errors":{…}}`; unhandled → logged + 500 `{"message":"Server Error"}`; endpoint responses pass through unchanged.
- FR-003 Invalid `_method` → 404 `{"message":"Bad hostname provided."}`.
- FR-004 CORS on `api/*` exactly as fruitcake 2.2/stack-cors 2.3 (ACAO `*` on every response incl. errors; preflight 204 with echoed method/headers, Max-Age 0, Vary; OPTIONS varies on ACRM).
- FR-005 Request locale = raw Accept-Language when PHP-truthy else `ar`; translator ar → en fallback → key; `strtr` replacements.
- FR-006 Lang files ported verbatim (as loaded by a booted Laravel); validation messages byte-equal to Laravel for every rule message.

## Success criteria
SC-001 S-008 goldens replay (one D9 delta: non-JSON Accept → JSON not HTML). SC-002 405 recorded validation cases equal. SC-003 each rule red-demonstrated.
