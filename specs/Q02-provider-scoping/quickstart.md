# Quickstart: Q-02

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=Q02" --filter-trait "Category=S009" --filter-trait "Category=S026" --filter-trait "Category=S028" --filter-trait "Category=S029" --filter-trait "Category=S034" --filter-trait "Category=S035" --filter-trait "Category=S039" --filter-trait "Category=S052" --ignore-exit-code 8
dotnet test --project tests/Ewan.ContractTests --filter-trait "Category=S003" --filter-trait "Category=S005"
```

## 2. Re-record the edited scenarios
The recorder takes one `--scenario`, or a folder through `--story <absolute path>`; Q-02 copied the 24 scenarios to a
scratch folder (same `<story>/<folder>/` layout), ran
```bash
dotnet run --project tools/Ewan.GoldenRecorder -- --laravel D:/Ewan-Laravel/Ewan-Laravel --story <scratch>
```
and copied the goldens back.

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation (Laravel's behaviour restored) | Expected red |
|---|---|---|
| R1 | provider login: the non-provider check removed (staff checked after the step again, clients pass) | `A_client_account_is_refused_by_the_provider_portal_and_cannot_open_a_store` |
| R2 | `FindListing` by listing id, unscoped | `Provider_product_details_take_the_product_id_and_show_only_the_stores_own_listing` |
| R3 | `FindProduct` unscoped | `The_own_product_edit_form_loads_only_the_stores_own_products` |
| R4 | `LaravelAuthFilter` without the standing check | `A_provider_or_client_banned_or_deactivated_while_signed_in_is_refused_on_the_next_request`, the E6 fact, unit `Auth_api_filter_refuses…` |
| R5 | `TouchStaffNotification` takes any staff account's | `A_staff_member_shows_reads_and_deletes_only_their_own_notifications` |
| R6 | step 2 leaves the account active (no E6) | `A_self_registered_store_stays_hidden_and_signed_out_until_an_admin_activates_it` |
