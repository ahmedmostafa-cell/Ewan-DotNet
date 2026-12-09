# Quickstart: Q-03

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --project tests/Ewan.IntegrationTests --no-build --filter-trait "Category=Q03"
dotnet test --project tests/Ewan.UnitTests --no-build --filter-trait "Category=Q03" --filter-trait "Category=OPEN"
dotnet test --project tests/Ewan.ContractTests --filter-trait "Category=S003" --filter-trait "Category=S005"
```

## 2. Try it by hand (dev stack)
```bash
# F107: page 2 keeps the filters
curl -s -H "Accept-Language: en" "http://localhost:8080/api/client/category/2/products?from_price=100" | jq .links.next
# F122: token refresh (client bearer token)
curl -s -X POST -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"type":"android","device_token":"abc"}' http://localhost:8080/api/contributor/fcm_update
# F503: English not-found text
curl -s -H "Accept-Language: en" http://localhost:8080/api/client/providers/999999 | jq .message
```

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation (Laravel's behaviour restored) | Expected red |
|---|---|---|
| R1 | `PageUrl.Page` prints only `path?page=N` | `Page_two_of_a_filtered_product_list_keeps_the_filters`; 5 `PageUrlTests` facts |
| R2 | `min_provider_wallet` back to `required|numeric|max:0` | `A_positive_minimum_store_wallet_saves_and_absurd_values_are_still_refused` |
| R3 | category in-use check removed | `A_category_with_sub_categories_or_products_is_not_deleted` |
| R4 | `fcm_update` route not mapped | `The_apps_push_token_refresh_is_recorded_for_the_signed_in_account` |
| R5 | handler texts back to the Arabic literals | `English_answers_are_english_and_arabic_answers_stay_arabic`, `The_apps_push_token_refresh_is_recorded_for_the_signed_in_account` (its 401 text) |
| R6 | category search back to `(level AND name) OR desc` | `The_sub_category_search_stays_inside_its_parent` |
| R7 | feature search back to the whole name | `The_feature_search_matches_part_of_a_name` |
| R8 | en `something_went_wrong_please_try_again` back to Laravel's Arabic line | `English_answers_are_english_and_arabic_answers_stay_arabic`; unit `The_english_file_holds_no_arabic_line`, `Every_key_the_api_answers_has_an_english_and_an_arabic_line`, `Error_answers_follow_the_request_language` |
