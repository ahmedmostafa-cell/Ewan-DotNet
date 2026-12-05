# Feature Specification: Content Pages — about, terms, privacy (S-019)
**Branch**: `p04-content-pages` · **Created**: 2026-12-05 · **Input**: route manifest S-019 (15 routes: 5 per page type);
S-016…S-018 patterns.

## Context & ground-check (Laravel origin/release; .NET after S-018)
Three identical-looking controllers (`About`, `Term`, `Privacy`): `index` = `latest()->paginate()` (15) →
Simple…Resource; `show` = `findOrFail` → full resource; `store`/`update` = `create|update($request->safe()->except('image'))`
inside `try` (any exception → 422 `{status:"fail",data:null,messages:<something_went_wrong…>}`), per-locale image saved
by an observer (`{locale}[image]` → `images/{abouts|terms|privacies}/`, one media row per locale, old one deleted);
`destroy` → `{status,data:null,messages}` (+ images deleted).
Per-type differences that are contract:
| | About | Term | Privacy |
|---|---|---|---|
| `{locale}.desc` | `$status|string` | `nullable|string` | `nullable|string` |
| Simple `image` | `(string)` (null → "") | raw (null) | `(string)` |
| Full resource `image` | — (absent) | raw | `(string)` |
| `ordering` unique against | abouts | terms | privacies |
Translated attributes: `title`, `desc`, `slug`. `images` = `{locale: url}` (`[]` when none); `image` = the request
locale's image URL. Laravel's `update` uses `$about->refresh()`.
.NET: R-01 merged the three tables into `content_blocks` (`type`, `ordering`) + translations (`title`, `desc`,
`image_file`) — **`slug` is missing** → additive migration. Ids are shared across types (`/terms/{id}` of an about
block must 404). **Scope: hybrid.**

## User scenarios
- **US1 (P1)** The dashboard lists, shows, adds, edits and deletes about/terms/privacy blocks exactly as today, incl.
  per-language images.
- **US2 (P1)** A block of one type is never reachable through another type's URLs.
- **US3 (P1)** Routes require `about.*`, `terms.*`, `privacy.*` respectively.

## Requirements
- FR-001 Migration `ContentSlugs`: `content_block_translations.slug` (nullable).
- FR-002 One handler set parameterised by type (`about`/`terms`/`privacy`), with the per-type rule and resource
  differences above; image folder per type.
- FR-003 `ordering` unique within the type (ignoring the edited row); `nullable|numeric`.
- FR-004 Images: per-locale upload replaces that locale's file (new stored, row saved, old deleted after commit; S-016
  FR-007b); destroy deletes the block's files after the delete.
- FR-005 Goldens recorded from Laravel; scenarios capture ids from list responses (ids differ between schemas).
- FR-006 Harness: captures support array indexes (`data.0.id`).

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: Laravel's `try/catch` returns 422 for any exception on store/update — keep? → A: keep for unique-violation-class
  write failures only; other failures stay 500 (masking all errors hid bugs). Validation errors are thrown before
  the `try` in Laravel (FormRequest) — unchanged.
- Q: Explicit null for `title`? → A: keeps the stored value (as S-016 FR-007a); `desc`/`slug` clear.

## Success criteria
SC-001 goldens replay; SC-002 behaviour tests per type incl. cross-type 404 and images; SC-003 permission refusals;
SC-004 red demos; coverage gate; 0 warnings.
