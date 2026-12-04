# Feature Specification: Compat Request Side (S-006)
**Branch**: `006-compat-request` · **Created**: 2026-12-04 · **Input**: design §6.1 row 6, D8; analysis 10 §7 rules 6–12; nginx body limit (D8).

## Context & ground-check
Every consumer sends Laravel-shaped requests: PHP bracket keys, `_method` spoofing, multipart from Flutter, JSON from Vue. Exists: `/health` only. Laravel facts measured (vendor read): Symfony `getMethod()` override rules; app `TrimStrings` except list; global middleware order (TrimStrings, ConvertEmptyStringsToNull before routing); nginx `client_max_body_size 25M`. **Scope**: greenfield.

## Requirements
- FR-001 PHP field-name parsing (bracket nesting, `[]` append with next-integer rule, last-wins, top-level `.`/space → `_`, unmatched `[` → `_`, canonical integer keys).
- FR-002 Laravel input = transformed body (form/multipart/JSON) ∪ transformed query (body keys first).
- FR-003 TrimStrings (top-level `password`, `password_confirmation`, `current_password` exempt) then ConvertEmptyStringsToNull, everywhere.
- FR-004 Method override exactly as Symfony 5 (POST only; header > body `_method` > query `_method`; present-null body value blocks the query fallback; uppercase; known verbs or `^[A-Z]+$`; invalid → rejected), applied before routing.
- FR-005 Body rules: urlencoded for POST/PUT/PATCH/DELETE; multipart only for a real POST (field order kept); JSON for any method; invalid/scalar JSON → empty input; JSON integers stay integers.
- FR-006 Accessors: dotted `Get`, PHP-like `GetString`, `GetList` (bracket array or JSON-array string).
- FR-007 Bodies over 25 MB → nginx's exact 413 page (by declared length or while reading).

## Success criteria
SC-001 All recorded Laravel cases equal (type-exact). SC-002 413 golden replays identically. SC-003 Each rule red-demonstrated.
