# Analysis: S-030
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | The superadmin is a role in the new schema; Laravel's superadmin has none, and the Vue admin relies on `role: null` / 422 / `[]`. | Decision 2; golden `superadmin-menu` (exact bodies), `superadmin-profile`; red demo R1. |
| A2 | HIGH | Giving a manager the superadmin role would grant bypass rights. | Decision 4 (`exists` refuses it); integration; red demo R2. |
| A3 | HIGH | The managers keyword leaks clients/providers (ungrouped OR). | Decision 3; integration; red demo R3. |
| A4 | MEDIUM | `active` is a GET that mutates; a missing admin answers 200 `fail` with the exception text. | Ported; golden steps. |
| A5 | MEDIUM | A truthy unknown `phone_code` is a 500 in `rules()`. | `InvalidOperationException`; golden step. |
| A6 | MEDIUM | Store/update mint a token for the manager, not for the caller. | `LaravelAuth.Mint`; golden `data.token` rule. |
| A7 | MEDIUM | The sic unique rules (`phone_code = <id>`) vs the schema's phone index. | Sic rules ported; index collision → Laravel's catch (decision 5); integration. |
| A8 | LOW | Seeds differ (role names, permission sets, staff counts). | Shape comparison; exact paths limited to account fields and filtered totals. |
