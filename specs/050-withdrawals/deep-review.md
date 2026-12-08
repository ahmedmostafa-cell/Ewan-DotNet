# Deep review: S-050 dashboard withdrawals (self-review, loop policy)

Scope read: `WithdrawalFeatures.cs`, `WithdrawalEndpoints.cs`, `Program.cs`, `WithdrawalEndpointTests.cs`, golden scenario `S-050/withdrawals`, `matrix.json` rows. Laravel: `WithdrawalController`, dashboard `WithdrawalRequest`, `WithdrawalResource`, `SimpleClientResource`, client/provider `cacheOutRequest`. Frontend: Ewan-Vue-Admin `withdrawals/index.vue`, `EwOpsAlerts.vue` (`feature/ui-unified-shell`).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | HIGH | First draft read the pending request, then updated it conditionally; the "decided concurrently" branch was reachable only by a race (untestable → coverage gate) and the read was redundant. | Fixed: the conditional status change runs first inside the transaction (0 rows → 404); a later refusal rolls it back. Every branch is now deterministic and covered by the integration module alone (100% line + branch). |
| 2 | MEDIUM | First draft treated an empty bank field as null; Laravel's `ConvertEmptyStringsToNull` means an empty string is never stored, so that branch was dead. | Fixed: removed. |
| 3 | LOW | `bank_data` of the acceptance movement is serialised by System.Text.Json; PHP's `json_encode` also escapes `/` as `\/`. Same keys, order and values; only the escaping of `/` (and of `+ & < >`) can differ. The dashboard reads it as JSON. | Accepted (not compared exactly in goldens); noted for the owner. |
| 4 | INFO | The reviewer is now recorded on rejection too (Laravel set `admin_id` on acceptance only). Not printed. | Decision 5. |

Red demos R1–R6 (`evidence/red/`): each mutation fails its target test; sources restored and rebuilt.
