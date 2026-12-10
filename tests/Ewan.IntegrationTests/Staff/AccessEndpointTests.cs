using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Staff;

/// <summary>
/// S-031 behaviour the seed-agnostic goldens cannot reach: the hidden superadmin role, role links (repeats, sync), bulk
/// permission rows (partial saves, scalar titles, unique back routes) and permission deletes with role links.
/// </summary>
[Trait("Category", "S031")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class AccessEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private static int _sequence = 500;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => Interlocked.Increment(ref _sequence).ToString(CultureInfo.InvariantCulture);

    private async Task<string> SuperAdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private async Task<long[]> PermissionIdsAsync(int count)
    {
        await using var db = api.CreateContext();
        return await db.Permissions.OrderBy(p => p.Id).Select(p => p.Id).Take(count).ToArrayAsync(Ct);
    }

    private async Task<long> RoleIdAsync(string englishName)
    {
        await using var db = api.CreateContext();
        return await db.Roles.Where(r => r.Translations.Any(t => t.Locale == "en" && t.Name == englishName)).Select(r => r.Id).SingleAsync(Ct);
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task Role_routes_hide_the_superadmin_role_link_permissions_once_and_delete_only_unused_roles()
    {
        var token = await SuperAdminAsync();
        long superRole;
        await using (var db = api.CreateContext())
        {
            superRole = await db.Roles.Where(r => r.Slug == "superadmin").Select(r => r.Id).SingleAsync(Ct);
        }

        var listed = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/role_not_paginated", token: token)).Body["data"]!.AsArray().Select(r => r!["id"]!.GetValue<long>());
        listed.Should().NotContain(superRole, "decision 1: Laravel has no superadmin role");
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/role", token: token)).Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(25);
        (await api.SendAsync(HttpMethod.Get, $"/api/dashboard/role/{superRole}", token: token)).Status.Should().Be(HttpStatusCode.NotFound);

        var ids = await PermissionIdsAsync(3);
        var name = "Auditor " + Next();
        var (created, _) = await api.PostAsync("/api/dashboard/role", new JsonObject
        {
            ["permission_ids"] = new JsonArray(ids[0], ids[0], ids[1]),
            ["ar"] = new JsonObject { ["name"] = "مدقق " + name },
            ["en"] = new JsonObject { ["name"] = name },
        }, token);
        created.Should().Be(HttpStatusCode.OK);
        var id = await RoleIdAsync(name);
        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/role/{id}", token: token);
        shown["data"]!["permission"]!.AsArray().Select(p => p!["id"]!.GetValue<long>()).Should().Equal(ids[0], ids[1]);

        var (updated, _) = await api.SendAsync(HttpMethod.Put, $"/api/dashboard/role/{id}abc", new JsonObject
        {
            ["permission_ids"] = new JsonArray(ids[1].ToString(CultureInfo.InvariantCulture), ids[2]),
            ["ar"] = new JsonObject { ["name"] = "مدقق ٢" },
            ["en"] = new JsonObject { ["name"] = name + " 2" },
        }, token);
        updated.Should().Be(HttpStatusCode.OK, "MySQL reads '5abc' as 5");
        (await api.SendAsync(HttpMethod.Get, $"/api/dashboard/role/{id}", token: token, locale: "ar")).Body["data"]!["permission"]!.AsArray()
            .Select(p => p!["id"]!.GetValue<long>()).Should().Equal(ids[1], ids[2]);

        // Q-05 (QC F309): a role a manager holds keeps Laravel's refusal; once unused it is deleted (Laravel never deleted).
        long holder;
        await using (var db = api.CreateContext())
        {
            var manager = new User { AccountType = AccountTypes.Staff, FullName = "Holder " + name, Email = "holder" + Next() + "@ewan.test", PhoneCode = "966", Phone = "519" + Next(), Password = "x", RoleId = id };
            db.Users.Add(manager);
            await db.SaveChangesAsync(Ct);
            holder = manager.Id;
        }

        var (refused, body) = await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/role/{id}", token: token);
        (refused, body["status"]!.GetValue<string>(), body["message"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.UnprocessableEntity, "success", "This role is assigned to managers and cannot be deleted"));
        await using (var db = api.CreateContext())
        {
            (await db.Roles.AnyAsync(r => r.Id == id, Ct)).Should().BeTrue();
            await db.Users.Where(u => u.Id == holder).ExecuteDeleteAsync(Ct);
        }

        var (deleted, done) = await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/role/{id}", token: token);
        (deleted, done["status"]!.GetValue<string>(), done["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "success", "Role deleted successfully"));
        await using (var db = api.CreateContext())
        {
            (await db.Roles.AnyAsync(r => r.Id == id, Ct)).Should().BeFalse();
            (await db.RolePermissions.AnyAsync(rp => rp.RoleId == id, Ct)).Should().BeFalse("its permission links go with it");
        }

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/role/{superRole}", token: token)).Status.Should().Be(HttpStatusCode.NotFound, "the superadmin role stays hidden");
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task Bulk_permission_store_saves_rows_one_by_one_and_needs_unique_back_routes()
    {
        var token = await SuperAdminAsync();
        long category;
        string[] freed = ["about.index", "about.store", "about.show", "about.update", "about.destroy"];
        await using (var db = api.CreateContext())
        {
            category = await db.PermissionCategories.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);

            // Q-05 (QC F307): names are the catalog's keys, and the seed holds every key; this class's database frees five.
            await db.RolePermissions.Where(rp => freed.Contains(db.Permissions.First(p => p.Id == rp.PermissionId).BackRouteName)).ExecuteDeleteAsync(Ct);
            await db.Permissions.Where(p => freed.Contains(p.BackRouteName)).ExecuteDeleteAsync(Ct);
        }

        var (status, _) = await api.PostAsync("/api/dashboard/permission", new JsonObject
        {
            ["permission_category_id"] = category,
            ["back_route_names"] = new JsonArray("about.index", "about/.POST"),
            ["front_route_names"] = new JsonArray("about", "about/new"),
            ["titles"] = new JsonArray(new JsonObject { ["ar"] = new JsonObject { ["title"] = "عرض" }, ["en"] = "flat" }, "plain"),
            ["icons"] = new JsonArray(null, "fa-plus"),
            ["is_control_permissions"] = new JsonArray("1", "abc"),
            ["show_in_side_bar"] = new JsonArray(1, null),
        }, token);
        status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var rows = await db.Permissions.Include(p => p.Translations).Where(p => p.BackRouteName == "about.index" || p.BackRouteName == "about.store").OrderBy(p => p.Id).ToListAsync(Ct);
            rows.Select(p => p.BackRouteName).Should().Equal(["about.index", "about.store"], "the admin form's Laravel-era name about/.POST is saved as the key it meant");
            rows.Select(p => (p.Icon, p.IsControlPermission, p.ShowInSideBar, p.Translations.Count)).Should().Equal((null, true, true, 1), ("fa-plus", false, false, 0));
            rows[0].Translations.Single().Locale.Should().Be("ar", "a scalar locale entry adds no translation");
        }

        long untitled;
        await using (var db = api.CreateContext())
        {
            untitled = await db.Permissions.Where(p => p.BackRouteName == "about.store").Select(p => p.Id).SingleAsync(Ct);
        }

        var titled = new JsonObject
        {
            ["back_route_name"] = "about.store",
            ["front_route_name"] = "f",
            ["icon"] = "fa-edit",
            ["show_in_side_bar"] = 1,
            ["is_control_permission"] = 1,
            ["ar"] = new JsonObject { ["title"] = "عنوان جديد" },
            ["en"] = new JsonObject { ["title"] = "New title" },
        };
        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/permission/{untitled}", titled, token)).Status.Should().Be(HttpStatusCode.OK);
        var (_, edited) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/permission/{untitled}", token: token);
        (edited["data"]!["icon"]!.GetValue<string>(), edited["data"]!["en"]!["title"]!.GetValue<string>()).Should().Be(("fa-edit", "New title"), "the update adds the missing translations");
        titled["icon"] = null;
        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/permission/{untitled}", titled, token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendAsync(HttpMethod.Get, $"/api/dashboard/permission/{untitled}", token: token)).Body["data"]!["icon"].Should().BeNull();

        var (partial, _) = await api.PostAsync("/api/dashboard/permission", new JsonObject
        {
            ["permission_category_id"] = category,
            ["back_route_names"] = new JsonArray("about.show", "about/*/.PUT"),
            ["front_route_names"] = new JsonArray("a", "b"),
            ["titles"] = new JsonArray("t", "t"),
            ["icons"] = new JsonArray("i"),
            ["is_control_permissions"] = new JsonArray(0, 0),
            ["show_in_side_bar"] = new JsonArray(0, 0),
        }, token);
        partial.Should().Be(HttpStatusCode.InternalServerError, "icons[1] is undefined");
        await using (var db = api.CreateContext())
        {
            (await db.Permissions.CountAsync(p => p.BackRouteName == "about.show" || p.BackRouteName == "about.update", Ct)).Should().Be(1, "the first row was already saved");
        }

        var (missingTitle, _) = await api.PostAsync("/api/dashboard/permission", new JsonObject
        {
            ["permission_category_id"] = category,
            ["back_route_names"] = new JsonArray("about/*/.DELETE"),
            ["front_route_names"] = new JsonArray("m"),
            ["titles"] = new JsonArray(new JsonObject { ["en"] = new JsonObject { ["title"] = "x" } }),
            ["icons"] = new JsonArray("i"),
            ["is_control_permissions"] = new JsonArray(0),
            ["show_in_side_bar"] = new JsonArray(0),
        }, token);
        missingTitle.Should().Be(HttpStatusCode.InternalServerError, "titles[0]['ar'] is undefined");

        var (taken, takenBody) = await api.PostAsync("/api/dashboard/permission", new JsonObject
        {
            ["permission_category_id"] = category,
            ["back_route_names"] = new JsonArray("about.index", "about/*/.PUT", "about.update"),
            ["front_route_names"] = new JsonArray("x"),
            ["titles"] = new JsonArray("t"),
            ["icons"] = new JsonArray("i"),
            ["show_in_side_bar"] = new JsonArray(0),
        }, token);
        taken.Should().Be(HttpStatusCode.UnprocessableEntity, "decision 3: about.index is taken; about/*/.PUT and about.update are the same key twice");
        takenBody["errors"]!.AsObject().Select(e => e.Key).Should().Equal("back_route_names.0", "back_route_names.1", "back_route_names.2");
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task Permission_update_keeps_an_unsent_icon_refuses_a_taken_route_and_delete_unlinks_roles()
    {
        var token = await SuperAdminAsync();
        long permission, other;
        long[] roles;
        await using (var db = api.CreateContext())
        {
            var linked = await db.RolePermissions.GroupBy(rp => rp.PermissionId).Where(g => g.Count() > 1).Select(g => g.Key).FirstAsync(Ct);
            permission = linked;
            other = await db.Permissions.Where(p => p.Id != linked).Select(p => p.Id).FirstAsync(Ct);
            roles = await db.RolePermissions.Where(rp => rp.PermissionId == linked).Select(rp => rp.RoleId).ToArrayAsync(Ct);
        }

        string otherRoute, icon;
        await using (var db = api.CreateContext())
        {
            otherRoute = await db.Permissions.Where(p => p.Id == other).Select(p => p.BackRouteName).SingleAsync(Ct);
            icon = (await db.Permissions.Where(p => p.Id == permission).Select(p => p.Icon).SingleAsync(Ct))!;
        }

        JsonObject Body(string back) => new()
        {
            ["back_route_name"] = back,
            ["front_route_name"] = "f",
            ["show_in_side_bar"] = "1",
            ["is_control_permission"] = 0,
            ["ar"] = new JsonObject { ["title"] = "عنوان" },
            ["en"] = new JsonObject { ["title"] = "Title" },
        };
        var (taken, body) = await api.SendAsync(HttpMethod.Patch, $"/api/dashboard/permission/{permission}", Body(otherRoute), token);
        taken.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("back_route_name");
        (await api.SendAsync(HttpMethod.Put, "/api/dashboard/permission/999999", Body("x"), token)).Status.Should().Be(HttpStatusCode.NotFound, "binding comes before validation");

        // Q-05 (QC F307): the admin form sends a Laravel-era name; the permission keeps the key it stands for (it used to be
        // overwritten with the old name and grant nothing).
        string route;
        await using (var db = api.CreateContext())
        {
            route = await db.Permissions.Where(p => p.Id == permission).Select(p => p.BackRouteName).SingleAsync(Ct);
        }

        var legacy = route.Split('.') is [var resource, var action] ? resource + action switch
        {
            "index" => "/.GET",
            "store" => "/.POST",
            "show" => "/*/.GET",
            "destroy" => "/*/.DELETE",
            _ => "/*/.PUT",
        } : route;
        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/permission/{permission}", Body(legacy), token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            var stored = await db.Permissions.SingleAsync(p => p.Id == permission, Ct);
            (stored.BackRouteName, stored.Icon, stored.ShowInSideBar, stored.IsControlPermission).Should().Be((route, icon, true, false));
        }

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/permission/{permission}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.RolePermissions.AnyAsync(rp => rp.PermissionId == permission, Ct)).Should().BeFalse();
            (await db.Roles.CountAsync(r => roles.Contains(r.Id), Ct)).Should().Be(roles.Length, "the roles stay");
        }

        var groups = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/permission?page=1", token: token)).Body;
        groups["meta"]!["per_page"]!.GetValue<int>().Should().Be(15);
        groups["data"]!.AsArray().Should().OnlyContain(g => g!["permissions"]!.AsArray().Count > 0);
    }
}
