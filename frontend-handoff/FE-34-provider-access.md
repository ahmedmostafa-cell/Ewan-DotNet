# FE-34 — Provider access and scoping (Q-02)

No URL, request field or response shape changes. What the API now answers differently:

| Route | Change | Answer |
|---|---|---|
| `POST provider/login` | A **client** account is refused before any token (QC F201); a staff account gets its existing answer even without a store. | 200 `{status: "fail", data: null, message: "This account is not a store account"}` (ar: "هذا الحساب ليس حساب متجر"); staff: `Trying to sign up for admin account` |
| `POST provider/second_step_for_register` | A client or staff token is refused; nothing is created. | 403 `{status: "fail", message, data: null}` |
| `POST provider/second_step_for_register` (first completion) | The new store **waits for an admin** (E6). The answer is unchanged, but the account is inactive until approved. | — |
| `POST provider/login` (store awaiting approval) | Login's existing inactive answer. | 403 `{status: "fail", data: null, message: "The account is not activated", is_active: false, is_ban: false}` — no `is_verify` |
| every signed-in client / provider route except `logout` | A banned or deactivated account is refused on the next request, not only at the next login (F203). | 403 with login's body: `account_is_not_activated` or `account_banned_by_admin` (+ reason), `is_active`, `is_ban` |
| `GET provider/products/{id}` | `{id}` is the **product id** (what the portal already sends) and the answer is this store's listing of it; another store's product → 404 (F214). | unchanged ProviderProductResource (`id` = listing id, `product_id`) |
| `GET [v2/]provider/own_products/{id}` | Only the store's own products; another store's → 404 (F218). | standard 404 |
| `GET client/providers`, `client/products/search?type=provider`, `client/providers/{id}` | Stores whose account is inactive (awaiting approval, deactivated) or banned are not listed; the store page is 404. | — |
| `GET|DELETE dashboard/notifications/{id}`, `POST dashboard/{id}/read_notification` | Only the signed-in staff member's own notification; another's → 404 (F311, as FE-28 already says). | standard 404 |

**Vue Admin — how to approve a store (no code change needed):** a self-registered store appears under Providers ›
**Inactive**. Edit it, switch **Activated** on and save (`PUT dashboard/provider/{id}` with `is_active = 1`). Optional
improvement: a "new" badge or a Home counter for stores awaiting approval (list `status=not_active`).

**Vue Provider — action needed (small):**
1. `views/auth/Details.vue`: after a successful step 2 the page goes to `/auth/login`, where login now answers 403
   `is_active: false` until an admin approves. Show an "account under review" message instead (after step 2, and on the
   login page when a 403 has `is_active === false` and no `is_verify`), rather than letting the 403 interceptor push `/402`.
2. `plugins/axios.ts`: a 403 whose body has `is_ban === true` or `is_active === false` means the session's account was
   banned or deactivated: log out (`appAuth.logout()`) and show the `message` on the login page, instead of `/402`.
3. `views/auth/Login.vue` already shows the 200 `status: fail` message (F201) — no change.
4. `Show.vue` / global search / notifications already pass the product id — no change; `own_products/{product_id}` is
   now 404 for a catalogue product the store only sells (the page already falls back to the v1 data).

**Flutter client:** a banned or deactivated client now gets the 403 `message` on any signed-in call (shown by
`server_gate.dart` as an error). Optional: on a 403 with `is_ban` / `is_active: false`, sign the user out.
