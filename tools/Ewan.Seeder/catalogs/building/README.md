# Building & finishing materials catalogue for the Ewan seeder

The demo simulation data is about clothing. Ewan sells building and finishing materials, so the seeder has a second
catalogue, selected with `--catalog building`. The demo data stays the default. Added by G-04 from the front-end team's
`backend-seeder` package.

## Where things are

| Path | What it is |
|---|---|
| `src/Ewan.Infrastructure/Seeding/Catalogs/building-catalog.json` | The catalogue data (embedded resource) |
| `src/Ewan.Infrastructure/Seeding/BuildingCatalog.cs` | The catalogue's record types and loader |
| `src/Ewan.Infrastructure/Seeding/SimulationSeeder.Building.cs` | Categories, products, listings from the catalogue |
| `tests/Ewan.IntegrationTests/Seeding/BuildingCatalogTests.cs` | Seeding tests (`Category=R02`, the root-flag fact also `G04`) |
| `tools/Ewan.Seeder/catalogs/building/images.csv` | The 209 image and certificate files the seeded rows point to |
| `tools/Ewan.Seeder/catalogs/building/place-images.sh` | Copies those files from one folder to the paths the API reads |
| `tools/Ewan.Seeder/catalogs/building/review-finishing-products.md` | Arabic review list of the finishing products |

No schema change and no migration.

## Seed

```bash
ConnectionStrings__Ewan=<local or dev database> \
  dotnet run --project tools/Ewan.Seeder -- reset --yes --catalog building
```

`reset` deletes the whole database. The seeder still refuses Production. Without `--catalog` (or with `--catalog demo`)
the demo data is seeded.

## What the catalogue contains

- Saudi Arabia only: Riyadh, Jeddah, Dammam, Makkah, with 3 districts each.
- 8 main categories, 19 sub-categories, 143 products, 35 of them with an offer price.
- 8 stores, one per main category, at every scale. Each store owns and lists all products of its category at the
  catalogue price, so the provider dashboard shows them. The provider account name is the store name.
- Colour and size are flags of a **main** category (`haveColor` / `haveSize` at root level in the JSON): the product
  save and `get_categories_features` read the root (G-04, C9). Only "Paints" has both; sub-categories have none.
  Six paints have two sizes (4 L and 18 L). Every product has a "Material" feature value.
- There are no platform-owned products in this catalogue.
- Orders, payments, wallets, returns, ratings, sliders and coupons are generated as for the demo data, with Arabic
  texts. The category coupon is `BUILD20` instead of `STYLE20`.
- Demo logins and the test password are unchanged.

## Images

The seeder writes file paths only. To add the pictures:

1. Put all files in one folder, named as in the `file_name` column of `images.csv` (for example `EW-0001.jpg`,
   `category-paints.jpg`, `store-1.jpg`).
2. Run `tools/Ewan.Seeder/catalogs/building/place-images.sh <that folder> <StorageRoot>`. `StorageRoot` is the value of
   `Laravel__StorageRoot`. Missing files are counted and skipped, so they can be added in batches.

For the Docker stack, `StorageRoot` is a named volume: run the script where that volume is mounted.

`images.csv` matches `reset --catalog building` with the default scale (`small`) and seed (`42`). Product and order ids
are part of the paths, so other options need a new list.

## Before showing it to a client

- Prices of the 66 finishing products are estimates.
- Tile prices are per square metre; one unit ordered means one square metre.
- Terms and privacy texts are marked as sample text and need real content.
- Store names are invented.
