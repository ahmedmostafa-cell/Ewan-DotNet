# Feature Specification: G-08 — front-end reply follow-ups (D15 422, ban message, cash returns)

**Story:** G-08 · **Branch:** `g08-reply-followups` (from `main` @ 68d38ba) · **Scope:** extend-only, no migration ·
**Input:** the front-end messages of 2026-12-15 (`docs/handoff/fe-reply-2026-12-15-triage.md`); owner delegation 2026-12-09.

## Ground check (exists vs missing)
| Item | .NET before | Gap |
|---|---|---|
| `POST provider/change_status/{order_id}` refused status (`ProviderOrderEndpoints.ChangeStatus`) | 200 `{"status":"fail","data":null,"message":…}` (G-05 decision 2); 422 deferred to a Flutter confirmation (register row `G05-D15-422`) | The confirmation arrived: the Flutter app is client-only and never calls this route; the only caller (Vue Provider) handles 422 |
| Arabic `api.auth.account_banned_by_admin` (`Lang/ar.json:21`) | «الحساب محظور من الإدارى بسبب:ban_reason» | No space before the reason («بسببسبب الحظر»), and «الإدارى» is a typo for «الإدارة» |
| Accepted return of a cash order (`ReturnHandlers.AcceptAsync`) | Restock + vendor sale reversal; **no credit** (`PayType != "cash"` guard; Laravel credited card and wallet only). `OrderMoney.RefundAsync` refunds captured payments only, and a cash order has none | The client paid the courier and never gets the money back, while the store's sale is reversed |
| F515 (which admin screens are missing) | Home uses `statistics`; withdrawals list shows bank, account, IBAN, status and reason; ratings list shows and deletes; the provider form's category tree cannot drop a main category (`LinkCategoriesAsync` keeps existing roots) | Answer only: one action needed (decision 4) |

Classification: **extend-only** (status code, one translation, one money path; no route, key or schema change).

## Clarifications (self-answered under the owner's delegation)
- **Decision 1 (D15):** the refused provider `change_status` answers **422** with the same body (`status: fail`, `data: null`, `message` = `api.orders.status_not_allowed_for_store`). Reason: the owner checked the Flutter code (client app only, never calls the route); the Vue Provider portal already handles 422 and shows the message. The 404 for an order in another status is unchanged. Closes `G05-D15-422`.
- **Decision 2 (ban message):** ar becomes «الحساب محظور من الإدارة بسبب: :ban_reason» (colon and space before the reason; «الإدارة»). English is unchanged ("The account is banned by admin :ban_reason"). Applies to login and to every app request of a banned account (same key).
- **Decision 3 (cash returns):** an accepted return line of a **cash** order credits the client's **wallet** with the line's credited price (`OrderMath.ReturnCredit`: price less its coupon share, plus its VAT) as a `charge` wallet transaction with the order id and no payment id. Reason: returns are only accepted on delivered orders, so the client has paid the courier; the store's sale is already reversed, so without the credit the money is lost to the client. The wallet credit uses the money path card and wallet returns already use (the client can spend it or withdraw it). Not a cash hand-back: cash outside the system cannot be traced. Each line is credited once (the line's `pending → accepted` flip is atomic in the decision's transaction). Laravel parity is broken on purpose (it credited nothing).
- **Decision 4 (F515):** no new screens. One action is needed: on the provider edit form, a remove button on each linked main category that calls `POST dashboard/delete_provider_category` (`user_id`, `category_id`; key `provider.update`). Everything else F515 listed is already covered (statistics on the home page, withdrawal details in the list, ratings list) or needs no UI (`products_without_paginate` for pickers only, the sort column). Recorded in FE-54.
- **Decision 5 (demo server):** the demo runs on a Railway project set up as `docs/deploy/README.md` "Dev server on Railway" (`ASPNETCORE_ENVIRONMENT=Staging`), from `main` after G-08 merges; the package arrives by the Google Drive link already sent. The dump was checked: it imports into a clean MySQL 8.0 and `dotnet Ewan.API.dll migrate` answers "Schema up to date" on it (migration history ends `20261210002350_ReturnRejectReason`, the latest). The Railway access is the owner's (blocked-access, unchanged). Dashboard passwords are changed after the import with `POST dashboard/change_password` (signed in as each account) before the link is shared.
- **Decision 6 (register):** G-08 becomes the final story of the G phase (fence `OpenPointsRegisterTests`).

## Requirements
FR-1 D15 422 (decision 1) · FR-2 ar ban message (decision 2) · FR-3 cash return wallet credit (decision 3) · FR-4 FE-54, triage, register rows, final story G-08 · FR-5 tests `Category=G08`, red demo for the money path (owner rule: money always).

## Success criteria
SC-1 build 0 warnings, format clean · SC-2 G08 facts green · SC-3 S045, S047, Q06, G05, G06 + unit project green · SC-4 changed Application lines covered · SC-5 full contract replay green (deltas for the 422 and the cash credits) · SC-6 open-points, FE-54, triage.
