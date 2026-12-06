# Deep Review: S-030 (self-review, approach A)
**Verdict: PASS** once the full gate below holds. Every finding was fixed in this story.

| # | Severity | Finding | Fix / evidence |
|---|---|---|---|
| 1 | HIGH | First draft minted the manager's token with `Login`, which also switched the request's user to the new manager. | `LaravelAuth.Mint` (`JWTAuth::fromUser`): a token without touching the request user. |
| 2 | HIGH | The superadmin role could be assigned to a manager through `role_id` (bypass rights). | Decision 4: `exists` refuses it; integration; red demo R2. |
| 3 | MEDIUM | `managers?active=1` compared seed-dependent admin counts (`meta.total`). | Golden step narrowed with a keyword; re-recorded from Laravel. |
| 4 | MEDIUM | Route ids were parsed strictly; MySQL reads `'5abc'` as 5 and `'abc'` as 0 (findOrFail and the unique ignore id). | `PhpInput.IntVal`; integration (`/managers/{id}abc`, `/managers/abc/active` message keeps the raw id). |
| 5 | MEDIUM | `password` was set when present even if falsy; Laravel's mutator stores only a truthy value. | `SetPassword` uses PHP truthiness; integration (update without password keeps it). |
| 6 | LOW | Unreachable branches: a null user after the validated login email, a missing permission category (FK), a null `is_active` beside the truthiness test. | Removed. |
| 7 | LOW | The SimpleClientResource printer existed privately in the category endpoints. | Shared as `CategoryEndpoints.SimpleUser`. |

Laravel parity confirmed by recording:
- Login: 403 bodies use `messages`, and inactive/banned include the user (no token).
- `change_password`: the raw `dashboard.incorrect_password` and "Profile data".
- ManagerRequest:
  - A truthy unknown `phone_code` is a 500.
  - `digits:9` without a code.
  - Update with a missing id → 422 `not_registered_try_again`.
  - The superadmin id → `this_user_not_store`.
- `active`: a missing admin → 200 `fail` with the model message; a reason is required when `is_active` is 0 or absent.
- Delete answers `messages: dashboard/api.delete.city`.
- The superadmin answers 422 / 422 / `[]` on the menu routes.
