using System.Text.Json;

namespace Ewan.Infrastructure.Seeding;

/// <summary>The texts the seeder writes into records. The defaults are the original simulation texts, unchanged.</summary>
internal sealed record SeedTexts
{
    public string StoreLocation { get; init; } = "Simulation store";
    public string BanReason { get; init; } = "Simulation: repeated fake orders";
    public string HomeAddressName { get; init; } = "Home";
    public string BuildingPrefix { get; init; } = "Building ";
    public string ProductRejectReason { get; init; } = "Images do not match the description.";
    public string BankName { get; init; } = "Simulation Bank";
    public string WithdrawalRejectNote { get; init; } = "IBAN does not match the store owner.";
    public string PayoutNote { get; init; } = "Monthly settlement (simulation).";
    public string CategoryCoupon { get; init; } = "STYLE20";
    public IReadOnlyList<string> ReturnReasons { get; init; } = ["Size does not fit."];
    public IReadOnlyList<string> RatingReviews { get; init; } = ["Good quality (simulation)."];
    public IReadOnlyList<string> AgentNames { get; init; } = SeedData.AgentNames;
    public SeedContact Contact { get; init; } = new("Question", "When will my order arrive? (simulation)");
}

internal sealed record SeedContact(string Title, string Message);

internal sealed record CatalogName(string NameAr, string NameEn);

internal sealed record CatalogCity(string NameAr, string NameEn, decimal ShippingPrice, IReadOnlyList<CatalogName> Districts);

internal sealed record CatalogCountry(string NameAr, string NameEn, string PhoneCode, string ShortName, int PhoneDigits, IReadOnlyList<CatalogCity> Cities);

internal sealed record CatalogColor(string Key, string NameAr, string NameEn, string Hex);

internal sealed record CatalogSize(string Key, string NameAr, string NameEn);

internal sealed record CatalogFeature(string NameAr, string NameEn, IReadOnlyDictionary<string, CatalogName> Values);

internal sealed record CatalogVariant(string Size, string Color, decimal Price, decimal? OfferPrice, int Quantity);

internal sealed record CatalogProduct(
    string Code, string Slug, string NameAr, string NameEn, string DescAr, string DescEn,
    decimal Price, decimal? OfferPrice, int Quantity, string Material, IReadOnlyList<string> Images, IReadOnlyList<CatalogVariant>? Variants);

internal sealed record CatalogSubCategory(string NameAr, string NameEn, string Slug, string Image, IReadOnlyList<CatalogProduct> Products);

/// <summary>A main category. Colour and size are flags of the root (the product save reads the root, G-04 C9); sub-categories carry none.</summary>
internal sealed record CatalogCategory(string NameAr, string NameEn, string Slug, string Image, bool HaveColor, bool HaveSize, IReadOnlyList<CatalogSubCategory> Children);

internal sealed record CatalogStore(string NameAr, string NameEn, string MainCategory, string Image);

internal sealed record CatalogSlider(string TitleAr, string TitleEn, string Type, string Target, string ImageAr, string ImageEn);

internal sealed record CatalogBlock(string TitleAr, string TitleEn, string DescAr, string DescEn);

/// <summary>The catalogue's texts: the record texts plus the bilingual lists.</summary>
internal sealed record CatalogTexts
{
    public required string StoreLocation { get; init; }
    public required string BanReason { get; init; }
    public required string HomeAddressName { get; init; }
    public required string BuildingPrefix { get; init; }
    public required string ProductRejectReason { get; init; }
    public required string BankName { get; init; }
    public required string WithdrawalRejectNote { get; init; }
    public required string PayoutNote { get; init; }
    public required string CategoryCoupon { get; init; }
    public required IReadOnlyList<string> ReturnReasons { get; init; }
    public required IReadOnlyList<string> RatingReviews { get; init; }
    public required IReadOnlyList<string> AgentNames { get; init; }
    public required SeedContact Contact { get; init; }
    public required IReadOnlyList<CatalogName> ClientRejectReasons { get; init; }
    public required IReadOnlyList<CatalogName> ProviderRejectReasons { get; init; }
    public required IReadOnlyList<CatalogName> RateTitles { get; init; }
    public required IReadOnlyDictionary<string, IReadOnlyList<CatalogBlock>> Content { get; init; }

    public SeedTexts ToSeedTexts() => new()
    {
        StoreLocation = StoreLocation,
        BanReason = BanReason,
        HomeAddressName = HomeAddressName,
        BuildingPrefix = BuildingPrefix,
        ProductRejectReason = ProductRejectReason,
        BankName = BankName,
        WithdrawalRejectNote = WithdrawalRejectNote,
        PayoutNote = PayoutNote,
        CategoryCoupon = CategoryCoupon,
        ReturnReasons = ReturnReasons,
        RatingReviews = RatingReviews,
        AgentNames = AgentNames,
        Contact = Contact,
    };
}

/// <summary>The building-materials and finishings catalogue, read from the embedded file Catalogs/building-catalog.json.</summary>
internal sealed record BuildingCatalog(
    CatalogCountry Country,
    IReadOnlyList<CatalogColor> Colors,
    IReadOnlyList<CatalogSize> Sizes,
    CatalogFeature MaterialFeature,
    IReadOnlyList<CatalogCategory> Categories,
    IReadOnlyList<CatalogStore> Stores,
    IReadOnlyList<CatalogSlider> Sliders,
    CatalogTexts Texts)
{
    private const string Resource = "Ewan.Infrastructure.Seeding.Catalogs.building-catalog.json";

    public static BuildingCatalog Load()
    {
        using var stream = typeof(BuildingCatalog).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException("Missing embedded seed catalog: " + Resource);
        return JsonSerializer.Deserialize<BuildingCatalog>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Empty seed catalog: " + Resource);
    }
}
