# FE-35 — Small backend fixes (Q-03)

No URL, request field or response shape changes. What the API now answers differently:

| Route | Change | Answer |
|---|---|---|
| every paginated list (`links.*`, `meta.links[*].url`) | Page links keep the request's query string (QC F107): `?sorted=price_low_to_high&from_price=105&page=2` instead of `?page=2`. A request without a query still gets `?page=N`. | unchanged keys |
| `POST dashboard/settings` | `min_provider_wallet` accepts any number from -1,000,000 to 1,000,000 (F406). Negative = how much debt a store may run before ordering stops (as before), positive = the balance a store must keep. | 422 only outside that range |
| `DELETE dashboard/category/{id}` | A category with sub-categories or products is no longer deleted (F412). | 422 `{status: "fail", data: null, messages: "This category has sub-categories or products. Move or delete them first."}` (ar: "لا يمكن حذف هذا القسم لأنه يحتوي على أقسام فرعية أو منتجات. انقلها أو احذفها أولاً.") |
| `GET dashboard/category?keyword=` (with or without `category_id`) | The keyword stays inside the level: main categories only, or the sub-categories of `category_id` (F413). A description match no longer pulls in categories from other levels. | unchanged |
| `GET dashboard/feature?keyword=` | Part of a name matches (`mat` finds "Material"); Laravel matched the whole name only (F414). | unchanged |
| `POST contributor/fcm_update` (new, signed in) | Records the app's refreshed push token (F122): body `type` (`ios`/`android`/`huawei`) and `device_token`. | 200 `{status: "success", data: null, message: ""}`; 422 standard validation; 401 when signed out |
| any 401 / 403 / 404 from the error handler | The text follows the request language (F503). Arabic is unchanged; English now reads "Please log in first", "You do not have permission to access this", "No data found", "Page not found". | same keys |
| English answers (`Accept-Language: en`) | Arabic or raw-key texts are now English (F308, F403, F404): "something went wrong" toasts, settings save ("Data saved successfully"), `dashboard/api.*` / `app/driver.*` / `dashboard/admin.*` keys, `pay_type_trans` ("Cash", "Credit card", "Wallet", "Tabby", "Tamara"), validation messages (field names in English, e.g. "The app percentage field is required."). | same keys |
| Arabic answers | Lines that fell back to English now have Arabic: product verification / rejection answers (F513), "pending changes" refusal on product edit (F213), product not available / not verified, phone used before, order return accepted. | same keys |

**Vue Admin — action needed (small):**
1. `views/settings/web-settings/index.vue:22`: remove the `SETTINGS.general.minWalletApiBug` warning (and its
   `locales/{ar,en}.json` lines); a positive minimum now saves.
2. `components/global/Deleter.vue:131`: on failure read `err.response.data?.message ?? err.response.data?.messages`, so the
   category in-use refusal (and the existing country/city refusals, FE-3/FE-4) shows its text instead of an empty modal.
3. `components/categories/CategoryList.vue:43`: a keyword search no longer returns sub-categories in the main list; the
   "which parent" label for keyword results can go (harmless if kept).
4. `components/ew/order.js:69` and `views/company/orders/index.vue:146`: `pay_type_trans` now has English text; the local
   labels workaround can go (harmless if kept).

**Vue Provider:** no change needed. The same optional clean-up: the `pay_type_trans` workaround in
`components/ew/order.js:69`, `views/company/orders/index.vue:154` and `components/ew/charts/EwStoreAnalytics.vue:245`.

**Flutter client:** no change needed. `lib/config/firebase_notifications.dart:38` already posts `type` + `device_token`
to `contributor/fcm_update` and reads only the 200; page links (`links.next`) now carry the filters, so page 2 of a
filtered list stays filtered.
