using Ewan.API.Compat.Auth;
using Ewan.Application.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Ewan.Application.Identity;

namespace Ewan.UnitTests.Identity;

/// <summary>Q-05: permission names (F307), codes (E5) and token lifetime (E7) at the unit level.</summary>
[Trait("Category", "Q05")]
public sealed class StaffAuthFixesUnitTests
{
    private const string Secret = "q05-secret";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_764_851_400);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    [Theory]
    [InlineData("countries.index", "countries.index")]
    [InlineData("countries/.GET", "countries.index")]
    [InlineData("countries/.POST", "countries.store")]
    [InlineData("countries/*/.GET", "countries.show")]
    [InlineData("countries/*/.PUT", "countries.update")]
    [InlineData("countries/*/.PATCH", "countries.update")]
    [InlineData("countries/.PUT", "countries.update")]
    [InlineData("countries/.DELETE", "countries.update")]
    [InlineData("countries/*/.DELETE", "countries.destroy")]
    [InlineData("cashout-requests/*/accept/.POST", "withdrawals.update")]
    [InlineData("cashout_requests/.GET", "withdrawals.index")]
    [InlineData("settings/*/.PUT", "settings.store")]
    [InlineData("settings/*/.DELETE", null)]
    [InlineData("nothing/.GET", null)]
    [InlineData("bulk1.index", null)]
    [InlineData("COUNTRIES/.GET", null)]
    [InlineData(null, null)]
    public void Legacy_names_resolve_to_the_key_they_meant_and_others_to_nothing(string? name, string? key) =>
        PermissionNames.Resolve(name, DashboardPermissionCatalog.Default).Should().Be(key);

    [Fact]
    public void Only_provider_routes_are_store_routes()
    {
        static RouteEndpoint Route(string pattern) => new(_ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0, null, pattern);

        LaravelAuthFilter.IsStoreRoute(Route("/api/provider/profile")).Should().BeTrue();
        LaravelAuthFilter.IsStoreRoute(Route("api/v2/provider/own_products")).Should().BeTrue();
        LaravelAuthFilter.IsStoreRoute(Route("/api/client/profile")).Should().BeFalse();
        LaravelAuthFilter.IsStoreRoute(Route("/api/providers/{id}")).Should().BeFalse("the client app's store page");
        LaravelAuthFilter.IsStoreRoute(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Pattern(), 0, null, "no text")).Should().BeFalse();
        LaravelAuthFilter.IsStoreRoute(new Endpoint(null, null, "not a route")).Should().BeFalse();
        LaravelAuthFilter.IsStoreRoute(null).Should().BeFalse();
    }

    [Fact]
    public void Resolving_needs_a_catalog() =>
        FluentActions.Invoking(() => PermissionNames.Resolve("x", null!)).Should().Throw<ArgumentNullException>();

    [Fact]
    public void Codes_are_random_in_laravels_range_unless_fixed_and_shown_only_when_exposed()
    {
        var random = new OtpCodes(new OtpOptions());
        Enumerable.Range(0, 200).Select(_ => random.Next()).Should().OnlyContain(c => c >= 1111 && c <= 9999).And.HaveCountGreaterThan(1)
            .And.Subject.Distinct().Should().HaveCountGreaterThan(1, "not a fixed code");
        random.Shown(4321L).Should().BeNull();

        var dev = new OtpCodes(new OtpOptions { ExposeCodes = true, FixedCode = 1111 });
        (dev.Next(), dev.Shown(1111L)).Should().Be((1111L, (object?)1111L));
    }

    [Fact]
    public void Tokens_carry_exp_and_expire_with_their_lifetime()
    {
        var token = LaravelJwt.Encode(LaravelJwt.UserClaims("i", 5, Now, "jti-1", Day), Secret);
        var fresh = LaravelJwt.Decode(token, Secret, Now.AddHours(23), Day);
        (fresh.Valid, fresh.ExpiresAt).Should().Be((true, Now.Add(Day)));
        LaravelJwt.Decode(token, Secret, Now.AddDays(2), Day).Failure.Should().Be("expired");
        LaravelJwt.Decode(token, Secret, Now.AddDays(2)).Failure.Should().Be("expired", "an exp is honoured with or without a lifetime");
    }

    [Fact]
    public void Laravel_era_tokens_without_exp_live_one_lifetime_from_iat()
    {
        var legacy = LaravelJwt.Encode(LaravelJwt.UserClaims("i", 5, Now, "jti-2"), Secret);
        var within = LaravelJwt.Decode(legacy, Secret, Now.AddHours(1), Day);
        (within.Valid, within.ExpiresAt).Should().Be((true, Now.Add(Day)));
        LaravelJwt.Decode(legacy, Secret, Now.AddDays(2), Day).Failure.Should().Be("expired");

        var unlimited = LaravelJwt.Decode(legacy, Secret, Now.AddYears(5));
        (unlimited.Valid, unlimited.ExpiresAt).Should().Be((true, (DateTimeOffset?)null), "no lifetime: tymon's never-expiring rule");

        var ageless = LaravelJwt.Encode([new("sub", "5"), new("jti", "j")], Secret);
        LaravelJwt.Decode(ageless, Secret, Now, Day).Failure.Should().Be("expired", "a token that cannot show its age counts as old");
    }
}
