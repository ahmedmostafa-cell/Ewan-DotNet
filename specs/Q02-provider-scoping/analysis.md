# Analysis: Q-02

| Check | Result |
|---|---|
| Every unscoped site behind the six rows found | provider login + step 2 (F201), `FindListing` (F214), `FindProduct` V1/V2 (F218), the `auth:api` filter for both apps (F203), `TouchStaffNotification` show/read/delete (F311), client store list/search/page (E6); staff gate already per request (R-03) |
| Spec ↔ plan ↔ tasks | each FR has a task; each fix has a Q02 test (refused + legitimate case) and a red demo (R1–R6) |
| One declaration | account standing lives in `AccountStanding` (logins, filter, store reads) and its answer in `AccountStandingAnswer` (both logins and the filter print one body) |
| Consumer contract | URLs, request fields and response shapes unchanged; new refusals reuse existing bodies (staff login shape, `abort(403)`, login's inactive/banned 403, standard 404); one new message key (`not_provider_account`); FE-34 |
| Migration | none — approval reuses `users.is_active` and the existing provider form |
| Goldens | recorded responses never hand-edited; 24 scenarios gain the admin approval step after step 2, S-034 `products` reads details by product id; all re-recorded from Laravel; Q-01 deltas renumbered |
| Consumer follow-up | Vue Provider: "under review" message and logout on a standing 403 (FE-34, open row FE-34 → Z-01) |
| Left for later (new rows) | Q02-N1 provider routes still accept any account's token beyond login/step 2 (→ Q-05); Q02-N2 products of a deactivated/banned store stay orderable (→ Q-05) |

No CRITICAL/HIGH findings.
