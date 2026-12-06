using System.Collections;
using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>The product requests' shared pre-validation checks and request-array helpers (S-035, S-036).</summary>
public static class ProductRequestChecks
{
    /// <summary>
    /// <c>OwnProductRequest::rules()</c> and dashboard <c>ProductRequest::rules()</c>'s checks before validation: features, pictures, colour/size per category root, and
    /// one main category. A refusal is a translation key; an unknown first category fails like Laravel (500).
    /// </summary>
    public static async Task<string?> RefusalAsync(IAppDb db, IValidationData input, CategoryCatalog catalog, bool update, CancellationToken cancellationToken)
    {
        var categoryIds = input.Value("category_ids");
        if (input.Value("product_details") is IDictionary details)
        {
            foreach (var entry in details.Values)
            {
                var detail = entry as IDictionary;
                if (detail?["features"] is IDictionary features)
                {
                    foreach (var feature in features.Values.OfType<IDictionary>())
                    {
                        var featureId = PhpInput.IntVal(feature["feature_id"]);
                        var valueId = PhpInput.IntVal(feature["value_id"]);
                        if (!await db.FeatureValues.AnyAsync(v => v.Id == valueId && v.FeatureId == featureId, cancellationToken).ConfigureAwait(false))
                        {
                            return "dashboard.error.value_id_not_true";
                        }
                    }
                }

                var media = detail?["media"] is not null;
                var productsImage = input.Value("products_image") is not null;
                if (media && productsImage)
                {
                    return "dashboard.error.add_picture_details_or_product";
                }

                if (!update && !media && !productsImage)
                {
                    return "dashboard.error.image_required";
                }

                foreach (var categoryId in Elements(categoryIds))
                {
                    var root = Root(catalog, categoryId);
                    if (detail?["color_id"] is not null && !root.HaveColor)
                    {
                        return "dashboard.error.you_cant_add_color_in_this_category";
                    }

                    if (detail?["size_id"] is not null && !root.HaveSize)
                    {
                        return "dashboard.error.you_cant_add_size_in_this_category";
                    }
                }
            }
        }

        if (Truthy(categoryIds))
        {
            var ids = Elements(categoryIds).ToList();
            var rootId = Root(catalog, ids.FirstOrDefault()).Id;
            foreach (var id in ids)
            {
                // Category::findOrFail: an unknown category answers 404.
                var category = catalog.Find(PhpInput.IntVal(id)) ?? throw new ModelNotFoundException();
                if (catalog.Root(category).Id != rootId)
                {
                    return "dashboard.error.root_not_true";
                }
            }
        }

        return null;
    }

    /// <summary><c>root(Category::find($id))</c>: an unknown category is a PHP error (500).</summary>
    public static CategoryNode Root(CategoryCatalog catalog, object? id) =>
        catalog.Find(PhpInput.IntVal(id)) is { } node ? catalog.Root(node) : throw new InvalidOperationException("root() of a missing category.");

    /// <summary>The values of a request array (an <see cref="IDictionary"/> view); a scalar is one value.</summary>
    public static IEnumerable<object?> Elements(object? value) => value switch
    {
        IDictionary map => map.Values.Cast<object?>(),
        null => [],
        _ => [value],
    };

    /// <summary>PHP truthiness of a request value: an array when it is not empty.</summary>
    public static bool Truthy(object? value) => value is IDictionary map ? map.Count > 0 : PhpInput.Truthy(value);
}
