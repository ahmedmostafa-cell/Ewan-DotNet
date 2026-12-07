# FE-17 — Client cart: no more 500 on an empty cart; delete only your own lines (S-041)

**Affects:** Flutter client app (cart screen, add-to-cart, quantity stepper, reorder) · **Change size:** none required · **Since:** S-041

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the user sees |
|---|---|---|---|
| Open the cart with no cart / delete its last line / clear it | **500** | 200 `{data: null, message: "cart is empty", …zeros}` | The empty-cart screen |
| `DELETE carts/{item_id}` of a line in someone else's cart | Deleted it | 404 | Nothing (the app only deletes its own lines) |
| Cart with lines from two stores | Guest carts charged shipping once | Shipping per store | Correct shipping |
| `quantity` / `count` not a number | 422 "needed quantity" or 500 | 422 validation error | Validation message |
