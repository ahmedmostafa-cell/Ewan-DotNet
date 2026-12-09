# Quickstart: Q-01

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --solution Ewan.sln --no-build --filter-trait "Category=Q01" --filter-trait "Category=S020" --filter-trait "Category=S027" --filter-trait "Category=S028" --filter-trait "Category=S029" --ignore-exit-code 8
dotnet test --project tests/Ewan.ContractTests --filter-trait "Category=S003" --filter-trait "Category=S005"
```

## 2. Re-record an edited scenario
```bash
dotnet run --project tools/Ewan.GoldenRecorder -- --laravel D:/Ewan-Laravel/Ewan-Laravel --scenario tests/Ewan.ContractTests/Goldens/S-027/client-account/phone-and-delete.scenario.json
```

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation (Laravel's rule restored) | Expected red |
|---|---|---|
| R1 | check_code phone rule back to `digits_between:10,23` | `Provider_password_reset_finishes_for_a_nine_digit_saudi_phone` + the two check_code refusal tests |
| R2 | add/verify phone rule back to `required\|digits_between:10,23` | `Phone_change_accepts_a_nine_digit_saudi_phone` (both apps), `Phone_change_refuses_numbers_the_country_does_not_allow` |
| R3 | contact rule back to `digits_between:10,23` | `Contact_accepts_a_nine_digit_saudi_phone_and_keeps_the_8_to_23_bound` |
| R4 | store phone rule back to `digits_between:10,23` | `Store_phone_takes_the_digit_count_of_the_phone_code_in_effect` + the no-country test |
