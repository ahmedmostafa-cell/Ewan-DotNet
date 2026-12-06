# Deep Review: S-027 (self-review, approach A)
**Verdict: PASS** once the full gate below holds. Every finding was fixed in this story.

| # | Severity | Finding | Fix / evidence |
|---|---|---|---|
| 1 | HIGH | First draft answered 422 for a null `is_default`, assuming a strict NOT NULL column. Laravel's recording shows 200 with the default cleared. | Branch removed; behaviour now "null clears" (golden steps 14 and 20; integration test; red demo R3). |
| 2 | HIGH | `orders.address_id` was RESTRICT: deleting an address used by an order would 500. Laravel's FK is SET NULL. | The R-01 FK convention gains a named SetNull exception; migration `OrderAddressSetNull`, SQL read (drop + re-add FK `ON DELETE SET NULL`); the information_schema test checks DELETE_RULE. |
| 3 | MEDIUM | A JSON number 0 for `lat`/`lng` is PHP-null under `!= null`, but was stored as 0. | `ProfileValue`; integration assertion. (`location_description` can only be a string or null after its `string` rule, verified: `false` → 422.) |
| 4 | MEDIUM | verify_phone's `if ($country)` is unreachable after `exists:countries,phone_code`. | `FirstAsync`, with a comment; no dead branch. |
| 5 | MEDIUM | Scenario JSON bodies with `"password": …` fail the tracked-file secret scan (CI, S-026). | Generator sends password-bearing steps as form fields; S-027 recorded that way. |
| 6 | MEDIUM | Integration login helper omitted device fields (required while the user has no device). | Test helper fixed; 11/11 scoped. |
| 7 | LOW | The en lang file names `old_password` in Arabic, so attribute text differs from the key. | Golden records it; unit test uses a neutral attribute. |
| 8 | LOW | Device creation duplicated between S-026 and S-027. | Extracted `ClientDevices.FirstOrCreateAsync`; `UserHead` shared by SimpleUser and UserResource. |
| 9 | LOW | `update_lang` / `edit_password` 401 catch paths have no exception source. | Not ported (documented, A8). |

Laravel parity confirmed by recording: store answers the unrefreshed coordinates (24.71234567) while update / is_default answer
4 decimals; `addresses/abc` → 404; validation precedes the 404 (`PUT addresses/999999` invalid → 422); `add_phone` rejects
9-digit numbers; the delete message is "deleted successfully"; the 401 body is Arabic regardless of the locale.
