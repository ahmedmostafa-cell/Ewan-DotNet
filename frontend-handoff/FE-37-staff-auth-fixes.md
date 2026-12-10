# FE-37 — Staff, authentication and dashboard fixes (Q-05)

No URL or field is renamed. What the API now answers differently:

| Route | Change | Answer |
|---|---|---|
| every `dashboard/*` route except login/logout | A token whose account is not active, unbanned staff (a client or store token, a deactivated or banned manager, a deleted account) is now **signed out** instead of shown the 403 page (QC F305). Staff without the permission still get 403. | 401 (the usual signed-out answer, `message` "Please log in first"); 403 unchanged |
| `POST dashboard/logout` | Takes any valid token (QC F305), so a stuck session can always sign out. | 200 unchanged |
| `POST dashboard/permission`, `PUT/PATCH dashboard/permission/{id}` | `back_route_names.*` / `back_route_name` must name a dashboard permission: either a key (`sliders.index`) or a Laravel-era name the form offers (`slider/.GET`, `client/*/.PUT`, `cashout-requests/*/accept/.POST`), which is **saved as the key** it stands for (QC F307). Anything else is refused. | 422 `errors.back_route_names.N` / `errors.back_route_name` (`exists`); a resolved key already used is 422 `unique` |
| `DELETE dashboard/role/{id}` | A role no manager holds is deleted (QC F309). A held role keeps the old answer. | 200 `{status: "success", message: "Role deleted successfully" / "تم حذف الدور بنجاح", data: null}`; held: unchanged 422 |
| `POST dashboard/update_profile` | `email` is any valid address (`@ewan.test` included) (QC F310). | 422 `errors.email` only for an invalid or taken address |
| `GET dashboard/get_my_permissions`, `get_my_control_permissions`, `admin_side_bar` | The superadmin holds every permission (QC F317). | 200 with every permission / the full side bar (was 422 / `[]`) |
| `POST dashboard/settings` | Six more keys are validated and saved (QC F407): `vat_percentage` (0–100), `shipping_on` (`distance` or `city`), `shipping_price` (≥ 0), `email`, `ios_link`, `android_link` (URLs). `GET dashboard/settings` already returns them. | 422 `errors.<key>` for a bad value |
| `POST provider/own_products`, `POST v2/provider/own_products` (+ updates) | A category must have **"stores may add products"** (`provider_add_product`) on (QC F415). `provider/categories` is unchanged. | 422 `errors.category_ids.N` |
| City, district, colour, size and feature updates (`PUT dashboard/cities/{id}` …) | Validation comes before the lookup (S025-I7): a bad body to a missing id is 422, a good body 404. | unchanged shapes |
| every authenticated `provider/*` and `v2/provider/*` route except logout | A token of an account that is not a store (a client app token) is refused (Q02-N1). | 401 `{status: "fail", message: "These sign-in details are not for a store account" / "بيانات تسجيل الدخول غير صحيحة", data: null}` |
| client and provider `register`, `login` (unverified), `resend_code`, `edit_number`, `forgot_password`, `client/add_phone` | Codes are random and sent by SMS; the stored code is the sent code (`edit_number` now stores and sends a new one) (escalation E5). In **Production** the `dev_message` and `data.code` keys stay but are `null`. | keys unchanged |
| every token | Tokens expire **30 days** after login (`exp`, escalation E7); tokens issued by Laravel expire 30 days after they were issued. | 401 as for any signed-out token |

**Vue Admin (`feature/ui-unified-shell`):**
1. On a 401 from any dashboard route, clear the session and go to login (the 403 page stays for 403).
2. Settings form: add the six fields above (VAT %, shipping mode `distance`/`city`, shipping price, contact e-mail,
   App Store link, Google Play link).
3. Permissions form: keep sending the names it offers; the saved permission shows the key it was saved under.
4. Roles list: a delete now succeeds for an unused role — refresh the list on 200.
5. The superadmin's menu now comes from `admin_side_bar` like any manager's (no special case needed).

**Flutter client and provider apps, Vue Provider:**
1. Do not read the code from `dev_message` / `data.code`: in Production it is `null` and the user types the SMS code.
2. Treat a 401 on any route as "signed out" (tokens now expire after 30 days), and send the user to login.
3. Vue Provider: a 401 with `provider_account_required` means the account is not a store — show the message on login.
