# Quickstart: S-042
`--filter-trait "Category=S042"` (integration); unit `--filter-method "*Date_and_after*"`; record with `--scenario tests/Ewan.ContractTests/Goldens/S-042/coupons/coupons.scenario.json` (generator: scratchpad `gen_s042.py`).
Red demos (scratchpad `red042.py` + `red042_demos.py`): R1 the client list compares with 0 (d4) · R2 a redeemed coupon is deleted (d6) · R3 the per-user limit is off by one (d8) · R4 check_coupon prints the cart's shipping (d9) · R5 a store without `is_active` prints true (d5).
