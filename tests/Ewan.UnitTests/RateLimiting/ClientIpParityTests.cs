using System.Text.Json.Nodes;
using Ewan.Application.RateLimiting;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.RateLimiting;

/// <summary>Spec S-010: <c>$request-&gt;ip()</c> after TrustProxies, recorded from Laravel (tools/compat/proxy-parity-probe.php).</summary>
[Trait("Category", "S010")]
public sealed class ClientIpParityTests
{
    private static readonly JsonArray Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "RateLimiting", "proxy-parity.expected.json")))!["cases"]!.AsArray();

    public static TheoryData<int> Indexes => new(Enumerable.Range(0, Cases.Count));

    [Theory]
    [MemberData(nameof(Indexes))]
    public void Client_ip_matches_laravel(int index)
    {
        var c = Cases[index]!;

        LaravelClientIp.Resolve((string)c["remote"]!, (string?)c["xff"], (string?)c["trusted"]).Should().Be((string)c["ip"]!, c.ToJsonString());
    }

    [Theory]
    [InlineData("127.0.0.1", "203.0.113.7:8080", "*", "203.0.113.7")]
    [InlineData("127.0.0.1", "[2001:db8::5]:443", "*", "2001:db8::5")]
    [InlineData("127.0.0.1", "[2001:db8::6", "*", "2001:db8::6")]
    [InlineData("127.0.0.1", "10.1.1.1, 10.2.2.2", "127.0.0.1,10.0.0.0/8", "10.1.1.1")]
    [InlineData("127.0.0.1", "01.2.3.4", "**", "127.0.0.1")]
    [InlineData("127.0.0.1", "", "*", "127.0.0.1")]
    [InlineData("127.0.0.1", "203.0.113.7", "not-an-ip,10.0.0.0/99", "127.0.0.1")]
    [InlineData(null, "203.0.113.7", "*", null)]
    [InlineData("unix-socket", "203.0.113.7", "*", "unix-socket")]
    public void Symfony_edge_rules_hold(string? remote, string? xff, string? trusted, string? expected) =>
        LaravelClientIp.Resolve(remote, xff, trusted).Should().Be(expected);
}
