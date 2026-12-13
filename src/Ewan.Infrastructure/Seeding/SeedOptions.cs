namespace Ewan.Infrastructure.Seeding;

public enum SeedScale
{
    Small,
    Medium,
    Large,
}

/// <summary>How much to generate (R-02 FR-001, FR-003). Counts grow with the scale; the seed fixes every random choice.</summary>
public sealed record SeedOptions(SeedScale Scale, int Seed, int Providers, int Clients, int ProductsPerCategory, int Checkouts, int DeliveryAgents)
{
    /// <summary>The <see cref="Catalog"/> value for the building-materials and finishings catalogue.</summary>
    public const string BuildingCatalogName = "building";

    /// <summary>The <see cref="Catalog"/> value for the original simulation data (the default).</summary>
    public const string DemoCatalogName = "demo";

    public string Catalog { get; init; } = DemoCatalogName;

    /// <summary>All seeded history lies in the 30 days after this instant (UTC).</summary>
    public static readonly DateTime Origin = new(2026, 11, 1, 6, 0, 0, DateTimeKind.Utc);

    public static SeedOptions For(SeedScale scale, int seed) => scale switch
    {
        SeedScale.Medium => new(scale, seed, Providers: 20, Clients: 150, ProductsPerCategory: 8, Checkouts: 600, DeliveryAgents: 10),
        SeedScale.Large => new(scale, seed, Providers: 60, Clients: 800, ProductsPerCategory: 20, Checkouts: 3000, DeliveryAgents: 30),
        _ => new(scale, seed, Providers: 6, Clients: 30, ProductsPerCategory: 3, Checkouts: 90, DeliveryAgents: 4),
    };
}

public sealed record DemoLogin(string Role, string PhoneCode, string Phone, string? Email);

public sealed record SeedReport(IReadOnlyList<DemoLogin> Logins, IReadOnlyDictionary<string, int> Counts, TimeSpan Elapsed);
