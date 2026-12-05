# Feature Specification: Colors & Sizes (S-023)
**Branch**: `p07-colors-sizes` · **Created**: 2026-12-05 · **Input**: route manifest S-023 (12 routes); S-022 (colors and
sizes in `get_categories_features`, printed with defaults until this story).

## Context & ground-check (Laravel origin/release; .NET after S-022)
Colors (`color.*`): index (keyword over translated name, `latest()->paginate()`), `colors_without_pagination`
(`latest()->get()`), store/show/update (ColorResource: `id, hex, image (string), ordering, ar/en {name}`), destroy.
ColorRequest: `hex` unique, `ordering` unique, `image` (`required_without:hex` on store, nullable on update)|file,
`{locale}.name` `$status|string|between:2,45|unique:color_translations,name,{id},color_id`. Image via observer
(`images/colors/`). SimpleColor: `id, name ((string)), hex, image ((string)), ordering`.
Sizes (`size.*`): index (`category_id` via category_sizes, keyword over name, latest paginate), `sizes_without_pagination`,
store (validated minus `category_ids` + attach, in a transaction; any exception → 422 `something_went_wrong…`), show,
update (sync `category_ids` when given), destroy. SizeRequest: `category_ids` `$status|array|min:1`,
`category_ids.*` `nullable|exists:categories,id|distinct`, `ordering` unique, `{locale}.name|tag` `$status|string|between:1,45`,
`{locale}.desc` `nullable|string|min:3|max:10000`. SizeResource: `id, categories (SimpleCategory), ordering, ar/en {name, tag, desc}`;
SimpleSize: `id, name, tag, desc, categories, ordering`.
.NET gaps: `colors.ordering`, `sizes.ordering`, `size_translations.tag|desc` (migration `ColorSizeFields`, added);
evaluator lacks `required_without`, `distinct`. **Scope: hybrid.**

## Requirements
- FR-001 Migration `ColorSizeFields` (additive; ordering defaults to 0 = Laravel's `(int) null`); seeder fills ordering/tags.
- FR-002 Evaluator: `required_without:field` (implicit), `distinct`.
- FR-003 Uniqueness: `hex`/`ordering` within colors, `ordering` within sizes, color name across all color translations
  except the edited color's (any locale) — Laravel's exact scopes.
- FR-004 Size categories: store attaches, update syncs only when `category_ids` is sent.
- FR-005 Destroy: hard delete of a color/size; a color or size still used by products/variants is refused with Laravel's
  existing 422 failure body (FE-6); category links of a size are removed with it.
- FR-006 S-022's `get_categories_features` prints the real ordering/tag/desc.
- FR-007 Goldens from Laravel; behaviour tests; permission refusals.

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: In-use color/size delete? → A: refused (FK restrict), as for countries/cities/districts (FE-6).
