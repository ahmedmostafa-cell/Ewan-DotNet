using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ewan.Application.Persistence;
using Ewan.ContractTests.Replay;
using Ewan.Golden;
using Ewan.Golden.Database;
using Ewan.Golden.Json;
using Ewan.Infrastructure.Writes;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.ContractTests.Writes;

/// <summary>
/// Spec S-014: each shared write primitive issues Laravel's statements in Laravel's order and leaves the same rows —
/// recorded from origin/release (tools/Ewan.GoldenRecorder --primitives-protocol) on the same seed and fixture.
/// </summary>
[Trait("Category", "S014")]
[Collection(ReplayGroup.Name)]
public sealed partial class WritePrimitivesParityTests(DotNetTarget target) : IClassFixture<DotNetTarget>
{
    private static readonly JsonObject Recorded = JsonNode.Parse(File.ReadAllText(Paths.Contract("Writes", "primitives.recorded.json")))!.AsObject();

    public static TheoryData<string> Cases => new(Recorded["cases"]!.AsArray().Select(c => (string)c!["name"]!));

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Primitive_matches_laravel(string name)
    {
        var ct = TestContext.Current.CancellationToken;
        var recorded = Recorded["cases"]!.AsArray().Single(c => (string)c!["name"]! == name)!;
        await target.ResetAsync(SeedLoader.Read(Paths.Contract("Seeds"), "full") + "\n" + (string)recorded["fixture"]!, ct);
        await using var connection = await target.OpenDatabaseAsync(ct);
        var before = await DatabaseSnapshot.TakeAsync(connection, ct);
        var statements = new List<string>();
        var writes = new LaravelWrites(target.Services.GetRequiredService<IEwanConnectionFactory>(), TimeProvider.System) { OnSql = statements.Add };

        await Run(writes, name, ct);

        var after = await DatabaseSnapshot.TakeAsync(connection, ct);
        statements.Select(s => Placeholder().Replace(s, "?")).Should().Equal(
            recorded["sql"]!.AsArray().Select(q => (string)q!["sql"]!).Where(s => !s.Contains("information_schema", StringComparison.Ordinal)), name);
        Normalise(JsonSerializer.SerializeToNode(DbDiffer.Diff(before, after), CanonicalJson.Options)!).Should().Be(Normalise(recorded["changes"]!), name);
    }

    private static Task Run(LaravelWrites writes, string name, CancellationToken ct) => name switch
    {
        "merge-cart-into-existing" or "merge-cart-capped-by-stock" => writes.MergeGuestCartAsync("guest-device-0001", 3, ct),
        "merge-cart-creates-user-cart" => writes.MergeGuestCartAsync("guest-device-0001", 4, ct),
        "merge-cart-unknown-guest" => writes.MergeGuestCartAsync("no-such-guest", 3, ct),
        "merge-favourites" => writes.MergeGuestFavouritesAsync("guest-device-0001", 3, ct),
        "phone-code-cascade" => writes.CascadePhoneCodeAsync("966", "967", ct),
        "stock-increment" => writes.IncrementProductDetailStockAsync(1, 1, 5, ct),
        "checkout-stock-assign" => writes.AssignCheckoutStockAsync(1, 1, 2, ct),
        "coupon-usage" => writes.IncrementCouponUsageAsync("WELCOME10", ct),
        "wallet-charge-existing" => writes.ChargeWalletAsync(3, "100", "chg_probe_0001", ct),
        "wallet-charge-creates-wallet" => writes.ChargeWalletAsync(7, "40.25", "chg_probe_0002", ct),
        _ => throw new InvalidOperationException("unmapped primitive case " + name),
    };

    /// <summary>Recording-time timestamps differ by nature; everything else must match.</summary>
    private static string Normalise(JsonNode changes) => Timestamp().Replace(CanonicalJson.Write(changes), "\"<timestamp>\"");

    [GeneratedRegex(@"@[A-Za-z]+")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"""20\d\d-\d\d-\d\d \d\d:\d\d:\d\d""")]
    private static partial Regex Timestamp();
}
