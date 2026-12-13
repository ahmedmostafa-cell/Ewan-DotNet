using System.Globalization;
using Ewan.Infrastructure.Seeding;

// Usage: dotnet run --project tools/Ewan.Seeder -- reset --yes [--scale small|medium|large] [--seed 42] [--catalog demo|building]
//        dotnet run --project tools/Ewan.Seeder -- seed [--scale ...] [--seed ...]
// Connection: environment variable ConnectionStrings__Ewan. Refuses Production (R-02 FR-002).
var command = args.FirstOrDefault() ?? "";
var yes = args.Contains("--yes");
var scale = Enum.TryParse<SeedScale>(Option("--scale") ?? "small", ignoreCase: true, out var parsed) ? parsed : SeedScale.Small;
var seed = int.TryParse(Option("--seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : 42;
var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");

var refusal = SeedGuard.Refusal(command, yes, environment);
if (refusal is not null)
{
    Console.Error.WriteLine(refusal);
    return 2;
}

var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Ewan");
if (string.IsNullOrWhiteSpace(connection))
{
    Console.Error.WriteLine("Set ConnectionStrings__Ewan to the local/dev database.");
    return 2;
}

var catalog = Option("--catalog") ?? SeedOptions.DemoCatalogName;
if (catalog is not (SeedOptions.DemoCatalogName or SeedOptions.BuildingCatalogName))
{
    Console.Error.WriteLine($"Unknown catalog '{catalog}'. Use '{SeedOptions.DemoCatalogName}' or '{SeedOptions.BuildingCatalogName}'.");
    return 2;
}

var options = SeedOptions.For(scale, seed) with { Catalog = catalog };
try
{
    var report = command == SeedGuard.Reset
        ? await SimulationSeeder.ResetAndSeedAsync(connection, options, CancellationToken.None)
        : await SimulationSeeder.SeedEmptyAsync(connection, options, CancellationToken.None);

    Console.WriteLine($"Seeded (catalog {catalog}, scale {scale}, seed {seed}) in {report.Elapsed.TotalSeconds:0.0}s:");
    foreach (var (table, count) in report.Counts)
    {
        Console.WriteLine($"  {table,-28} {count}");
    }

    Console.WriteLine();
    Console.WriteLine($"Demo logins (test-only password: {SimulationSeeder.DemoPassword}):");
    foreach (var login in report.Logins)
    {
        Console.WriteLine($"  {login.Role,-11} {login.PhoneCode} {login.Phone}  {login.Email}");
    }

    return 0;
}
catch (InvalidOperationException refused)
{
    Console.Error.WriteLine(refused.Message);
    return 2;
}

string? Option(string name)
{
    var at = Array.IndexOf(args, name);
    return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
}
