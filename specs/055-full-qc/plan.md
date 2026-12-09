# Plan: S-055

- `tests/Ewan.IntegrationTests/Flows/AppJourneyTests.cs` (Trait S055): two journeys on `ClientAuthFixture` (R-02 seed), every step through the API with the consumer's own request shape; staff and the store log in with the seeded demo accounts.
- Q1 `Features/Auth/ClientAuthFeatures.cs` (`VerifyClient`): absent `phone_code` → `ClientAuthInput.PhoneCodeAsync` (the helper the other auth requests already use).
- Q2 `Endpoints/Products/ClientCatalogEndpoints.cs`: `GET /api/v2/client/products/{id}` → `Show`. `RouteTableGateTests.Every_approved_addition_of_a_delivered_story_is_served`.
- Q3 `Infrastructure/SideEffects/FcmPushNotifier.cs`: unusable credentials / OAuth answer → warning log, 0 sent (one place serves every push call site). `SideEffectDatabaseTests` updated (the throw assertions become "not sent").
- Golden delta `tests/Ewan.ContractTests/deltas/S-026.json` for `register-verify-login` step 12 (and what it changes downstream).
- `docs/qc/` by `qc-test-plan`. `frontend-handoff/FE-31-full-qc.md`.
