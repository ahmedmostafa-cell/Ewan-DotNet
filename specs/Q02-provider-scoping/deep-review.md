# Deep review: Q-02 provider access and scoping (self-review, loop policy)

Scope read: `AccountStanding.cs`, `AccountStandingAnswer.cs`, `LaravelAuth.cs` (filter + `AllowRefusedAccount`), both
login handlers and endpoints, `CompleteProviderRegistration`, `FindListing`, `FindProduct`, `TouchStaffNotification`,
the three client store reads, `ProviderAccessTests`, the unit facts in `LaravelAuthTests`, the three adjusted tests
(S-028, S-034, S-052), the 24 edited scenarios and their re-recorded goldens, `deltas/Q-01.json`, `deltas/Q-02.json`, the
matrix rows. Laravel: provider `AuthController` (login, steps 1–2), `ProductController@show`, `OwnProductsController@show`
(V1, V2), dashboard `NotificationController`, dashboard `ProviderController@update` + `ProviderRequest`, `HomeController`
store reads, `routes/api/{client,provider}.php`. Consumers: Vue Provider `feature/ui-unified-shell` (Login, Details, Show,
Form, axios, global search, notifications meta), Flutter `release` (`server_gate.dart`).

| # | Severity | Finding | Resolution |
|---|---|---|---|
| 1 | MEDIUM | After step 2 the portal goes to login, which now answers 403 `is_active: false`; the axios interceptor turns any 403 into the `/402` page, so a new store sees an error page instead of "under review". | FE-34 items 1–2 (open row FE-34 → Z-01). The answer is login's existing inactive body, so no backend shape changes. |
| 2 | MEDIUM | Laravel's dashboard provider update nulls the user's `phone_code`/`country_id` when `country_id` is not sent (`ProviderRequest::getValidatorInstance`). The first approval step sent only `is_active` + `category_ids` and broke the S-028 forgot/reset steps that follow (recording failed at `t4`). | The approval step sends `country_id: 1` (the account's country), as the admin form does; re-recorded. The Laravel quirk itself is S-036's parity and outside Q-02. |
| 3 | MEDIUM | S-034 `products` now reads details by `{{pid}}`; Laravel looks that number up as a listing id and answers another store's listing (`data.id` 1, two variants) — F214 itself, now recorded. S-035 `own-products[-v2]` step 9 shows a catalogue product the store does not own: Laravel 200, .NET 404 (F218). | S-034: shape comparison passes (ids and row counts are data), no delta. S-035: exact `status`, `body:status`, `body:message` deltas (steps 9 and 10, ×2 scenarios) in `deltas/Q-02.json`, measured from the replay. The approval step's `data.country` differs only by seed rows (slug, created_at) under the scenarios' `data.country` exact path: three deltas. |
| 4 | LOW | Provider routes other than login and step 2 still accept a client token (`auth:api` only; design §4 class 1 type guard never built). A client has no store, so they answer empty lists or 404s, but it is not a refusal. | New row Q02-N1 → Q-05. |
| 5 | LOW | A store an admin later deactivates or bans disappears from the store lists, but its listings stay in client product lists, carts and checkout. | New row Q02-N2 → Q-05 (needs a listing-level filter across catalogue, cart and checkout). |
| 6 | LOW | Optional-auth client routes (catalogue, carts, favourites read) still treat a refused account's token as signed in. | Decision 4: they expose nothing of the account; recorded in DEC-Q02. |
| 7 | INFO | A staff account with a store used to reach the provider portal's inactive/banned answers before the staff one; it now gets the staff answer first. | Consistent with F201 (staff never get a provider session); covered by `Login_walks_laravels_branch_order` (S-028). |

Red demos R1–R6 (`evidence/red/`): each restores Laravel's behaviour at one site and fails its target tests; sources
restored and rebuilt.
