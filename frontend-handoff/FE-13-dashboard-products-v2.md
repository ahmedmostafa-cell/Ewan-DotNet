# FE-13 — Dashboard products V2: verified stores, revision approval by edit, permissions (S-037)

**Affects:** Vue admin dashboard (V2 product pages) · **Change size:** none required, if staff roles carry the product permissions · **Since:** S-037

All URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the admin sees |
|---|---|---|---|
| Any `/api/v2/dashboard/products…` call | Any logged-in user (even a provider or client) was allowed | Needs the same permission as the V1 page (`products.index` / `store` / `show` / `update` / `destroy`); otherwise **403** | Staff without product permissions see /403 |
| Editing a revision (pending update), which approves it | Its images pointed at files in the revision's folder; several images of one kind collapsed to one | Images are copied to the product; all of them are kept | Approved images display |
| Editing a revision: the listing | The product's listing was switched to sell the revision's variant | The listing keeps selling the product's own variant | Same prices; stock and orders stay on the product |
| Updating with `product_details` but no `category_ids` | **500** | Saved | The edit works |
| Products list `keyword` plus other filters | The keyword's `OR` widened the other filters | The keyword narrows within the filters | Correct results |
| Every S-036 fix (sort whitelist, leaf categories, plain feature ids, variant updates by id, image scope) | — | Also on V2 | — |

## What the dashboard needs to do
Nothing, if staff who use the V2 product pages already have the product permissions (the V1 pages need them too).
