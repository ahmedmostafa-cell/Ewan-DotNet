namespace Ewan.Domain.Model;

public class Category : Entity, ISoftDeletable
{
    public long? ParentId { get; set; }

    public string? ImageFile { get; set; }

    public bool ProviderAddProduct { get; set; }

    public bool HaveColor { get; set; }

    public bool HaveSize { get; set; }

    public int Ordering { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime? DeletedAt { get; set; }

    public List<CategoryTranslation> Translations { get; } = [];
}

public class CategoryTranslation : Translation
{
    public long CategoryId { get; set; }

    public string? Name { get; set; }

    public string? Desc { get; set; }

    public string? Slug { get; set; }

    public string? Tag { get; set; }
}

public class CategoryFeature
{
    public long CategoryId { get; set; }

    public long FeatureId { get; set; }
}

public class CategorySize
{
    public long CategoryId { get; set; }

    public long SizeId { get; set; }
}

/// <summary>Provider (user) ↔ category — one table instead of Laravel's two (R-01 §3.3).</summary>
public class ProviderCategory
{
    public long ProviderUserId { get; set; }

    public long CategoryId { get; set; }
}

public class Color : Entity
{
    public string? Hex { get; set; }

    public string? ImageFile { get; set; }

    public int Ordering { get; set; }

    public List<ColorTranslation> Translations { get; } = [];
}

public class ColorTranslation : Translation
{
    public long ColorId { get; set; }

    public string? Name { get; set; }
}

public class Size : Entity
{
    public int Ordering { get; set; }

    public List<SizeTranslation> Translations { get; } = [];
}

public class SizeTranslation : Translation
{
    public long SizeId { get; set; }

    public string? Name { get; set; }

    public string? Tag { get; set; }

    public string? Desc { get; set; }
}

public class Feature : Entity
{
    public bool IsActive { get; set; } = true;

    public int Ordering { get; set; }

    public List<FeatureTranslation> Translations { get; } = [];

    public List<FeatureValue> Values { get; } = [];
}

public class FeatureTranslation : Translation
{
    public long FeatureId { get; set; }

    public string? Name { get; set; }
}

public class FeatureValue : Entity
{
    public long FeatureId { get; set; }

    public List<FeatureValueTranslation> Translations { get; } = [];
}

public class FeatureValueTranslation : Translation
{
    public long FeatureValueId { get; set; }

    public string? Name { get; set; }
}

/// <summary>
/// An admin catalogue product or a provider's own product (<see cref="OwnerProviderUserId"/>). A pending edit is a
/// revision row of this table (<see cref="RevisionOfProductId"/>) so all product ids share one space (R-01 §7.1).
/// </summary>
public class Product : Entity, ISoftDeletable
{
    public long? OwnerProviderUserId { get; set; }

    public long? RevisionOfProductId { get; set; }

    /// <summary>pending, verified, rejected.</summary>
    public string VerificationStatus { get; set; } = "pending";

    public string? RejectedReason { get; set; }

    public long? ReviewedByUserId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>The dashboard's display order (<c>products.ordering</c>, nullable; S-036).</summary>
    public int? Ordering { get; set; }

    public string? Code { get; set; }

    public DateTime? DeletedAt { get; set; }

    public List<ProductTranslation> Translations { get; } = [];

    public List<ProductVariant> Variants { get; } = [];

    public List<ProductImage> Images { get; } = [];
}

public class ProductTranslation : Translation
{
    public long ProductId { get; set; }

    public string? Name { get; set; }

    public string? Desc { get; set; }

    public string? Slug { get; set; }
}

/// <summary>A sellable combination of options (was product_details).</summary>
public class ProductVariant : Entity, ISoftDeletable
{
    public long ProductId { get; set; }

    public long? ColorId { get; set; }

    public long? SizeId { get; set; }

    /// <summary>Feature value ids as a JSON array.</summary>
    public string? Features { get; set; }

    public int Quantity { get; set; }

    public int? LimitNum { get; set; }

    public decimal Price { get; set; }

    public decimal? OfferPrice { get; set; }

    public string? Code { get; set; }

    public DateTime? DeletedAt { get; set; }
}

public class ProductImage : Entity
{
    public long ProductId { get; set; }

    public long? ProductVariantId { get; set; }

    /// <summary>product, product_detail, size_guide.</summary>
    public string Option { get; set; } = "product";

    public string File { get; set; } = "";

    public int Sort { get; set; }
}

public class ProductCategory
{
    public long ProductId { get; set; }

    public long CategoryId { get; set; }
}

/// <summary>A provider sells a product (was provider_products).</summary>
public class ProviderListing : Entity
{
    public long ProviderUserId { get; set; }

    public long ProductId { get; set; }

    /// <summary>The provider shows the product (Laravel <c>provider_products.is_active</c>, default true).</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>The provider's sort position (Laravel <c>provider_products.ordering</c>, nullable).</summary>
    public int? Ordering { get; set; }

    public List<ProviderListingVariant> Variants { get; } = [];
}

/// <summary>What clients buy: the provider's price and stock for one variant (was provider_product_details).</summary>
public class ProviderListingVariant : Entity
{
    public long ProviderListingId { get; set; }

    public long ProductVariantId { get; set; }

    public int Quantity { get; set; }

    public decimal Price { get; set; }

    public bool IsOffer { get; set; }

    public decimal? PriceAfter { get; set; }

    public decimal? Percentage { get; set; }

    public int? LimitNum { get; set; }

    public string? Code { get; set; }

    public decimal RateAvg { get; set; }

    public int NumberOfRequest { get; set; }

    /// <summary>Concurrency token for stock changes (incremented on every stock update).</summary>
    public int Version { get; set; }
}

public class Rating : Entity
{
    public long OrderId { get; set; }

    public long UserId { get; set; }

    public long ProviderUserId { get; set; }

    public long ProviderListingVariantId { get; set; }

    public long? RateTitleId { get; set; }

    /// <summary>Laravel <c>rate</c> is a double (1–5, halves allowed); resources print it truncated to an integer.</summary>
    public decimal Rate { get; set; }

    public int? Emoji { get; set; }

    public string? Review { get; set; }

    public List<RatingImage> Images { get; } = [];
}

public class RatingImage : Entity
{
    public long RatingId { get; set; }

    public string File { get; set; } = "";
}

public class RateTitle : Entity
{
    public List<RateTitleTranslation> Translations { get; } = [];
}

public class RateTitleTranslation : Translation
{
    public long RateTitleId { get; set; }

    public string? Name { get; set; }
}
