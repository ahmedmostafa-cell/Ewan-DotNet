# Analysis: S-027
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | Deleting an address referenced by an order: SET NULL in Laravel, RESTRICT here (500). | Decision 2 + migration; integration test. |
| A2 | HIGH | `delete_my_account` hard delete would cascade wallets/orders on the new schema's FKs (or fail on RESTRICT ones). | Decision 1 (soft delete, devices removed); integration test proves 401 afterwards and the phone is free. |
| A3 | MEDIUM | store answers the created model unrefreshed (coordinates at full precision) while update answers `refresh()` (4 decimals). | `AddressView` carries the response coordinates; golden exact paths; red demo R2. |
| A4 | MEDIUM | A null `is_default` passes validation; a strict column would reject it. | Recorded: non-strict → 200, stored false. Reproduced; golden steps; red demo R3. |
| A5 | MEDIUM | The closure rule message passes through `makeReplacements`. | FR-001 (`FormatCustom`); red demo R1. |
| A6 | MEDIUM | Validation must run before the ownership lookup (FormRequest first). | Handlers validate first; golden `PUT addresses/999999` invalid vs valid. |
| A7 | LOW | `add_phone`'s 10–23 digit rule rejects 9-digit Saudi numbers. | Reproduced (golden step). |
| A8 | LOW | `edit_password` / `update_lang` 401 catch paths have no reachable trigger. | Not ported as branches (no exception source); noted. |
