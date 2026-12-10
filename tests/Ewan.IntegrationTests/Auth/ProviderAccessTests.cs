using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Auth;

/// <summary>
/// Q-02 provider access and scoping: only provider accounts open a store (QC F201); a self-registered store waits for an
/// admin (E6); a banned or deactivated account is refused on every request (F203); a provider reads only its own
/// listings and products (F214, F218); a staff member touches only their own notifications (F311). Each fact refuses the
/// forbidden case and keeps the legitimate one working.
/// </summary>
[Trait("Category", "Q02")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProviderAccessTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _phone = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NextPhone() => "513" + Interlocked.Increment(ref _phone).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<User> AccountAsync(string accountType, bool store = false, Action<User>? arrange = null)
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var phone = NextPhone();
        var user = new User
        {
            AccountType = accountType,
            FullName = "Q02 " + phone,
            Email = "q02-" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Locale = "en",
        };
        arrange?.Invoke(user);
        if (store)
        {
            user.Provider = new Provider { StoreName = "Q02 Store " + phone, Email = "q02-s" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 };
        }

        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user;
    }

    private static JsonObject LoginBody(User user, string password = Password) => new()
    {
        ["phone"] = user.Phone,
        ["password"] = password,
        ["country_id"] = user.CountryId,
        ["device_token"] = "q02-" + user.Phone,
        ["type"] = "android",
    };

    private async Task<string> TokenAsync(string app, User user, string password = Password)
    {
        var (status, body) = await api.PostAsync($"/api/{app}/login", LoginBody(user, password));
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["token"]!.GetValue<string>();
    }

    private async Task<(long Id, string Token)> SuperadminAsync()
    {
        var (status, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        await using var db = api.CreateContext();
        return (await db.Users.Where(u => u.Email == "superadmin@ewan.test").Select(u => u.Id).SingleAsync(Ct), body["data"]!["token"]!.GetValue<string>());
    }

    private async Task<JsonObject> StoreBodyAsync()
    {
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var city = await db.Cities.FirstAsync(c => c.CountryId == saudi.Id, Ct);
        var district = await db.Districts.FirstAsync(d => d.CityId == city.Id, Ct);
        var category = await db.Categories.Where(c => c.ParentId != null).OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        var phone = NextPhone();
        return new JsonObject
        {
            ["store_name"] = "Q02 Shop " + phone,
            ["email"] = "q02-shop" + phone + "@ewan.test",
            ["country_id"] = saudi.Id,
            ["phone"] = phone,
            ["category_ids"] = new JsonArray(category),
            ["city_id"] = city.Id,
            ["district_id"] = district.Id,
        };
    }

    private async Task<(User User, string Token)> SeededProviderAsync(Func<IQueryable<User>, IQueryable<User>> pick)
    {
        await using var db = api.CreateContext();
        var user = await pick(db.Users.Where(u => u.AccountType == AccountTypes.Provider && u.IsActive && !u.IsBanned)).OrderBy(u => u.Id).FirstAsync(Ct);
        return (user, await TokenAsync("provider", user, SimulationSeeder.DemoPassword));
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task A_client_account_is_refused_by_the_provider_portal_and_cannot_open_a_store()
    {
        // F201: Laravel answered a client "complete your register" with a usable token; the portal then opened the store form.
        var client = await AccountAsync(AccountTypes.Client);
        var (status, body) = await api.PostAsync("/api/provider/login", LoginBody(client));
        status.Should().Be(HttpStatusCode.OK, "the staff answer's shape, which the portal shows as a message");
        body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "message");
        (body["status"]!.GetValue<string>(), body["data"], body["message"]!.GetValue<string>()).Should().Be(("fail", (JsonNode?)null, "This account is not a store account"));
        (await api.PostAsync("/api/provider/login", LoginBody(client), locale: "ar")).Body["message"]!.GetValue<string>().Should().Be("هذا الحساب ليس حساب متجر");

        // A banned client and a staff account without a store are refused the same way (neither gets the register token).
        var banned = await AccountAsync(AccountTypes.Client, arrange: u => (u.IsBanned, u.BanReason) = (true, "Abuse"));
        (await api.PostAsync("/api/provider/login", LoginBody(banned))).Body["message"]!.GetValue<string>().Should().Be("This account is not a store account");
        var staff = await AccountAsync(AccountTypes.Staff);
        (status, body) = await api.PostAsync("/api/provider/login", LoginBody(staff));
        (status, body["message"]!.GetValue<string>(), body["token"]).Should().Be((HttpStatusCode.OK, "Trying to sign up for admin account", (JsonNode?)null));

        // The wrong password is still the 402 it was.
        (await api.PostAsync("/api/provider/login", LoginBody(client, "Wrong123!"))).Status.Should().Be((HttpStatusCode)402);

        // Step 2 refuses a client token from the client app; nothing is created. Q-05 (Q02-N1): every authenticated store
        // route refuses a non-store account with ProviderMiddleware's 401 (Q-02 answered 403 on this route alone).
        var clientToken = await TokenAsync("client", client);
        (status, body) = await api.PostAsync("/api/provider/second_step_for_register", await StoreBodyAsync(), clientToken);
        status.Should().Be(HttpStatusCode.Unauthorized, body.ToJsonString());
        (body["status"]!.GetValue<string>(), body["data"], body["message"]!.GetValue<string>()).Should().Be(("fail", (JsonNode?)null, "These sign-in details are not for a store account"));
        await using (var db = api.CreateContext())
        {
            (await db.Providers.AnyAsync(p => p.UserId == client.Id, Ct)).Should().BeFalse();
            (await db.Users.Where(u => u.Id == client.Id).Select(u => u.AccountType).SingleAsync(Ct)).Should().Be(AccountTypes.Client);
        }

        // The legitimate path: a provider account without a store still gets the register token and completes step 2.
        var provider = await AccountAsync(AccountTypes.Provider);
        (status, body) = await api.PostAsync("/api/provider/login", LoginBody(provider));
        (status, body["register_complete_step"]!.GetValue<long>()).Should().Be((HttpStatusCode.Forbidden, 1));
        (status, body) = await api.PostAsync("/api/provider/second_step_for_register", await StoreBodyAsync(), body["token"]!.GetValue<string>());
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
    }

    [Fact]
    public async Task A_self_registered_store_stays_hidden_and_signed_out_until_an_admin_activates_it()
    {
        // E6: Laravel put a new store live at once. Now it waits; the admin activates it from the provider form.
        var provider = await AccountAsync(AccountTypes.Provider);
        var registerToken = (await api.PostAsync("/api/provider/login", LoginBody(provider))).Body["token"]!.GetValue<string>();
        var store = await StoreBodyAsync();
        var (status, body) = await api.PostAsync("/api/provider/second_step_for_register", store, registerToken);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["provider_data"]!["store_name"]!.GetValue<string>().Should().Be(store["store_name"]!.GetValue<string>(), "the answer is unchanged");
        var storeToken = body["data"]!["token"]!.GetValue<string>();

        (status, body) = await api.PostAsync("/api/provider/login", LoginBody(provider));
        status.Should().Be(HttpStatusCode.Forbidden);
        (body["message"]!.GetValue<string>(), body["is_active"]!.GetValue<bool>(), body["is_ban"]!.GetValue<bool>()).Should().Be(("The account is not activated", false, false));
        body["is_verify"].Should().BeNull("a verified account is not asked for a code");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: storeToken)).Status.Should().Be(HttpStatusCode.Forbidden);

        async Task<bool> ListedAsync()
        {
            var (_, list) = await api.SendAsync(HttpMethod.Get, "/api/client/providers");
            var (_, search) = await api.SendAsync(HttpMethod.Get, "/api/client/products/search?type=provider&name=" + Uri.EscapeDataString(store["store_name"]!.GetValue<string>()));
            var inList = list["data"]!.AsArray().Any(s => s!["user_id"]!.GetValue<long>() == provider.Id);
            var inSearch = search["data"]!.AsArray().Any(s => s!["user_id"]!.GetValue<long>() == provider.Id);
            inSearch.Should().Be(inList);
            return inList;
        }

        (await ListedAsync()).Should().BeFalse();
        (await api.SendAsync(HttpMethod.Get, "/api/client/providers/" + provider.Id)).Status.Should().Be(HttpStatusCode.NotFound);

        // Seeded (approved) stores are unaffected.
        long seeded;
        await using (var db = api.CreateContext())
        {
            seeded = await db.Providers.Where(p => db.Users.Any(u => u.Id == p.UserId && u.IsActive && !u.IsBanned)).OrderBy(p => p.Id).Select(p => p.UserId).FirstAsync(Ct);
        }

        var (_, all) = await api.SendAsync(HttpMethod.Get, "/api/client/providers");
        all["data"]!.AsArray().Select(s => s!["user_id"]!.GetValue<long>()).Should().Contain(seeded);
        (await api.SendAsync(HttpMethod.Get, "/api/client/providers/" + seeded)).Status.Should().Be(HttpStatusCode.OK);

        // The admin activates the store with the provider form's switch (PUT dashboard/provider/{id}, is_active = 1).
        var (_, admin) = await SuperadminAsync();
        (status, body) = await api.SendAsync(HttpMethod.Put, "/api/dashboard/provider/" + provider.Id, new JsonObject { ["is_active"] = 1, ["category_ids"] = store["category_ids"]!.DeepClone() }, admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());

        (await api.PostAsync("/api/provider/login", LoginBody(provider))).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: storeToken)).Status.Should().Be(HttpStatusCode.OK);
        (await ListedAsync()).Should().BeTrue();
        (await api.SendAsync(HttpMethod.Get, "/api/client/providers/" + provider.Id)).Status.Should().Be(HttpStatusCode.OK);

        // Step 2 again (an approved store editing its sign-up data) leaves the account active.
        var again = await StoreBodyAsync();
        (await api.PostAsync("/api/provider/second_step_for_register", again, storeToken)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Users.Where(u => u.Id == provider.Id).Select(u => u.IsActive).SingleAsync(Ct)).Should().BeTrue();
        }
    }

    [Fact]
    public async Task A_provider_or_client_banned_or_deactivated_while_signed_in_is_refused_on_the_next_request()
    {
        // F203: Laravel checked ban and activation only at login.
        var provider = await AccountAsync(AccountTypes.Provider, store: true);
        var token = await TokenAsync("provider", provider);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: token)).Status.Should().Be(HttpStatusCode.OK);

        await api.SqlAsync($"UPDATE users SET is_banned = 1, ban_reason = 'Fake orders' WHERE id = {provider.Id}");
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: token);
        status.Should().Be(HttpStatusCode.Forbidden);
        body.ToJsonString().Should().Be("{\"status\":\"fail\",\"data\":null,\"message\":\"The account is banned by admin Fake orders\",\"is_active\":true,\"is_ban\":true}",
            "login's banned answer");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/orders", token: token)).Status.Should().Be(HttpStatusCode.Forbidden);

        await api.SqlAsync($"UPDATE users SET is_banned = 0, is_active = 0 WHERE id = {provider.Id}");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: token, locale: "ar");
        (status, body["message"]!.GetValue<string>(), body["is_active"]!.GetValue<bool>()).Should().Be((HttpStatusCode.Forbidden, "الحساب غير مفعل", false));

        // Signing out still works for a refused account.
        (status, body) = await api.PostAsync("/api/provider/logout", new JsonObject { ["device_token"] = "q02-" + provider.Phone, ["type"] = "android" }, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());

        // Reactivated: a new session works.
        await api.SqlAsync($"UPDATE users SET is_active = 1 WHERE id = {provider.Id}");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/profile", token: await TokenAsync("provider", provider))).Status.Should().Be(HttpStatusCode.OK);

        // The client app gets the same answers.
        var client = await AccountAsync(AccountTypes.Client);
        var clientToken = await TokenAsync("client", client);
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: clientToken)).Status.Should().Be(HttpStatusCode.OK);
        await api.SqlAsync($"UPDATE users SET is_banned = 1 WHERE id = {client.Id}");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: clientToken);
        (status, body["is_ban"]!.GetValue<bool>()).Should().Be((HttpStatusCode.Forbidden, true));
        await api.SqlAsync($"UPDATE users SET is_banned = 0 WHERE id = {client.Id}");
        (await api.SendAsync(HttpMethod.Get, "/api/client/profile", token: clientToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Provider_product_details_take_the_product_id_and_show_only_the_stores_own_listing()
    {
        // F214: the portal links /products/show/{product id}; Laravel read the number as any store's listing id.
        long store = 0, product = 0, listing = 0, foreign = 0, notAProduct = 0;
        await using (var db = api.CreateContext())
        {
            var listings = await db.ProviderListings.Select(l => new { l.Id, l.ProviderUserId, l.ProductId }).ToListAsync(Ct);
            foreach (var mine in listings.GroupBy(l => l.ProviderUserId))
            {
                var products = mine.Select(l => l.ProductId).ToHashSet();
                var other = listings.FirstOrDefault(l => !products.Contains(l.ProductId));
                var idOnly = mine.FirstOrDefault(l => !products.Contains(l.Id));
                if (other is not null && idOnly is not null)
                {
                    (store, product, listing, foreign, notAProduct) = (mine.Key, mine.First().ProductId, mine.First().Id, other.ProductId, idOnly.Id);
                    break;
                }
            }
        }

        store.Should().NotBe(0, "the seed has stores with different products");
        var (_, token) = await SeededProviderAsync(users => users.Where(u => u.Id == store));

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/products/" + product, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        (body["data"]!["id"]!.GetValue<long>(), body["data"]!["product_id"]!.GetValue<long>()).Should().Be((listing, product));

        (await api.SendAsync(HttpMethod.Get, "/api/provider/products/" + foreign, token: token)).Status.Should().Be(HttpStatusCode.NotFound, "another store's product");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/products/" + notAProduct, token: token)).Status.Should().Be(HttpStatusCode.NotFound,
            "a listing id is no longer read as one");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/products/abc", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_own_product_edit_form_loads_only_the_stores_own_products()
    {
        // F218: Laravel loaded any product into the edit form (saving was already refused).
        long owner, mine, theirs;
        await using (var db = api.CreateContext())
        {
            var owned = await db.Products.Where(p => p.OwnerProviderUserId != null && p.RevisionOfProductId == null)
                .Select(p => new { p.Id, Owner = p.OwnerProviderUserId!.Value }).ToListAsync(Ct);
            var first = owned.First();
            (owner, mine, theirs) = (first.Owner, first.Id, owned.First(p => p.Owner != first.Owner).Id);
        }

        var (_, token) = await SeededProviderAsync(users => users.Where(u => u.Id == owner));
        foreach (var prefix in new[] { "/api/provider/own_products/", "/api/v2/provider/own_products/" })
        {
            var (status, body) = await api.SendAsync(HttpMethod.Get, prefix + mine, token: token);
            status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
            body["data"]!["id"]!.GetValue<long>().Should().Be(mine);

            (status, body) = await api.SendAsync(HttpMethod.Get, prefix + theirs, token: token);
            status.Should().Be(HttpStatusCode.NotFound);
            (body["status"]!.GetValue<string>(), body["message"]!.GetValue<string>(), body["data"]).Should().Be(("fail", "No data found", (JsonNode?)null));
        }
    }

    [Fact]
    public async Task A_staff_member_shows_reads_and_deletes_only_their_own_notifications()
    {
        // F311: S-052 took any staff member's notification; FE-28 says the caller's own.
        var (admin, token) = await SuperadminAsync();
        long otherStaff;
        await using (var db = api.CreateContext())
        {
            otherStaff = await db.Users.Where(u => u.AccountType == AccountTypes.Staff && u.Id != admin).Select(u => u.Id).FirstAsync(Ct);
        }

        async Task<string> NotifyAsync(long user)
        {
            await using var db = api.CreateContext();
            var row = new Notification
            {
                Uuid = Guid.NewGuid(),
                UserId = user,
                Type = @"App\Notifications\ManagementNotification",
                Data = "{\"notify_type\":\"management\",\"title\":{\"ar\":\"ع\",\"en\":\"T\"},\"body\":{\"ar\":\"ن\",\"en\":\"B\"}}",
                CreatedAt = DateTime.UtcNow,
            };
            db.Notifications.Add(row);
            await db.SaveChangesAsync(Ct);
            return row.Uuid.ToString("D");
        }

        async Task<(DateTime? ReadAt, bool Exists)> StateAsync(string id)
        {
            await using var db = api.CreateContext();
            var row = await db.Notifications.Where(n => n.Uuid == Guid.Parse(id)).Select(n => new { n.ReadAt }).SingleOrDefaultAsync(Ct);
            return (row?.ReadAt, row is not null);
        }

        var theirs = await NotifyAsync(otherStaff);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications/" + theirs, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.PostAsync("/api/dashboard/" + theirs + "/read_notification", null, token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/notifications/" + theirs, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await StateAsync(theirs)).Should().Be(((DateTime?)null, true), "another staff member's notification is neither read nor deleted");

        var mine = await NotifyAsync(admin);
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications/" + mine, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["is_readed"]!.GetValue<bool>().Should().BeTrue();
        var other = await NotifyAsync(admin);
        (await api.PostAsync("/api/dashboard/" + other + "/read_notification", null, token)).Status.Should().Be(HttpStatusCode.OK);
        (await StateAsync(other)).ReadAt.Should().NotBeNull();
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/notifications/" + mine, token: token)).Status.Should().Be(HttpStatusCode.OK);
        (await StateAsync(mine)).Exists.Should().BeFalse();
    }
}
