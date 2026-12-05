# Feature Specification: Categories (S-022)
**Branch**: `p06-categories` · **Created**: 2026-12-05 · **Input**: route manifest S-022 (16 routes); S-016…S-020 patterns.

## Context & ground-check (Laravel origin/release; .NET after S-020)
Dashboard (`category.*`): index (top level when no `category_id`, else its children; keyword over translated name/desc;
`latest()->paginate()`), `get_all_main_category`, store/show/update/destroy, `get_all_category` (`Category::all()` →
CategoryResource), `category_tree` (active roots, recursive `children` only when present), `get_categories_features`
(all colors; sizes and features of the given categories and their ancestors, de-duplicated), `category/{id}/get_root`.
Client: `main_category` (active roots by ordering, nested `sub_categories`), `provider_categories/{provider_id}` (active
children of the provider's main category by ordering; 404 unknown provider). Provider: `categories/{category_id?}`
(authenticated → the provider's main categories with its sub-categories; guest → active roots having children, or the
children of `category_id`), `provider/categories` (main categories with the provider's sub-categories),
`provider/categories/{category_id}` (provider's sub-categories under it by ordering), `provider_clients` (clients who
ordered from the provider → SimpleClientResource).
Resources: SimpleCategory (`label`, recursive `parent`, counts of children/products, image default
`dashboardAssets/images/banner/banner-2.jpg`, `tag` always null — not a translated attribute), CategoryResource
(product count over leaf descendants, `ar`/`en` `{label, desc, slug, tag}`), client CategoryResource (`name_ar`/`name_en`),
CategoryWithAllChildren, SimpleColor/SimpleSize/Feature/FeatureValue, SimpleClient.
Request: CategoryRequest incl. its two custom 422 bodies (`you_cant_do_that` when parent = self;
`you_cant_add_color_or_size_with_sub_category`).
.NET: `Category` (soft-deletable), `ProviderCategory` (one table for Laravel's main + sub links), `ProductCategory`,
colors/sizes/features (S-023/S-024 add their missing `ordering`/`tag`/`desc`/`is_active` columns; until then those print
defaults). Missing: `category_translations.tag`. **Scope: hybrid.**

## Requirements
- FR-001 Migration `CategoryTag` (translation `tag`, nullable).
- FR-002 Ordering: `latest()` = created desc, id desc; `orderBy('ordering')` ties by id; `Category::all()` by id.
- FR-003 Provider main category = its `ProviderCategory` row whose category has no parent; sub-categories = the rows
  whose category has a parent.
- FR-004 Destroy soft-deletes (R-01: categories are soft-deletable; products keep their category links).
- FR-005 Goldens recorded from Laravel; behaviour tests per route; permission refusals.

## Clarifications
### Session 2026-12-05 (loop policy: answered with recommendation)
- Q: Laravel hard-deletes categories (model has no SoftDeletes) and the database cascades product links? → A: soft
  delete (R-01 rule); the category disappears from every list exactly as before, products are not silently unlinked.
- Q: Colors/sizes/features columns not yet in the schema? → A: printed as Laravel prints an empty value (`null`/`0`)
  until S-023/S-024 add them; recorded in S-023/S-024 inputs.

## Success criteria
Goldens replay; behaviour tests; permission refusals; red demos; coverage gate; 0 warnings.
