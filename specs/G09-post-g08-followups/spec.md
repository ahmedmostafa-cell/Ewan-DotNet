# Feature Specification: G-09 — post-G-08 follow-ups (unknown store 422, wallet order, C10 e2e, storage import)

**Story:** G-09 · **Branch:** `g09-post-g08-followups` (from `main` @ 0107fed) · **Scope:** extend-only, no migration ·
**Input:** the front-end message of 2026-12-16 and ticket E18 (`docs/handoff/fe-reply-2026-12-16-triage.md`); owner delegation 2026-12-09.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| `POST dashboard/delete_provider_category` with an unknown `user_id` (`DashboardPeopleHandlers.Handle(DeleteProviderCategory)`) | Throws on purpose ("Attempt to read property \"providerCategory\" on null", Laravel parity) → 500; a missing link → 422 `fail`; success → 200 | 500 for a client input error |
| Wallet movements (`WalletEndpoints.Movement`, `DashboardMovement`) | Dashboard prints `"order": null` always (Laravel `Dashboard/Wallet/WalletTransactionResource` hard-coded it); client/provider resources have no order key. `wallet_transactions.order_id` is stored (G-08 cash return credit, card/wallet refunds) | The wallet screens cannot say which order a credit belongs to |
| e2e `AD-FN-11` | Waits for a 403 on `GET dashboard/role` and expects `/402` | Vue Admin #38 guards the route before the request and opens `/403` |
| e2e `AD-FN-07`, `AD-FN-12`, `PP-FN-06` | `test.fail(...)` for front-end gaps F422, F300, FE-43 | Fixed in the front-ends (merged into `feature/dotnet-integration`): reported as "expected to fail, but passed" |
| Demo uploads (`ewan-storage.zip`) | Public disk = `{StorageRoot}/public` on a volume; the runtime image (`aspnet:10.0`) has no unzip or curl | No way to restore the archive into a Railway volume |

Classification: **extend-only** (one status code, one additive response key, test-suite edits, one host command; no route, key or schema change).

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (unknown store):** `delete_provider_category` with a `user_id` that is not an account answers the route's existing refusal, **422** `{"status":"fail","data":null,"messages":"…"}` (`dashboard.messages.something_went_wrong_please_try_again`), the same as a link the store does not have. Reason: an unknown id is a client input error; a 500 hides it and pages the error log. Laravel parity (500) is broken on purpose.
- **Decision 2 (wallet order):** every wallet movement prints `order`: `{"id": <order_id>}` when `wallet_transactions.order_id` is set, else `null`. It applies to the dashboard resource (`dashboard/transactions/{id}`, the key exists and was always null) and to the client and provider resources (`wallet_transations`, `all_transations`, `charge`; new key after `type`). Reason: the front-end asked for at least the id; orders have no separate code (the id is the number users see), and the id needs no join, so the lists cost nothing more. Additive for the client app (unknown keys are ignored). Replay deltas for S-049 and S-050.
- **Decision 3 (storage import):** a one-shot host command `dotnet Ewan.API.dll import-storage <zip path or http(s) URL>` unpacks the archive into the public disk. A prefix shared by every file (`storage/app/public/`, `app/public/`, `public/`) is dropped; an entry that would land outside the disk refuses the whole archive before anything is written; existing files are overwritten; a URL is downloaded into the volume (not the container disk) and deleted afterwards. Reason: the image has no tools for it and the volume is only reachable from the service shell. Running it on Railway stays the owner's step (blocked-access).
- **Decision 4 (C10):** applied here (the front-end cannot write to this repository): AD-FN-11 expects `/403` and that `GET /api/dashboard/role` is never sent; the `test.fail` marks of AD-FN-07, AD-FN-12 and PP-FN-06 are removed. Verified by a local run against Admin `feature/dotnet-integration` @ 1ee77ea and Provider @ b29a9ef.
- **Decision 5 (register):** G-09 becomes the final story of the G phase (fence `OpenPointsRegisterTests`).
- **Decision 6 (front-end PRs):** Ewan-Vue-Admin #62 (remove a main category) and Ewan-Vue-Provider #55 (cash return wording) were read, built (`npm run build`) and merged into `feature/dotnet-integration` with merge commits, branches deleted. Admin #39 / Provider #53 (→ `main`) stay with the owner (admin-only `main`).

## Requirements
FR-1 decision 1 · FR-2 decision 2 · FR-3 decision 3 · FR-4 decision 4 · FR-5 FE-55, triage, register rows, final story G-09 · FR-6 tests `Category=G09`.

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G09 facts green · SC-3 S033, S047, S049, S050, G08, Q06, R05 + unit project green · SC-4 changed Application lines covered · SC-5 full contract replay green with `deltas/G-09.json` · SC-6 e2e 42/42 locally · SC-7 open-points, FE-55, triage, deploy guide.
