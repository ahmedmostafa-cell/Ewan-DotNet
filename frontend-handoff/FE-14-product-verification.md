# FE-14 — Product verification (V2): permissions, private codes, a working change list (S-038)

**Affects:** Vue admin dashboard (verification pages) · **Change size:** none required, if staff roles carry the product permissions · **Since:** S-038

URLs, request fields and response keys are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the admin sees |
|---|---|---|---|
| Any `/api/v2/dashboard/verification/...` call | Any logged-in user, even a provider approving their own product | Needs `products.show` (show), `products.index` (stats) or `products.update` (verify/reject); otherwise **403** | Staff without product permissions see /403 |
| Show: `product.provider` | Included the provider's `reset_code` and `verified_code` | Both are `null` | Nothing to change |
| Show: a pending revision that changes categories | **500** | `changes.categorization` with old/new category names | The comparison opens |
| Show: image changes | Never listed | `changes.media` field `images`: old/new lists of image URLs | Image changes are visible |
| Show: size guide | Always listed as changed | Listed only when the file differs; values are URLs | Accurate |
| Show: dropped columns (`number_of_request_*`, `rate_avg*`, `color_data`, `size_data`, `whatsapp`, `cover`, …) | Stored values | Laravel's defaults (0 or null) | Same keys |
