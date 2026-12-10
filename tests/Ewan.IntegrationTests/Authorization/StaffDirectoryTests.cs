using Ewan.Application.Authorization;
using Ewan.Application.Errors;
using Ewan.Infrastructure.Authorization;
using Ewan.IntegrationTests.Infrastructure;
using Ewan.IntegrationTests.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Authorization;

/// <summary>R-03: staff facts and the gate on the seeded new schema (roles, permission tree, grants).</summary>
[Trait("Category", "R03")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class StaffDirectoryTests(SeededDatabaseFixture db) : IClassFixture<SeededDatabaseFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_seeded_tree_covers_every_catalog_key_once()
    {
        await using var context = db.CreateContext();
        var catalogKeys = DashboardPermissionCatalog.Default.Routes.Where(r => r.Key is not null).Select(r => r.Key!).Distinct().ToList();

        (await context.Permissions.Select(p => p.BackRouteName).ToListAsync(Ct)).Should().BeEquivalentTo(catalogKeys);
        (await context.PermissionLabels.Select(l => l.Key).ToListAsync(Ct)).Should().Contain(["settings", "finance", "access"]);
        (await context.Set<Domain.Model.PermissionTranslation>().CountAsync(Ct)).Should().Be(catalogKeys.Count * 2);
    }

    [Fact]
    public async Task Roles_get_what_they_need_and_nothing_more()
    {
        await using var context = db.CreateContext();
        var gate = new DashboardGate(DashboardPermissionCatalog.Default, new StaffDirectory(context));
        var superadmin = await IdOf("superadmin");
        var admin = await IdOf("admin");
        var accountant = await IdOf("accountant");
        var client = await IdOf("client");

        await gate.CheckAsync("POST", "/api/dashboard/role", User(superadmin), Ct);
        await gate.CheckAsync("PUT", "/api/dashboard/countries/{country}", User(admin), Ct);
        await Refused(() => gate.CheckAsync("POST", "/api/dashboard/role", User(admin), Ct));
        await gate.CheckAsync("GET", "/api/dashboard/orders/{order}", User(accountant), Ct);
        await gate.CheckAsync("POST", "/api/dashboard/change_status/{Withdrawal_request_id}", User(accountant), Ct);
        await gate.CheckAsync("GET", "/api/dashboard/profile", User(accountant), Ct);
        await Refused(() => gate.CheckAsync("PUT", "/api/dashboard/countries/{country}", User(accountant), Ct));
        // Q-05 (QC F305): accounts the dashboard does not serve are signed out (401), not shown the 403 page.
        await FluentActions.Awaiting(() => gate.CheckAsync("GET", "/api/dashboard/profile", User(client), Ct)).Should().ThrowAsync<UnauthenticatedException>();
        await FluentActions.Awaiting(() => gate.CheckAsync("GET", "/api/dashboard/orders", User(999_999), Ct)).Should().ThrowAsync<UnauthenticatedException>();
    }

    [Fact]
    public async Task Facts_come_from_the_new_schema()
    {
        await using var context = db.CreateContext();
        var directory = new StaffDirectory(context);

        var accountant = (await directory.FindAsync(await IdOf("accountant"), Ct))!;
        accountant.AccountType.Should().Be("staff");
        accountant.RoleSlug.Should().Be("accountant");
        accountant.Keys.Should().Contain("withdrawals.update").And.NotContain("countries.update");
        var client = (await directory.FindAsync(await IdOf("client"), Ct))!;
        client.AccountType.Should().Be("client");
        client.RoleSlug.Should().BeNull();
        client.Keys.Should().BeEmpty();
        (await directory.FindAsync(ulong.MaxValue, Ct)).Should().BeNull();
    }

    private async Task<ulong> IdOf(string role)
    {
        var login = db.Report.Logins.Single(l => l.Role == role);
        await using var context = db.CreateContext();
        return (ulong)await context.Users.Where(u => u.Phone == login.Phone && u.PhoneCode == login.PhoneCode).Select(u => u.Id).SingleAsync(Ct);
    }

    private static Func<CancellationToken, Task<ulong>> User(ulong id) => _ => Task.FromResult(id);

    private static async Task Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<HttpStatusException>()).Which.StatusCode.Should().Be(403);
}
