# FE-15 — Client catalogue: fewer 500s, private search history, search shows only verified products (S-039)

**Affects:** Flutter client app (home, store, category, product, search screens) · **Change size:** none required · **Since:** S-039

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the user sees |
|---|---|---|---|
| Store page / product page, a variant without features | **500** | `features: []` | The page opens |
| Category filter `features` | Always `{feature: null, value: null}` | `{feature: {id, name}, value: null}` | Feature names are available |
| `category/{id}/products?features=[…]` | Never matched dashboard products (numeric ids) | Matches `"1"` and `1` alike | Feature filters work |
| Product search | Also returned inactive/unverified products whose description matched | Active and verified only | Only buyable products |
| `get_search_history` / `clear_search_history` without `guest_token` | Listed — and cleared — every provider's searches | Empty / nothing cleared | Send `guest_token` (as the app already does) |
| `get_categories?provider_id=` unknown | **500** | `data: []` | Empty list |
| Product page of a product without category | **500** | `products: []` | The page opens |
