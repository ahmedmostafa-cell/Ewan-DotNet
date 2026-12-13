using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.Application.Identity;
using Ewan.Application.SideEffects;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.IntegrationTests.Ratings;

/// <summary>
/// G-02: the store's rating list adds photos, rater and order (B3); the dashboard's a whole-star filter and the date window's
/// summary (B4); a new rating notifies the store once, in its locale (B5).
/// </summary>
[Trait("Category", "G02")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class RatingAdditionsTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string R = "/api/client/rates";
    private const string NewRate = @"App\Notifications\Rate\NewRateNotification";
    private static int _sequence = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Store S1 (token Seller) sells V1 (product "Rated a") and V2; Buyer has Order (V1 + V2) and Second (V1); Rival has RivalOrder (V1).</summary>
    private sealed record Shop(long Buyer, string BuyerName, string Token, long Rival, string RivalToken, long S1, string Seller, long V1, long V2, long Order, long Second,
        long RivalOrder, int N);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store)
    {
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Rater " + phone,
                Email = "rg" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Rated " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "rg-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var id = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);

        // Pushes go to devices; tests have no Firebase credentials.
        await read.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(Ct);
        return (id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "521" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, seller) = await AccountAsync(Phone(1), true);
        var (buyer, token) = await AccountAsync(Phone(3), false);
        var (rival, rivalToken) = await AccountAsync(Phone(4), false);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "RG" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Rated " + name, Slug = "rg-rated-" + name + n });
            product.Translations.Add(new ProductTranslation { Locale = "ar", Name = "مقيّم " + name, Slug = "rg-ar-rated-" + name + n });
            product.Variants.Add(new ProductVariant { Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb) = (Make("a"), Make("b"));
        db.Products.AddRange(pa, pb);
        await db.SaveChangesAsync(Ct);
        ProviderListingVariant List(Product p)
        {
            var listing = new ProviderListing
            {
                ProviderUserId = s1,
                ProductId = p.Id,
                Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = 50, Price = 10 } },
            };
            db.ProviderListings.Add(listing);
            return listing.Variants[0];
        }

        var (v1, v2) = (List(pa), List(pb));
        await db.SaveChangesAsync(Ct);
        Order Place(long user, params long[] variants)
        {
            var checkout = new Checkout { UserId = user, Code = "RG" + n + "-" + user + "-" + variants.Length };
            var order = new Order { UserId = user, ProviderUserId = s1, Status = "delivered", Total = 10 * variants.Length, ReceiptCode = checkout.Code };
            foreach (var variant in variants)
            {
                order.Items.Add(new OrderItem { ProviderListingVariantId = variant, Quantity = 1, Price = 10 });
            }

            checkout.Orders.Add(order);
            db.Checkouts.Add(checkout);
            return order;
        }

        var (first, second, theirs) = (Place(buyer, v1.Id, v2.Id), Place(buyer, v1.Id), Place(rival, v1.Id));
        await db.SaveChangesAsync(Ct);
        return new Shop(buyer, "Rater " + Phone(3), token, rival, rivalToken, s1, seller, v1.Id, v2.Id, first.Id, second.Id, theirs.Id, n);
    }

    private static JsonObject Rate(long order, long variant, object rate) =>
        new() { ["order_id"] = order, ["provider_product_detail_id"] = variant, ["rate"] = JsonValue.Create(rate) };

    private async Task<long> RateAsync(long order, long variant, object rate, string token)
    {
        var (status, body) = await api.PostAsync(R, Rate(order, variant, rate), token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["id"]!.GetValue<long>();
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static List<string> Keys(JsonNode? node) => node!.AsObject().Select(p => p.Key).ToList();

    [Fact]
    public async Task B3_the_stores_list_adds_the_photos_the_rater_and_the_order_and_the_clients_list_is_unchanged()
    {
        var s = await ShopAsync();
        var mine = await RateAsync(s.Order, s.V1, 5, s.Token);
        var theirs = await RateAsync(s.RivalOrder, s.V1, 3, s.RivalToken);
        await using (var db = api.CreateContext())
        {
            db.RatingImages.AddRange(new RatingImage { RatingId = mine, File = "p1.png" }, new RatingImage { RatingId = mine, File = "p2.png" });
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/my_rates", token: s.Seller);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var item = body["data"]!.AsArray().Single(r => r!["id"]!.GetValue<long>() == mine)!;
        Keys(item).Should().Equal("id", "provider_product", "rate_title", "rate", "review", "created_at", "images", "user", "order");
        item["images"]!.AsArray().Select(i => i!["url"]!.GetValue<string>()).Should()
            .SatisfyRespectively(u => u.Should().EndWith("images/provider_product_rates/p1.png"), u => u.Should().EndWith("images/provider_product_rates/p2.png"));
        Keys(item["user"]).Should().Equal("id", "full_name", "avatar");
        (item["user"]!["id"]!.GetValue<long>(), item["user"]!["full_name"]!.GetValue<string>()).Should().Be((s.Buyer, s.BuyerName));
        item["user"]!["avatar"]!.GetValue<string>().Should().EndWith("/dashboardAssets/images/backgrounds/avatar.jpg");
        item["order"]!.ToJsonString().Should().Be($"{{\"id\":{s.Order}}}");
        var other = body["data"]!.AsArray().Single(r => r!["id"]!.GetValue<long>() == theirs)!;
        other["images"]!.AsArray().Should().BeEmpty();
        other["order"]!["id"]!.GetValue<long>().Should().Be(s.RivalOrder);

        // A deleted rater is a null user; the rating and its order stay.
        await api.SqlAsync($"UPDATE users SET deleted_at = NOW() WHERE id = {s.Rival}");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/my_rates", token: s.Seller);
        status.Should().Be(HttpStatusCode.OK);
        other = body["data"]!.AsArray().Single(r => r!["id"]!.GetValue<long>() == theirs)!;
        other["user"].Should().BeNull();
        other["order"]!["id"]!.GetValue<long>().Should().Be(s.RivalOrder);

        // The client's own list is unchanged (decision 1).
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/my_rates", token: s.Token);
        status.Should().Be(HttpStatusCode.OK);
        Keys(body["data"]![0]).Should().Equal("id", "provider_product", "rate_title", "rate", "review", "created_at");
    }

    /// <summary>Four ratings (5, 4.5, 4 and 1) moved to a day of their own, so the window holds exactly them.</summary>
    private async Task<(Shop Shop, string Admin, string Day, long Five, long HalfFour, long Four, long One)> WindowAsync()
    {
        var s = await ShopAsync();
        var five = await RateAsync(s.Order, s.V1, 5, s.Token);
        var halfFour = await RateAsync(s.Order, s.V2, 4.5, s.Token);
        var four = await RateAsync(s.Second, s.V1, 4, s.Token);
        var one = await RateAsync(s.RivalOrder, s.V1, 1, s.RivalToken);
        var day = new DateTime(2001, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddDays(s.N);
        await using (var db = api.CreateContext())
        {
            var ids = new[] { five, halfFour, four, one };
            await db.Ratings.Where(r => ids.Contains(r.Id)).ExecuteUpdateAsync(u => u.SetProperty(r => r.CreatedAt, day), Ct);
        }

        return (s, await AdminAsync(), day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), five, halfFour, four, one);
    }

    private async Task<JsonNode> DashboardAsync(string admin, string day, string query)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/rates?from_date={day}&to_date={day}{query}", token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body;
    }

    private static List<long> Ids(JsonNode body) => body["data"]!.AsArray().Select(r => r!["id"]!.GetValue<long>()).ToList();

    [Fact]
    public async Task B4_the_dashboard_filters_by_whole_star_one_or_many_and_ignores_invalid_stars()
    {
        var (_, admin, day, five, halfFour, four, one) = await WindowAsync();

        Ids(await DashboardAsync(admin, day, "")).Should().BeEquivalentTo([five, halfFour, four, one]);
        Ids(await DashboardAsync(admin, day, "&rate=")).Should().HaveCount(4, "an empty rate is no filter");
        Ids(await DashboardAsync(admin, day, "&rate=5")).Should().Equal(five);
        Ids(await DashboardAsync(admin, day, "&rate=4")).Should().BeEquivalentTo([halfFour, four], "4.5 is a four-star rating (n ≤ rate < n + 1)");
        Ids(await DashboardAsync(admin, day, "&rate[]=4&rate[]=5")).Should().BeEquivalentTo([five, halfFour, four]);
        Ids(await DashboardAsync(admin, day, "&rate[]=abc&rate[]=1&rate[]=4.5&rate[]=0")).Should().Equal(one);
        var none = await DashboardAsync(admin, day, "&rate=9");
        (Ids(none).Count, none["meta"]!["total"]!.GetValue<long>()).Should().Be((0, 0L), "nothing valid was sent");
        Ids(await DashboardAsync(admin, day, "&rate[]=abc")).Should().BeEmpty();
        (await DashboardAsync(admin, day, "&rate[]=4&rate[]=5"))["meta"]!["total"]!.GetValue<long>().Should().Be(3);
    }

    [Fact]
    public async Task B4_the_summary_is_the_windows_whatever_the_star_and_the_page()
    {
        var (_, admin, day, _, _, _, _) = await WindowAsync();
        const string expected = "{\"total\":4,\"average\":3.63,\"counts\":{\"1\":1,\"2\":0,\"3\":0,\"4\":2,\"5\":1}}";

        var all = await DashboardAsync(admin, day, "");
        Keys(all).Should().Equal("data", "links", "meta", "status", "message", "summary");
        all["summary"]!.ToJsonString().Should().Be(expected, "(5 + 4.5 + 4 + 1) / 4 = 3.625 rounds away from zero");
        (await DashboardAsync(admin, day, "&rate=5"))["summary"]!.ToJsonString().Should().Be(expected);
        (await DashboardAsync(admin, day, "&rate=9&page=2"))["summary"]!.ToJsonString().Should().Be(expected);

        var empty = await DashboardAsync(admin, "2999-01-01", "");
        empty["summary"]!["total"]!.GetValue<long>().Should().Be(0);
        empty["summary"]!["average"]!.GetValue<double>().Should().Be(0);
        empty["summary"]!["counts"]!.ToJsonString().Should().Be("{\"1\":0,\"2\":0,\"3\":0,\"4\":0,\"5\":0}");
    }

    [Fact]
    public async Task B5_a_new_rating_notifies_the_store_once_and_a_replacement_does_not()
    {
        var s = await ShopAsync();
        var pushes = new CapturedPushes();
        await using var host = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<IPushNotifier>(pushes)));

        var (status, body) = await PostAsync(host, Rate(s.Order, s.V1, 4), s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var rating = body["data"]!["id"]!.GetValue<long>();

        var push = pushes.Sent.Should().ContainSingle().Subject;
        (push.Title, push.Body, push.UserIds.Single()).Should().Be(("New rating", "A customer rated Rated a 4 out of 5.", (ulong)s.S1), "the store's locale is en; a whole rate prints without decimals");
        push.Data.Should().BeEquivalentTo(new Dictionary<string, string> { ["notify_type"] = "new_rate", ["notify_id"] = rating.ToString(CultureInfo.InvariantCulture) });
        var notice = await NoticesAsync(s.S1);
        notice.Should().ContainSingle();
        var data = JsonNode.Parse(notice[0])!;
        Keys(data).Should().Equal("sender_data", "title", "body", "notify_type", "notify_status", "notify_id");
        Keys(data["sender_data"]).Should().Equal("id", "full_name", "avatar");
        (data["sender_data"]!["id"]!.GetValue<long>(), data["sender_data"]!["full_name"]!.GetValue<string>()).Should().Be((s.Buyer, s.BuyerName));
        data["sender_data"]!["avatar"]!.GetValue<string>().Should().EndWith("avatar.jpg");
        data["title"]!.ToJsonString().Should().Be(new JsonObject { ["ar"] = "تقييم جديد", ["en"] = "New rating" }.ToJsonString());
        data["body"]!.ToJsonString().Should().Be(new JsonObject { ["ar"] = "قيّم عميل مقيّم a بـ 4 من 5", ["en"] = "A customer rated Rated a 4 out of 5." }.ToJsonString());
        (data["notify_type"]!.GetValue<string>(), data["notify_status"], data["notify_id"]!.GetValue<long>()).Should().Be(("new_rate", (JsonNode?)null, rating));

        // Decision 4: replacing the rating of the same line does not notify again.
        (status, body) = await PostAsync(host, Rate(s.Order, s.V1, 2), s.Token);
        (status, body["data"]!["id"]!.GetValue<long>()).Should().Be((HttpStatusCode.OK, rating));
        pushes.Sent.Should().ContainSingle();
        (await NoticesAsync(s.S1)).Should().ContainSingle();

        // Another line is a new rating; a half star prints its decimal.
        (status, _) = await PostAsync(host, Rate(s.Order, s.V2, 4.5), s.Token);
        status.Should().Be(HttpStatusCode.OK);
        pushes.Sent.Should().HaveCount(2);
        pushes.Sent.Last().Body.Should().Be("A customer rated Rated b 4.5 out of 5.");
        (await NoticesAsync(s.S1)).Should().HaveCount(2);
    }

    [Fact]
    public async Task B5_the_push_is_in_the_stores_locale()
    {
        var s = await ShopAsync();
        await api.SqlAsync($"UPDATE users SET locale = 'ar' WHERE id = {s.S1}");
        var pushes = new CapturedPushes();
        await using var host = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<IPushNotifier>(pushes)));

        var (status, body) = await PostAsync(host, Rate(s.Order, s.V2, 3), s.Token);

        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var push = pushes.Sent.Should().ContainSingle().Subject;
        (push.Title, push.Body).Should().Be(("تقييم جديد", "قيّم عميل مقيّم b بـ 3 من 5"), "the client wrote in English; the store reads Arabic");

        // A product without an Arabic name prints an empty name in Arabic only; a deleted product an empty name in both.
        long productA;
        await using (var db = api.CreateContext())
        {
            productA = await db.ProviderListings.Where(l => l.Variants.Any(v => v.Id == s.V1)).Select(l => l.ProductId).SingleAsync(Ct);
        }

        await api.SqlAsync($"DELETE FROM product_translations WHERE product_id = {productA} AND locale = 'ar'");
        (status, _) = await PostAsync(host, Rate(s.Order, s.V1, 5), s.Token);
        status.Should().Be(HttpStatusCode.OK);
        pushes.Sent.Last().Body.Should().Be("قيّم عميل  بـ 5 من 5");
        JsonNode.Parse((await NoticesAsync(s.S1))[^1])!["body"]!["en"]!.GetValue<string>().Should().Be("A customer rated Rated a 5 out of 5.");

        await api.SqlAsync($"UPDATE products SET deleted_at = NOW() WHERE id = {productA}");
        (status, _) = await PostAsync(host, Rate(s.Second, s.V1, 2), s.Token);
        status.Should().Be(HttpStatusCode.OK);
        JsonNode.Parse((await NoticesAsync(s.S1))[^1])!["body"]!["en"]!.GetValue<string>().Should().Be("A customer rated  2 out of 5.");
    }

    private async Task<List<string>> NoticesAsync(long store)
    {
        await using var db = api.CreateContext();
        return await db.Notifications.Where(n => n.UserId == store && n.Type == NewRate).OrderBy(n => n.Id).Select(n => n.Data).ToListAsync(Ct);
    }

    private static async Task<(HttpStatusCode Status, JsonNode Body)> PostAsync(WebApplicationFactory<ApiAssemblyMarker> host, JsonNode json, string token)
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, R);
        request.Headers.Host = "ewan.test";
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.ParseAdd("en");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, Ct);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!);
    }

    private sealed class CapturedPushes : IPushNotifier
    {
        public ConcurrentQueue<(string? Title, string? Body, IReadOnlyCollection<ulong> UserIds, IReadOnlyDictionary<string, string>? Data)> Sent { get; } = new();

        public Task<int?> PushAsync(string? title, string? body, IReadOnlyCollection<ulong> userIds, IReadOnlyDictionary<string, string>? data, CancellationToken cancellationToken)
        {
            Sent.Enqueue((title, body, userIds, data));
            return Task.FromResult<int?>(userIds.Count);
        }
    }
}
