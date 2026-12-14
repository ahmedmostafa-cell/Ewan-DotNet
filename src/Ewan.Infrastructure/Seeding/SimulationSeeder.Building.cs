using System.Globalization;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Infrastructure.Seeding;

/// <summary>The part specific to the building-materials and finishings catalogue.</summary>
public sealed partial class SimulationSeeder
{
    /// <summary>
    /// Creates the categories and products from the catalogue: each store gets one main category with all its sub-categories;
    /// prices and quantities as in the file.
    /// </summary>
    private async Task BuildingCatalogueAsync(BuildingCatalog catalog, CancellationToken ct)
    {
        var ordering = 0;
        var mains = new List<(CatalogCategory Data, Category Entity, List<(CatalogSubCategory Data, Category Entity)> Leaves)>();
        foreach (var main in catalog.Categories)
        {
            var parent = CatalogCategoryRow(main.NameAr, main.NameEn, main.Slug, main.Image, ++ordering, main.HaveColor, main.HaveSize);
            _db.Categories.Add(parent);
            await _db.SaveChangesAsync(ct);
            var leaves = new List<(CatalogSubCategory, Category)>();
            foreach (var sub in main.Children)
            {
                var leaf = CatalogCategoryRow(sub.NameAr, sub.NameEn, sub.Slug, sub.Image, ++ordering, haveColor: false, haveSize: false);
                leaf.ParentId = parent.Id;
                _db.Categories.Add(leaf);
                leaves.Add((sub, leaf));
            }

            await _db.SaveChangesAsync(ct);
            mains.Add((main, parent, leaves));
        }

        // The id order matches the insertion order in ReferenceAsync.
        var featureId = await _db.Features.Select(f => f.Id).FirstAsync(ct);
        var valueIds = await _db.FeatureValues.OrderBy(v => v.Id).Select(v => v.Id).ToListAsync(ct);
        var materials = catalog.MaterialFeature.Values.Keys.Zip(valueIds).ToDictionary(x => x.First, x => x.Second);
        var sizes = catalog.Sizes.Select((s, i) => (s.Key, _sizes[i].Id)).ToDictionary(x => x.Key, x => x.Id);
        var colors = catalog.Colors.Select((c, i) => (c.Key, _colors[i].Id)).ToDictionary(x => x.Key, x => x.Id);

        var products = new List<(Product Product, long CategoryId, CatalogProduct Data, string MainSlug)>();
        foreach (var (mainData, _, leaves) in mains)
        {
            var storeIndex = catalog.Stores.Select(s => s.MainCategory).ToList().IndexOf(mainData.Slug);
            foreach (var (sub, leaf) in leaves)
            {
                _leafCategories.Add(leaf.Id);
                _categoryBySlug[sub.Slug] = leaf.Id;
                _db.CategoryFeatures.Add(new CategoryFeature { CategoryId = leaf.Id, FeatureId = featureId });
                foreach (var key in sub.Products.SelectMany(p => p.Variants ?? []).Select(v => v.Size).Distinct())
                {
                    _db.CategorySizes.Add(new CategorySize { CategoryId = leaf.Id, SizeId = sizes[key] });
                }

                foreach (var data in sub.Products)
                {
                    // A category's products belong to its store, so they show under "Products" in that store's portal.
                    var product = CatalogProductRow(data, _providers[storeIndex].Id, materials, sizes, colors);
                    products.Add((product, leaf.Id, data, mainData.Slug));
                }
            }
        }

        foreach (var (product, _, _, _) in products)
        {
            _db.Products.Add(product);
        }

        await _db.SaveChangesAsync(ct);
        foreach (var (product, categoryId, _, _) in products)
        {
            _db.ProductCategories.Add(new ProductCategory { ProductId = product.Id, CategoryId = categoryId });
        }

        // Pending revision requests on the first product of each of the first stores.
        await AddRevisionsAsync(products.GroupBy(p => p.Product.OwnerProviderUserId).Select(g => g.First().Product).ToList(), ct);

        for (var p = 0; p < _providers.Count; p++)
        {
            var provider = _providers[p];
            var store = catalog.Stores[p];
            var main = mains.Single(m => m.Data.Slug == store.MainCategory);
            _db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = provider.Id, CategoryId = main.Entity.Id });
            foreach (var (_, leaf) in main.Leaves)
            {
                _db.ProviderCategories.Add(new ProviderCategory { ProviderUserId = provider.Id, CategoryId = leaf.Id });
            }

            var sold = products.Where(x => x.MainSlug == store.MainCategory).ToList();
            var variants = new List<ProviderListingVariant>();
            foreach (var (product, _, data, _) in sold)
            {
                var listing = new ProviderListing { ProviderUserId = provider.Id, ProductId = product.Id, CreatedAt = provider.CreatedAt.AddDays(3) };
                for (var v = 0; v < product.Variants.Count; v++)
                {
                    var variant = product.Variants[v];
                    var offer = variant.OfferPrice;
                    var listed = new ProviderListingVariant
                    {
                        ProductVariantId = variant.Id,
                        Quantity = data.Variants?[v].Quantity ?? data.Quantity,
                        Price = variant.Price,
                        IsOffer = offer != null,
                        PriceAfter = offer,
                        Percentage = offer is { } after ? Math.Round((variant.Price - after) * 100m / variant.Price, 2) : null,
                        LimitNum = OrderLimit,
                        Code = variant.Code + "-P" + provider.Id.ToString(CultureInfo.InvariantCulture),
                        CreatedAt = listing.CreatedAt,
                    };
                    listing.Variants.Add(listed);
                    variants.Add(listed);
                }

                _db.ProviderListings.Add(listing);
            }

            await _db.SaveChangesAsync(ct);
            _listingsOf[provider.Id] = variants;
            var variantsById = sold.SelectMany(x => x.Product.Variants.Select(v => (x.Product, Variant: v))).ToDictionary(x => x.Variant.Id);
            variants.ForEach(listed => _variantOfListing[listed.Id] = variantsById[listed.ProductVariantId]);
        }
    }

    private static Category CatalogCategoryRow(string ar, string en, string slug, string image, int ordering, bool haveColor, bool haveSize)
    {
        var category = new Category { ImageFile = image, ProviderAddProduct = true, HaveColor = haveColor, HaveSize = haveSize, Ordering = ordering, CreatedAt = SeedOptions.Origin.AddDays(-300) };
        category.Translations.Add(new CategoryTranslation { Locale = "ar", Name = ar, Slug = slug });
        category.Translations.Add(new CategoryTranslation { Locale = "en", Name = en, Slug = slug });
        return category;
    }

    private Product CatalogProductRow(
        CatalogProduct data, long? ownerProviderId, Dictionary<string, long> materials, Dictionary<string, long> sizes, Dictionary<string, long> colors)
    {
        var product = new Product
        {
            OwnerProviderUserId = ownerProviderId,
            VerificationStatus = "verified",
            ReviewedAt = SeedOptions.Origin.AddDays(-30),
            Code = data.Code,
            CreatedAt = SeedOptions.Origin.AddDays(-_random.Next(31, 200)),
        };
        product.Translations.Add(new ProductTranslation { Locale = "ar", Name = data.NameAr, Desc = data.DescAr, Slug = data.Slug });
        product.Translations.Add(new ProductTranslation { Locale = "en", Name = data.NameEn, Desc = data.DescEn, Slug = data.Slug });
        var features = $"[{materials[data.Material].ToString(CultureInfo.InvariantCulture)}]";
        var rows = data.Variants?.Select(v => (SizeId: (long?)sizes[v.Size], ColorId: (long?)colors[v.Color], v.Price, v.OfferPrice, v.Quantity)).ToList()
            ?? [(null, null, data.Price, data.OfferPrice, data.Quantity)];
        for (var v = 0; v < rows.Count; v++)
        {
            product.Variants.Add(new ProductVariant
            {
                ColorId = rows[v].ColorId,
                SizeId = rows[v].SizeId,
                Features = features,
                Quantity = rows[v].Quantity,
                Price = rows[v].Price,
                OfferPrice = rows[v].OfferPrice,
                LimitNum = OrderLimit,
                Code = $"{data.Code}-{v + 1}",
                CreatedAt = product.CreatedAt,
            });
        }

        for (var i = 0; i < data.Images.Count; i++)
        {
            product.Images.Add(new ProductImage { Option = "product", File = data.Images[i], Sort = i + 1, CreatedAt = product.CreatedAt });
        }

        return product;
    }
}
