using System.Text.RegularExpressions;
using Ewan.Application.Authorization;
using Ewan.Application.Errors;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Authorization;

/// <summary>R-03: the dashboard permission catalog, Laravel's permission rules and the gate.</summary>
[Trait("Category", "R03")]
public sealed partial class DashboardAuthorizationTests
{
    private static readonly DashboardPermissionCatalog Catalog = DashboardPermissionCatalog.Default;

    [Fact]
    public void The_catalog_covers_exactly_the_manifest_dashboard_routes()
    {
        var manifest = File.ReadAllLines(Path.Combine(RepoPaths.Root, "docs", "dotnet-migration", "route-story-manifest.md"))
            .Select(line => ManifestRow().Match(line))
            .Where(m => m.Success && (m.Groups[3].Value.StartsWith("/api/dashboard/", StringComparison.Ordinal)
                                      || m.Groups[3].Value.StartsWith("/api/v2/dashboard/", StringComparison.Ordinal)))
            .SelectMany(m => m.Groups[2].Value.Split('|').Where(v => v != "HEAD").Select(v => $"{v} {m.Groups[3].Value}"))
            .ToHashSet(StringComparer.Ordinal);

        var additions = File.ReadAllLines(Path.Combine(RepoPaths.Root, "docs", "architecture", "approved-route-additions.md"))
            .Select(line => AdditionRow().Match(line))
            .Where(m => m.Success && m.Groups[2].Value.StartsWith("/api/dashboard/", StringComparison.Ordinal))
            .Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}")
            .ToHashSet(StringComparer.Ordinal);

        Catalog.Routes.Select(r => $"{r.Method} {r.Uri}").Should().BeEquivalentTo(manifest.Concat(additions));
        manifest.Should().HaveCount(216, "194 V1 rows (five PUT|PATCH) and 16 V2 rows (one PUT|PATCH)");
        additions.Should().HaveCount(20, "F-01 delivery men: five resource routes (PUT and PATCH) and the active list; F-02 assign, unassign, sheet; F-03 mark delivered; F-04 vendors, statement, payout; F-05 cash pending, list, record, correct; G-06 client ban, unban");
    }

    [Theory]
    [InlineData("GET", "/api/dashboard/countries", "countries.index")]
    [InlineData("HEAD", "/api/dashboard/countries/{country}", "countries.show")]
    [InlineData("PATCH", "/api/dashboard/countries/{country}", "countries.update")]
    [InlineData("POST", "/api/dashboard/feature/{feature}/values", "feature.update")]
    [InlineData("DELETE", "/api/dashboard/feature/{feature}/values/{value}", "feature.destroy")]
    [InlineData("GET", "/api/dashboard/managers/{manager}/active", "managers.update")]
    [InlineData("POST", "/api/dashboard/notifications", "notifications.store")]
    [InlineData("POST", "/api/dashboard/charge/{user_id}", "wallet.update")]
    [InlineData("GET", "/api/dashboard/transactions/{user_id}", "wallet.index")]
    [InlineData("POST", "/api/v2/dashboard/products", "products.store")]
    [InlineData("PATCH", "/api/v2/dashboard/products/{product}/details/{detail}", "products.update")]
    [InlineData("POST", "/api/v2/dashboard/verification/products/{id}/verify", "products.update")]
    [InlineData("GET", "/api/v2/dashboard/verification/stats", "products.index")]
    [InlineData("PUT", "/api/v2/dashboard/slider/{id}", "slider.update")]
    public void Routes_map_to_laravel_permission_keys(string method, string uri, string key)
    {
        var route = Catalog.Find(method, uri)!;

        route.Access.Should().Be(DashboardAccess.Permission);
        route.Key.Should().Be(key);
    }

    [Theory]
    [InlineData("POST", "/api/dashboard/login", DashboardAccess.Anonymous)]
    [InlineData("POST", "/api/dashboard/logout", DashboardAccess.Authenticated)]
    [InlineData("GET", "/api/dashboard/profile", DashboardAccess.Staff)]
    [InlineData("GET", "/api/dashboard/get_my_permissions", DashboardAccess.Staff)]
    [InlineData("GET", "/api/dashboard/statistics", DashboardAccess.Staff)]
    [InlineData("GET", "/api/dashboard/notifications", DashboardAccess.Staff)]
    [InlineData("GET", "/api/dashboard/countries_without_pagination", DashboardAccess.Staff)]
    [InlineData("GET", "/api/dashboard/category_tree", DashboardAccess.Staff)]
    public void Session_and_self_service_routes_need_no_permission(string method, string uri, DashboardAccess access)
    {
        var route = Catalog.Find(method, uri)!;

        route.Access.Should().Be(access);
        route.Key.Should().BeNull();
    }

    [Fact]
    public void Unknown_routes_are_not_in_the_catalog()
    {
        Catalog.Find("GET", "/api/dashboard/no_such_route").Should().BeNull();
        Catalog.Find("GET", "countries").Should().BeNull();
    }

    [Fact]
    public void Malformed_catalogs_are_rejected()
    {
        FluentActions.Invoking(() => DashboardPermissionCatalog.Parse("null")).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => DashboardPermissionCatalog.Parse("""[{"method":"GET","uri":"/x","access":"permission","key":null}]"""))
            .Should().Throw<InvalidOperationException>().WithMessage("*/x*");
    }

    [Theory]
    [InlineData("countries.index", "countries.index", true)]
    [InlineData("countries.update", "countries.index", true)]
    [InlineData("countries.destroy", "countries.index", true)]
    [InlineData("countries.index", "countries.show", true)]
    [InlineData("countries.update", "countries.show", false)]
    [InlineData("countries.store", "countries.index", false)]
    [InlineData("countries.index", "countries.update", false)]
    [InlineData("cities.update", "countries.index", false)]
    [InlineData("countries.index", "nodot", false)]
    public void Keys_grant_with_laravels_implications(string granted, string required, bool allowed) =>
        PermissionRules.Grants(new HashSet<string>([granted], StringComparer.Ordinal), required).Should().Be(allowed);

    [Fact]
    public void Only_active_unbanned_staff_pass_and_superadmin_needs_no_keys()
    {
        var countries = Catalog.Find("GET", "/api/dashboard/countries")!;
        var profile = Catalog.Find("GET", "/api/dashboard/profile")!;
        var login = Catalog.Find("POST", "/api/dashboard/login")!;

        PermissionRules.Allows(Staff("admin", "countries.index"), countries).Should().BeTrue();
        PermissionRules.Allows(Staff("accountant", "orders.index"), countries).Should().BeFalse();
        PermissionRules.Allows(Staff("superadmin"), countries).Should().BeTrue();
        PermissionRules.Allows(Staff("accountant"), profile).Should().BeTrue();
        PermissionRules.Allows(Staff(null), countries).Should().BeFalse("a staff user without a role has no keys");
        PermissionRules.Allows(Staff("superadmin") with { AccountType = "client" }, profile).Should().BeFalse();
        PermissionRules.Allows(Staff("superadmin") with { AccountType = "provider" }, countries).Should().BeFalse();
        PermissionRules.Allows(Staff("superadmin") with { IsActive = false }, profile).Should().BeFalse();
        PermissionRules.Allows(Staff("superadmin") with { IsBanned = true }, profile).Should().BeFalse();
        PermissionRules.Allows(null, profile).Should().BeFalse();
        PermissionRules.Allows(null, login).Should().BeTrue();

        // Q-05 (QC F305): any valid token signs out, whatever the account.
        var logout = Catalog.Find("POST", "/api/dashboard/logout")!;
        PermissionRules.Allows(Staff("superadmin") with { AccountType = "client" }, logout).Should().BeTrue();
        PermissionRules.Allows(Staff("admin") with { IsActive = false }, logout).Should().BeTrue();
    }

    [Fact]
    public async Task The_gate_refuses_unmapped_routes_and_unpermitted_users_and_authenticates_only_when_needed()
    {
        var directory = new FakeStaff { [7] = Staff("accountant", "orders.index"), [8] = Staff("superadmin") };
        var gate = new DashboardGate(Catalog, directory);
        var asked = 0;
        Func<CancellationToken, Task<ulong>> user(ulong id) => _ => { asked++; return Task.FromResult(id); };
        var ct = CancellationToken.None;

        directory[9] = Staff("admin", "orders.index") with { AccountType = "client" };
        directory[10] = Staff("admin", "orders.index") with { IsActive = false };
        await gate.CheckAsync("POST", "/api/dashboard/login", user(7), ct);
        asked.Should().Be(0, "login is anonymous");
        await gate.CheckAsync("GET", "/api/dashboard/orders", user(7), ct);
        await gate.CheckAsync("GET", "/api/dashboard/role", user(8), ct);
        await Refused(() => gate.CheckAsync("GET", "/api/dashboard/role", user(7), ct));

        // Q-05 (QC F305): an account the dashboard does not serve is signed out (401); logout takes any token.
        await SignedOut(() => gate.CheckAsync("GET", "/api/dashboard/orders", user(99), ct));
        await SignedOut(() => gate.CheckAsync("GET", "/api/dashboard/orders", user(9), ct));
        await SignedOut(() => gate.CheckAsync("GET", "/api/dashboard/profile", user(10), ct));
        await gate.CheckAsync("POST", "/api/dashboard/logout", user(9), ct);
        await gate.CheckAsync("POST", "/api/dashboard/logout", user(99), ct);
        await Refused(() => gate.CheckAsync("GET", "/api/dashboard/not_in_catalog", user(8), ct));
        await Refused(() => gate.CheckAsync("GET", null, user(8), ct));
        await FluentActions.Awaiting(() => gate.CheckAsync("GET", "/api/dashboard/orders", null!, ct)).Should().ThrowAsync<ArgumentNullException>();
    }

    private static async Task SignedOut(Func<Task> act) => await act.Should().ThrowAsync<UnauthenticatedException>();

    private static async Task Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<HttpStatusException>()).Which.StatusCode.Should().Be(403);

    private static StaffFacts Staff(string? role, params string[] keys) =>
        new("staff", IsActive: true, IsBanned: false, role, new HashSet<string>(keys, StringComparer.Ordinal));

    [GeneratedRegex(@"^\| (\S+) \| (.+?) \| `([^`]+)` \| `([^`]+)` \|\s*$")]
    private static partial Regex ManifestRow();

    [GeneratedRegex(@"^\| ([A-Z]+) \| `([^`]+)` \| ")]
    private static partial Regex AdditionRow();

    private sealed class FakeStaff : Dictionary<ulong, StaffFacts>, IStaffDirectory
    {
        public Task<StaffFacts?> FindAsync(ulong userId, CancellationToken cancellationToken) =>
            Task.FromResult(TryGetValue(userId, out var facts) ? facts : null);
    }
}
