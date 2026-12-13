# FE-50 — Seed flags, wording, rate-title search (G-04)

Answers tickets C9, C11, C12, C13 of the front-end reply of 2026-12-13. C10 is not done yet (see the end).

## C9 — colour and size in seeded categories (Vue Admin product form)
- Colour and size are flags of the **main** category (`have_color` / `have_size`); the product save has always read
  the root. The demo seed now sets them on the main category when it has clothing sub-categories ("Women's
  Clothing", "Men's Clothing", "Kids"); sub-categories carry none. The building catalogue
  (`reset --catalog building`) sets them on "Paints" only.
- `GET dashboard/get_categories_features` now returns `colors` only when the root of the first requested category has
  `have_color`, and `sizes` only when it has `have_size` (empty arrays otherwise). With no valid `category_ids[]` it
  answers as before (every colour). The form can show exactly what it receives: what it offers is what the save
  accepts. No request change.

## C11 — title field names in validation errors
- `ar[title]` / `en[title]` errors now name the field «العنوان باللغة العربية» / «العنوان باللغة الإنجليزية»
  (Arabic) and "Arabic title" / "English title" (English), e.g. "The Arabic title field is required." No key change.

## C12 — deleting a delivery agent who has orders
- `DELETE dashboard/delivery_agents/{id}` still answers 422 `{status: "fail", data: null, messages}` when the agent
  has orders or cash collections; `messages` now says why: "This delivery agent has orders and cannot be deleted.
  Deactivate them instead." / «لا يمكن حذف المندوب لأن لديه طلبات. يمكنك إيقافه بدلاً من ذلك.». Show `messages` as
  is; deactivation is the existing `PATCH … {is_active: 0}`.

## C13 — rate-title search
- `GET dashboard/rate_titles?keyword=…` filters by the Arabic or English title (part of the text), like the colours
  list; the rest of the answer (latest first, 15 per page, `meta`) is unchanged. Without `keyword` every title is
  listed as before.

## C10 — e2e AD-FN-11 / AD-FN-12 (waiting)
- Not changed: it depends on Ewan-Vue-Admin PR #38 (still open on 2026-12-13). Once #38 is merged, in
  `e2e/tests/admin/functional.spec.ts` AD-FN-11 expects `/403` and AD-FN-12 drops `test.fail`.
