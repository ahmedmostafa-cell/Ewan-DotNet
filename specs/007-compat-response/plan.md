# Plan: S-007
## Clarifications (loop-answered)
- Q: Response DOM? → A: handlers build `PhpMap` (ordered PHP arrays) with `Php.Obj/List`; `PhpJson` encodes them exactly as json_encode — mirrors how Laravel resources return arrays.
- Q: diffForHumans algorithm? → A: measured, not assumed: whole months by PHP `+N month` overflow arithmetic (Jan 31 + 1 month = Mar 3), remainder → weeks/days/…, min 1 second — matches every Carbon-recorded case incl. month ends, leap day, year boundary.
- Q: Locales? → A: ar/en; any other locale renders English (Carbon falls back to en; `urd` is accepted on input only — analysis 10).
## Accepted / deferred
- Raw `LengthAwarePaginator::toArray()` shape (paginate() returned without a resource) is not built here; route stories add it if their Laravel controller returns it (YAGNI).
- `Asia/Riyadh` resolution relies on the OS time-zone database; the container image check is in S-013.
## Structure
`src/Ewan.API/Compat/Output/{PhpJson,Php,PhpJsonResult,LaravelPaginator,LaravelDates}.cs`; probe `tools/compat/response-parity-probe.php` → `tests/Ewan.UnitTests/Compat/response-parity.expected.json`.
