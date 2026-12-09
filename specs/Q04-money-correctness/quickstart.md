# Quickstart: Q-04

## 1. Scoped tests
```bash
dotnet build Ewan.sln --no-incremental
dotnet test --project tests/Ewan.UnitTests --no-build --filter-trait "Category=Q04" --filter-trait "Category=OPEN"
dotnet test --project tests/Ewan.IntegrationTests --no-build --filter-trait "Category=Q04"
dotnet test --project tests/Ewan.IntegrationTests --no-build --filter-trait "Category=S041" --filter-trait "Category=S043" --filter-trait "Category=S047" --filter-trait "Category=S049"
dotnet test --project tests/Ewan.ContractTests --no-build --filter-trait "Category=S003" --filter-trait "Category=S005"
```

## 2. Try it by hand (dev stack)
```bash
# F129: the limits before the card is charged (client bearer token)
curl -s -X POST -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"amount":20000}' \
  http://localhost:8080/api/client/charge/check | jq .errors.amount
# E1: with TAP_SECRET_KEY empty a top-up is credited and flagged (payments.needs_review = 1, a warning in the log);
# with a sandbox key and a sandbox app sending charge_id it is verified (needs_review = 0).
```

## 3. Red-first demos (`evidence/red/`)
| Demo | Mutation (the old behaviour restored) | Expected red |
|---|---|---|
| R1 | `TapLookup.Pays` always true (no verification) | top-up and card verification facts; `TapLookup` unit facts |
| R2 | `ChargeWallet` keeps nothing past the limits (F129 block removed) | `Top_up_limits_are_checked_before_the_card_is_charged_and_money_taken_past_them_is_kept` |
| R3 | `charge/check` not mapped | same fact (404 instead of 200/422) |
| R4 | checkout shipping free by coupon only | `Checkout_charges_the_shipping_the_cart_showed_free_from_the_threshold` |
| R5 | `ReturnCredit` back to the coupon percentage (`returned × discount% / 100`) | `A_returned_line_gives_back_what_the_client_paid_for_it_after_the_coupon`, S-047 coupon fact, unit examples |
