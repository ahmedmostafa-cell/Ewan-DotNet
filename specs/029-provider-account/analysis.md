# Analysis: S-029
| ID | Severity | Finding | Resolution |
|---|---|---|---|
| A1 | HIGH | `delete_my_account` hard-deletes and cascades the store, wallet and ledger. | S-027 decision 1 (soft delete + devices). |
| A2 | HIGH | POST provider_data echoes sent coordinates raw (the in-memory model), unlike every other provider read. | `ProviderResource(sent)`; golden step (string `"24.71234567"`); red demo R2. |
| A3 | MEDIUM | A non-empty `category_id` replaces ALL links (parents included); an empty list leaves them. | Delete + re-create; integration test; red demo R3. |
| A4 | MEDIUM | `phone_code` is not derived in the profile request, but the phone rule falls back to the country's code. | `sentCode` vs `ruleCode`; integration (Egyptian 10-digit phone with code 966 kept). |
| A5 | MEDIUM | Sent nulls in NOT NULL columns store `''` / 0 (non-strict connection). | Decision 1; integration; red demo R4. |
| A6 | MEDIUM | Both store routes 500 without a store (`rules()` / resource on null). | `InvalidOperationException` → 500; golden `store-less`. |
| A7 | LOW | Whole-object exact paths compare seed-dependent category names. | `data.provider_data` pinned only in the store-less scenario (first recording replaced). |
| A8 | LOW | `edit_password` / `update_lang` catch paths have no exception source. | Not ported (as S-027 A8). |
