# Plan: Q-02

- `Features/Auth/AccountStanding.cs` — the one declaration: `Of(user)` (inactive, then banned; staff null), `InGoodStanding`,
  `Listed(stores, db)`. Used by both logins, the `auth:api` filter and the client store reads.
- `API/Compat/Auth/AccountStandingAnswer.cs` — login's 403 body for a refusal (both logins and the filter print it);
  `AllowsRefusedAccountMetadata` + `.AllowRefusedAccount()` on `client/logout`, `provider/logout`.
- `LaravelAuthFilter` (`LaravelAuth.cs`) — after `RequireUserAsync`, refuse per `AccountStanding.Of` unless the route allows it.
- `ProviderAuthFeatures` — login: non-provider → `Staff` / `NotProvider` right after the password; `Refused` via
  `AccountStanding`; step 2: load the user first, 403 for a non-provider, first completion sets `IsActive = false` (E6).
  `ProviderAuthEndpoints` prints `NotProvider` as the staff shape with `api.auth.not_provider_account` (en/ar added).
- `ClientAuthFeatures` / `ClientAuthEndpoints` — `Inactive`/`Banned` folded into `Refused` (same bodies).
- `ProviderListingFeatures.FindListing(Id, UserId)` — own listing of product `Id`; `OwnProductFeatures.FindProduct(Id, UserId)`
  — own product; endpoints pass the signed-in user.
- `DashboardNotificationFeatures.TouchStaffNotification(Id, UserId, Delete)` — `n.UserId == UserId`.
- `ClientCatalogFeatures` — `ClientProviders`, `ClientProviderSearch` use `Listed`; `ClientProviderDetails` finds only an
  account in good standing.
- Tests: `ProviderAccessTests` (integration, Trait Q02, 6 facts); unit `LaravelAuthTests` (2 Q02 facts); adjusted
  S-028 (`Second_step_validates…`: approval before the in-place re-run) and S-052 (own notifications) tests.
- Goldens: approval step in the 24 self-registering scenarios, S-034 `products` details by `{{pid}}`; all 24 re-recorded
  from Laravel; Q-01 deltas renumbered; `deltas/Q-02.json` holds the 15 measured differences.
- Docs: `branch:Q-02:*` matrix rows, `frontend-handoff/FE-34-provider-access.md`, open-points (6 rows closed, new rows,
  delivered line, counts).
