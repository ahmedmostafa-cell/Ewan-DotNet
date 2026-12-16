# FE-55 — Follow-ups after G-08 (G-09)

## 1. `delete_provider_category` with an unknown store is now 422
`POST /api/dashboard/delete_provider_category` with a `user_id` that does not exist answers **422** with the same body as a
category the store does not have:

```json
{"status":"fail","data":null,"messages":"…"}
```

Note the key is **`messages`** (plural) on this route, for success and refusal alike (unchanged).

## 2. Wallet movements name their order
Every wallet movement now has `order`:

- `{"id": 123}` when the movement belongs to an order (e.g. a return credit, a refund);
- `null` otherwise (charges, withdrawals, manual adjustments).

Routes: client and provider `wallet_transations`, `all_transations` and `charge`; dashboard `transactions/{user_id}`
(the key was already there and always `null`). Orders have no separate code: the id is the order number shown to users.
For the details use the existing order routes with that id.

## 3. C10 applied on our side
`e2e/tests/admin/functional.spec.ts`: AD-FN-11 expects `/403` and checks that `GET /api/dashboard/role` is never sent;
`test.fail` removed from AD-FN-07, AD-FN-12 and (`e2e/tests/provider/functional.spec.ts`) PP-FN-06. Local run against
Admin `feature/dotnet-integration` @ 1ee77ea and Provider @ b29a9ef: **42 / 42 pass**.

## 4. Your PRs
Ewan-Vue-Admin #62 and Ewan-Vue-Provider #55 are merged into `feature/dotnet-integration` (both built first).
Admin #39 and Provider #53 (→ `main`) now carry them too; the owner merges into `main`.

## 5. Demo server uploads
`dotnet Ewan.API.dll import-storage <URL or path of ewan-storage.zip>` from the Railway shell restores the archive into
the storage volume; `APP_URL` (`Laravel__AppUrl`) is set to the public Railway URL. Steps: `docs/deploy/README.md`
"Dev server on Railway" step 6.
