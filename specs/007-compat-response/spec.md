# Feature Specification: Compat Response Side (S-007)
**Branch**: `007-compat-response` · **Created**: 2026-12-04 · **Input**: design §6.1 row 7, D8, D12; analysis 10 §7 rules 13–17, 21, 22, 27–30.

## Context & ground-check
Consumers parse Laravel's JSON bytes, paginator shapes and date strings. Measured from the Laravel repo: `response()->json()` uses json_encode flags 0; resources paginate through `JsonResource::collection(LengthAwarePaginator)`; resources format dates with `Y-m-d`, `H:i`, `H:i a`, `Y-m-d h:i A`, `Y-m-d H:i`; Carbon 2.73 with app timezone Asia/Riyadh; lang `pagination.previous/next` (ar: `&laquo; السابق` / `التالي &raquo;`). **Scope**: greenfield.

## Requirements
FR-001 PHP json_encode writer (escaping incl. `\/` and lowercase `\uXXXX` with surrogate pairs, integers, PHP float formatting, list-vs-object rule for PHP arrays). FR-002 `Content-Type: application/json` result. FR-003 Resource-collection paginator (data, links, meta incl. UrlWindow page links with localised labels, then additional keys; `?page=N` only URLs). FR-004 PHP date tokens + Carbon `toJSON` (UTC micros Z). FR-005 Carbon `diffForHumans()` relative to now in ar/en (PHP overflow month arithmetic; weeks; ar plural forms).

## Success criteria
SC-001 byte/string equality with Laravel for every recorded case (JSON corpus, 14 paginated responses, formats, toJSON, 56 + 16 diffForHumans). SC-002 each rule red-demonstrated.
