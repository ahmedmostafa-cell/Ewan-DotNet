using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Staff;

/// <summary>
/// S-030 behaviour the seed-agnostic goldens cannot reach: the superadmin/role mapping, the menu of a role with
/// permissions, files, the per-type phone index, refused roles, list filters, soft deletes and the user list counts.
/// </summary>
[Trait("Category", "S030")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class StaffEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 300;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<string> SuperAdminAsync()
    {
        var (status, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["token"]!.GetValue<string>();
    }

    private async Task<long> RoleAsync(string slug)
    {
        await using var db = api.CreateContext();
        return await db.Roles.Where(r => r.Slug == slug).Select(r => r.Id).FirstAsync(Ct);
    }

    /// <summary>A staff account with a known password, logged in unless it cannot be.</summary>
    private async Task<(User User, string? Token)> StaffAsync(string? roleSlug = "admin", Action<User>? arrange = null)
    {
        var n = Next();
        var user = new User
        {
            AccountType = AccountTypes.Staff,
            FullName = "Staff " + n,
            Email = "staff" + n + "@ewan.test",
            PhoneCode = "966",
            Phone = "513" + n,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            Gender = "male",
            RoleId = roleSlug is null ? null : await RoleAsync(roleSlug),
        };
        arrange?.Invoke(user);
        await using (var db = api.CreateContext())
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = user.Email, ["password"] = Password });
        return (user, status == HttpStatusCode.OK ? body["data"]!["token"]!.GetValue<string>() : null);
    }

    private static JsonObject ManagerBody(string n, long role) => new()
    {
        ["full_name"] = "Manager " + n,
        ["password"] = Password,
        ["password_confirmation"] = Password,
        ["phone_code"] = "966",
        ["phone"] = "0514" + n,
        ["email"] = "manager" + n + "@ewan.test",
        ["is_active"] = 1,
        ["gender"] = "female",
        ["role_id"] = role,
    };

    [Fact]
    public async Task Login_refuses_wrong_passwords_inactive_and_banned_staff_and_non_staff_emails()
    {
        var (super, superBody) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        super.Should().Be(HttpStatusCode.OK);
        superBody["data"]!["user_type"]!.GetValue<string>().Should().Be("superadmin");
        superBody["messages"]!.GetValue<string>().Should().Be("login successfully");

        var (wrong, wrongBody) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = "nope-nope" });
        (wrong, wrongBody["data"]).Should().Be((HttpStatusCode.Forbidden, (JsonNode?)null));

        var (inactive, _) = await StaffAsync(arrange: u => (u.IsActive, u.PhoneCode) = (false, ""));
        var (status, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = inactive.Email, ["password"] = Password });
        status.Should().Be(HttpStatusCode.Forbidden);
        body["messages"]!.GetValue<string>().Should().Be("The account is not activated");
        body["data"]!["phone_code"].Should().BeNull("an empty phone code prints null here");
        body["data"]!.AsObject().ContainsKey("token").Should().BeFalse();

        var (banned, _) = await StaffAsync(arrange: u => u.IsBanned = true);
        (await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = banned.Email, ["password"] = Password })).Status.Should().Be(HttpStatusCode.Forbidden);

        var (client, clientBody) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "client1@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        client.Should().Be(HttpStatusCode.UnprocessableEntity);
        clientBody["errors"]!.AsObject().Select(e => e.Key).Should().Equal("email");
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task The_superadmin_has_no_role_but_every_permission_while_a_manager_sees_its_role_menu()
    {
        var super = await SuperAdminAsync();
        var (_, profile) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/profile", token: super);
        (profile["data"]!["user_type"]!.GetValue<string>(), profile["data"]!["role"]).Should().Be(("superadmin", (JsonNode?)null));

        // Q-05 (QC F317): the superadmin holds every permission and sees the whole side bar (Laravel: 422 and []).
        int all, allControl;
        await using (var db = api.CreateContext())
        {
            (all, allControl) = (await db.Permissions.CountAsync(Ct), await db.Permissions.CountAsync(p => p.IsControlPermission, Ct));
        }

        var (mine, mineBody) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/get_my_permissions", token: super);
        (mine, mineBody["data"]!.AsArray().Count).Should().Be((HttpStatusCode.OK, all));
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/get_my_control_permissions", token: super)).Body["data"]!.AsArray().Should().HaveCount(allControl);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/admin_side_bar", token: super)).Body.AsArray().Should().NotBeEmpty();

        var (manager, token) = await StaffAsync(arrange: u => u.AvatarFile = "staff-face.png");
        int granted, control, menu;
        await using (var db = api.CreateContext())
        {
            var ids = await db.Roles.Where(r => r.Id == manager.RoleId).SelectMany(r => r.Permissions.Select(p => p.PermissionId)).ToListAsync(Ct);
            granted = ids.Count;
            control = await db.Permissions.CountAsync(p => ids.Contains(p.Id) && p.IsControlPermission, Ct);
            menu = await db.Permissions.CountAsync(p => ids.Contains(p.Id) && p.ShowInSideBar, Ct);
        }

        var (_, own) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/profile", token: token);
        own["data"]!["user_type"]!.GetValue<string>().Should().Be("admin");
        own["data"]!["avatar"]!.GetValue<string>().Should().EndWith("/images/user/staff-face.png");
        var permissions = own["data"]!["role"]!["permission"]!.AsArray();
        permissions.Should().HaveCount(granted);
        permissions[0]!["is_control_permission"]!.GetValue<long>().Should().BeOneOf(0, 1);
        permissions[0]!["permission_category"]!.GetValue<string>().Should().NotBeEmpty();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/get_my_permissions", token: token)).Body["data"]!.AsArray().Should().HaveCount(granted);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/get_my_control_permissions", token: token)).Body["data"]!.AsArray().Should().HaveCount(control);
        var labels = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/admin_side_bar", token: token, locale: "ar")).Body.AsArray();
        labels.SelectMany(l => l!["categories"]!.AsArray()).SelectMany(c => c!["permissions"]!.AsArray()).Should().HaveCount(menu);

        var (roleless, roleToken) = await StaffAsync(roleSlug: null);
        roleless.RoleId.Should().BeNull();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/profile", token: roleToken)).Body["data"]!["role"].Should().BeNull();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/get_my_permissions", token: roleToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "a manager without a role holds nothing");
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/admin_side_bar", token: roleToken)).Body.AsArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Profile_update_writes_the_account_replaces_the_avatar_and_checks_its_rules()
    {
        var (user, token) = await StaffAsync(arrange: u => u.AvatarFile = "old-staff.png");
        var oldFile = Path.Combine(api.StorageRoot, "public", "images", "user", "old-staff.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldFile)!);
        await File.WriteAllBytesAsync(oldFile, [1], Ct);

        // No phone code: the rule uses the sent country's (Egypt: 10 digits).
        var (status, body) = await api.PostFormAsync("/api/dashboard/update_profile",
            [("full_name", "Staff Renamed"), ("email", "renamed" + user.Phone + "@ewan.com"), ("phone", "01012" + user.Phone[3..]), ("country_id", "2"), ("gender", "female"),
             ("password", "Changed12"), ("password_confirmation", "Changed12")], "avatar", token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["message"]!.GetValue<string>().Should().Be("تم حفظ البيانات بنجاح", "Q-03 (F404): Laravel printed the raw key");
        File.Exists(oldFile).Should().BeFalse("the replaced avatar is deleted");
        await using (var db = api.CreateContext())
        {
            var stored = await db.Users.FirstAsync(u => u.Id == user.Id, Ct);
            (stored.FullName, stored.Gender, stored.PhoneCode).Should().Be(("Staff Renamed", "female", "966"));
            LaravelPasswordHasher.Check("Changed12", stored.Password).Should().BeTrue();
            stored.AvatarFile.Should().NotBe("old-staff.png");
        }

        var (cleared, clearedBody) = await api.PostAsync("/api/dashboard/update_profile", new JsonObject
        {
            ["full_name"] = "Staff Again",
            ["email"] = "again" + user.Phone + "@ewan.com",
            ["phone_code"] = null,
            ["phone"] = "1012" + user.Phone[3..],
            ["country_id"] = 2,
            ["gender"] = "male",
        }, token);
        cleared.Should().Be(HttpStatusCode.OK, clearedBody.ToJsonString());
        clearedBody["data"]!["phone_code"]!.GetValue<string>().Should().BeEmpty("a sent null phone code stores ''");

        // unique:users,phone,NULL,id,phone_code,<auth id>: only a phone stored with the account id as its code collides.
        var (other, _) = await StaffAsync();
        var holder = "51" + user.Phone[4..] + "77";
        var takenEmail = "taken" + other.Phone + "@ewan.com";
        await using (var db = api.CreateContext())
        {
            await db.Users.Where(u => u.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Phone, holder)
                .SetProperty(u => u.PhoneCode, user.Id.ToString(CultureInfo.InvariantCulture)).SetProperty(u => u.Email, takenEmail), Ct);
        }

        var (taken, takenBody) = await api.PostAsync("/api/dashboard/update_profile", new JsonObject
        {
            ["full_name"] = "Staff Again",
            ["email"] = "free" + other.Phone + "@x.com",
            ["phone_code"] = "966",
            ["phone"] = holder,
            ["gender"] = "male",
        }, token);
        taken.Should().Be(HttpStatusCode.UnprocessableEntity);
        takenBody["errors"]!.AsObject().Select(e => e.Key).Should().Equal("phone");

        var (email, emailBody) = await api.PostAsync("/api/dashboard/update_profile", new JsonObject
        {
            ["full_name"] = "Staff Again",
            ["email"] = takenEmail,
            ["phone_code"] = "966",
            ["phone"] = user.Phone,
            ["gender"] = "male",
        }, token);
        email.Should().Be(HttpStatusCode.UnprocessableEntity);
        emailBody["errors"]!.AsObject().Select(e => e.Key).Should().Equal("email");
    }

    [Fact]
    public async Task Change_password_checks_the_current_one()
    {
        var (user, token) = await StaffAsync();
        var (wrong, body) = await api.PostAsync("/api/dashboard/change_password", new JsonObject
        {
            ["password"] = "not-mine",
            ["new_password"] = "Newpass12",
            ["new_password_confirmation"] = "Newpass12",
        }, token);
        wrong.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!["password"]![0]!.GetValue<string>().Should().Be("The current password is incorrect");

        var (ok, _) = await api.PostAsync("/api/dashboard/change_password", new JsonObject
        {
            ["password"] = Password,
            ["new_password"] = "Newpass12",
            ["new_password_confirmation"] = "Newpass12",
        }, token);
        ok.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = user.Email, ["password"] = "Newpass12" })).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Managers_list_filters_by_keyword_and_activity_without_the_superadmin()
    {
        var super = await SuperAdminAsync();
        var (inactive, _) = await StaffAsync(arrange: u => u.IsActive = false);
        var (roleless, _) = await StaffAsync(roleSlug: null);

        async Task<List<long>> Ids(string query) =>
            (await api.SendAsync(HttpMethod.Get, "/api/dashboard/managers" + query, token: super)).Body["data"]!.AsArray().Select(m => m!["id"]!.GetValue<long>()).ToList();

        var all = await Ids("");
        all.Should().Contain(roleless.Id).And.NotContain(1);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/managers", token: super)).Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(25);
        (await Ids("?keyword=" + inactive.Phone)).Should().Equal(inactive.Id);
        (await Ids("?keyword=client1@ewan")).Should().BeEmpty("decision 3: the keyword stays within managers");
        (await Ids("?keyword=0&active=0")).Should().Contain(inactive.Id, "a falsy keyword and a falsy active filter nothing");
        (await Ids("?active=1&keyword=" + inactive.Phone)).Should().BeEmpty();
        (await Ids("?active=abc&keyword=" + inactive.Phone)).Should().Equal([inactive.Id], "MySQL compares 'abc' as 0");
        (await Ids("?active=2&keyword=" + inactive.Phone)).Should().BeEmpty();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/managers_without_pagination", token: super)).Body["data"]!.AsArray()
            .Select(m => m!["user_type"]!.GetValue<string>()).Should().OnlyContain(t => t == "admin");
    }

    [Fact]
    public async Task Store_update_activate_and_delete_a_manager()
    {
        var super = await SuperAdminAsync();
        var admin = await RoleAsync("admin");
        var superRole = await RoleAsync("superadmin");
        var n = Next();

        var (refused, refusedBody) = await api.PostAsync("/api/dashboard/managers", ManagerBody(n, superRole), super);
        refused.Should().Be(HttpStatusCode.UnprocessableEntity, "decision 4: the superadmin role is not offered");
        refusedBody["errors"]!.AsObject().Select(e => e.Key).Should().Equal("role_id");
        var textRole = ManagerBody(n, admin);
        textRole["role_id"] = "admin";
        (await api.PostAsync("/api/dashboard/managers", textRole, super)).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("role_id");
        var unknownCode = ManagerBody(n, admin);
        unknownCode["phone_code"] = "999";
        (await api.PostAsync("/api/dashboard/managers", unknownCode, super)).Status.Should().Be(HttpStatusCode.InternalServerError);

        var form = ManagerBody(n, admin).Select(p => (p.Key, p.Value!.ToString())).Append(("lat", "24.123456")).ToList();
        var (status, body) = await api.PostFormAsync("/api/dashboard/managers", form, "avatar", super);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["token"]!.GetValue<string>().Should().NotBeEmpty();
        body["data"]!["avatar"]!.GetValue<string>().Should().Contain("/images/user/");
        var id = body["data"]!["id"]!.GetValue<long>();
        await using (var db = api.CreateContext())
        {
            var stored = await db.Users.FirstAsync(u => u.Id == id, Ct);
            (stored.AccountType, stored.RoleId, stored.Lat, stored.Lng, stored.IsActive).Should().Be((AccountTypes.Staff, (long?)admin, (double?)24.1235, (double?)null, true));
        }

        // Same code and phone: the validator lets it through (sic), the per-type phone index answers Laravel's catch.
        var twin = ManagerBody(Next(), admin);
        twin["phone"] = "0514" + n;
        var (duplicate, duplicateBody) = await api.PostAsync("/api/dashboard/managers", twin, super);
        (duplicate, duplicateBody["message"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "Not registered, please try again"));

        var update = ManagerBody(n, admin);
        update.Remove("password");
        update.Remove("password_confirmation");
        update["phone_code"] = null;
        update["lat"] = null;
        var (updated, updatedBody) = await api.SendAsync(HttpMethod.Put, $"/api/dashboard/managers/{id}", update, super);
        updated.Should().Be(HttpStatusCode.OK, updatedBody.ToJsonString());
        updatedBody["data"]!["phone_code"]!.GetValue<string>().Should().BeEmpty();
        await using (var db = api.CreateContext())
        {
            var stored = await db.Users.FirstAsync(u => u.Id == id, Ct);
            stored.Lat.Should().BeNull("profile_date always writes the coordinates");
            LaravelPasswordHasher.Check(Password, stored.Password).Should().BeTrue("no password keeps the old one");
        }

        var other = ManagerBody(Next(), admin);
        (await api.SendAsync(HttpMethod.Put, "/api/dashboard/managers/abc", other, super)).Body["message"]!.GetValue<string>().Should().Be("Not registered, please try again");
        (await api.SendAsync(HttpMethod.Patch, "/api/dashboard/managers/1", other, super)).Body["message"]!.GetValue<string>().Should().Be("This user is not a store");
        long clientId;
        await using (var db = api.CreateContext())
        {
            clientId = await db.Users.Where(u => u.AccountType == AccountTypes.Client).Select(u => u.Id).FirstAsync(Ct);
        }

        (await api.SendAsync(HttpMethod.Patch, $"/api/dashboard/managers/{clientId}", other, super)).Body["message"]!.GetValue<string>().Should().Be("This user is not a store");

        (await api.SendAsync(HttpMethod.Get, $"/api/dashboard/managers/{id}abc", token: super)).Body["data"]!["id"]!.GetValue<long>().Should().Be(id, "MySQL reads '5abc' as 5");
        (await api.SendAsync(HttpMethod.Get, $"/api/dashboard/managers/{clientId}", token: super)).Status.Should().Be(HttpStatusCode.NotFound);
        var (off, offBody) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/managers/{id}/active?is_active=0&deactivate_reason=Leave", token: super);
        (off, offBody["data"]!["is_active"]!.GetValue<bool>()).Should().Be((HttpStatusCode.OK, false));
        var (on, onBody) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/managers/{id}/active?is_active=1", token: super);
        (on, onBody["data"]!["is_active"]!.GetValue<bool>()).Should().Be((HttpStatusCode.OK, true));
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/managers/abc/active?is_active=1", token: super)).Body["message"]!.GetValue<string>()
            .Should().Be("No query results for model [App\\Models\\User] abc");

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/managers/{id}", token: super)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == id, Ct)).DeletedAt.Should().NotBeNull("decision: soft delete");
        }

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/managers/{id}", token: super)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Users_lists_clients_and_providers_with_their_own_order_counts()
    {
        var super = await SuperAdminAsync();
        long clientId, providerId;
        int clientOrders, providerOrders;
        await using (var db = api.CreateContext())
        {
            clientId = await db.Orders.Select(o => o.UserId).FirstAsync(Ct);
            providerId = await db.Orders.Select(o => o.ProviderUserId).FirstAsync(Ct);
            clientOrders = await db.Orders.CountAsync(o => o.UserId == clientId, Ct);
            providerOrders = await db.Orders.CountAsync(o => o.ProviderUserId == providerId, Ct);
        }

        var users = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/users", token: super)).Body["data"]!.AsArray();
        users.Select(u => u!["user_type"]!.GetValue<string>()).Distinct().Should().BeEquivalentTo(["client", "provider"]);
        users.Single(u => u!["id"]!.GetValue<long>() == clientId)!["number_of_orders"]!.GetValue<long>().Should().Be(clientOrders);
        users.Single(u => u!["id"]!.GetValue<long>() == providerId)!["number_of_orders"]!.GetValue<long>().Should().Be(providerOrders);
    }
}
