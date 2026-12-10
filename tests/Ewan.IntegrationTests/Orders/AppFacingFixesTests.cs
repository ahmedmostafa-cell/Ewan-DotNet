using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.API;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.IntegrationTests.Orders;

/// <summary>
/// Q-06: the app-facing fixes with no older test to carry them — order list pages (QC F108, F227), the store's name and the
/// notification keys in pushes (F119, E-45a), and a refused store's products off sale (Q02-N2).
/// </summary>
[Trait("Category", "Q06")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class AppFacingFixesTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 600;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Store S (token Seller, name StoreName) sells V1 (listing L1) and V2 at 10; Buyer (Token) has address Home.</summary>
    private sealed record Shop(long Buyer, string Token, long Store, string Seller, string StoreName, long L1, long V1, long V2, long Home);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store)
    {
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Q06 " + phone,
                Email = "q06" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Shop " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            });
            await db.SaveChangesAsync(Ct);
            var id = await db.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
            db.Wallets.Add(new Wallet { UserId = id, Balance = 100 });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "q06-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var user = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
        await read.Devices.Where(d => d.UserId == user).ExecuteDeleteAsync(Ct);
        return (user, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "514" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (store, seller) = await AccountAsync(Phone(1), true);
        var (buyer, token) = await AccountAsync(Phone(2), false);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "Q6" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Offsale" + n + name, Slug = "q06-" + name + n });
            product.Variants.Add(new ProductVariant { Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb) = (Make("a"), Make("b"));
        db.Products.AddRange(pa, pb);
        await db.SaveChangesAsync(Ct);
        ProviderListing List(Product p)
        {
            var listing = new ProviderListing
            {
                ProviderUserId = store,
                ProductId = p.Id,
                Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = 50, Price = 10 } },
            };
            db.ProviderListings.Add(listing);
            return listing;
        }

        var (la, lb) = (List(pa), List(pb));
        var home = new Address { UserId = buyer, IsDefault = true, Lat = 24.8m, Lng = 46.7m, FullName = "Buyer", Name = "Home", PhoneCode = "966", Phone = Phone(2) };
        db.Addresses.Add(home);
        await db.SaveChangesAsync(Ct);
        return new Shop(buyer, token, store, seller, "Shop " + Phone(1), la.Id, la.Variants[0].Id, lb.Variants[0].Id, home.Id);
    }

    private async Task<long> PlaceAsync(Shop s, long variant)
    {
        (await api.PostAsync("/api/client/carts", new JsonObject { ["provider_product_detail_id"] = variant, ["quantity"] = 1 }, s.Token)).Status.Should().Be(HttpStatusCode.OK);
        var (status, body) = await api.PostAsync("/api/client/orders", new JsonObject { ["address_id"] = s.Home, ["pay_type"] = "cash" }, s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["id"]!.GetValue<long>();
    }

    private async Task SetBannedAsync(long user, bool banned)
    {
        await using var db = api.CreateContext();
        await db.Users.Where(u => u.Id == user).ExecuteUpdateAsync(x => x.SetProperty(u => u.IsBanned, banned), Ct);
    }

    private static string[] Keys(JsonNode body) => body.AsObject().Select(p => p.Key).ToArray();

    [Fact]
    public async Task F108_F227_order_lists_print_page_links_and_totals()
    {
        var s = await ShopAsync();
        await using (var db = api.CreateContext())
        {
            for (var i = 0; i < 16; i++)
            {
                var checkout = new Checkout { UserId = s.Buyer, Code = $"Q6{s.Buyer}-{i}" };
                checkout.Orders.Add(new Order { UserId = s.Buyer, ProviderUserId = s.Store, Status = "pending", ReceiptCode = checkout.Code, AddressId = s.Home });
                db.Checkouts.Add(checkout);
            }

            db.Notifications.Add(new Notification { Uuid = Guid.NewGuid(), UserId = s.Buyer, Type = "order", Data = "{}" });
            await db.SaveChangesAsync(Ct);
        }

        var (status, first) = await api.SendAsync(HttpMethod.Get, "/api/client/orders", token: s.Token);
        status.Should().Be(HttpStatusCode.OK, first.ToJsonString());
        Keys(first).Should().Equal("data", "status", "message", "available_status", "links", "meta", "linkss");
        (first["data"]!.AsArray().Count, first["meta"]!["total"]!.GetValue<long>(), first["meta"]!["last_page"]!.GetValue<long>())
            .Should().Be((15, 16L, 2L), "Laravel printed 15 orders and no way to the 16th");
        first["links"]!["next"]!.GetValue<string>().Should().EndWith("/api/client/orders?page=2");
        JsonNode.DeepEquals(first["linkss"], first["links"]).Should().BeTrue("the app reads `linkss` (sic)");
        var (_, second) = await api.SendAsync(HttpMethod.Get, "/api/client/orders?page=2", token: s.Token);
        (second["data"]!.AsArray().Count, second["links"]!["next"]).Should().Be((1, (JsonNode?)null));

        var (_, store) = await api.SendAsync(HttpMethod.Get, "/api/provider/orders", token: s.Seller);
        Keys(store).Should().Equal("data", "status", "message", "available_status", "links", "meta");
        (store["meta"]!["total"]!.GetValue<long>(), store["meta"]!["per_page"]!.GetValue<long>()).Should().Be((16L, 15L));

        var (_, notifications) = await api.SendAsync(HttpMethod.Get, "/api/client/notifications", token: s.Token);
        Keys(notifications).Should().Equal("data", "links", "meta", "status", "message", "linkss");
        JsonNode.DeepEquals(notifications["linkss"], notifications["links"]).Should().BeTrue();
    }

    [Fact]
    public async Task F119_E45a_an_order_push_names_the_store_and_carries_the_notification_keys()
    {
        var s = await ShopAsync();
        var order = await PlaceAsync(s, s.V1);
        var pushes = new CapturedPushes();
        await using var host = api.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<IPushNotifier>(pushes)));

        var (status, body) = await SendAsync(host, HttpMethod.Post, "/api/provider/change_status/" + order, new JsonObject { ["status"] = "preparing" }, s.Seller);

        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var push = pushes.Sent.Should().ContainSingle().Subject;
        var text = LaravelTranslator.Default.Get("dashboard.provider.order.notifications.body.preparing", "en",
            new Dictionary<string, string> { ["order_id"] = order.ToString(CultureInfo.InvariantCulture), ["provider_name"] = s.StoreName });
        (push.Body, push.UserIds.Single()).Should().Be((text, (ulong)s.Buyer), "Laravel's text left the store's name empty");
        push.Data.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["notify_type"] = "provider",
            ["notify_status"] = "preparing",
            ["notify_id"] = order.ToString(CultureInfo.InvariantCulture),
        });
        await using var db = api.CreateContext();
        var stored = await db.Notifications.Where(n => n.UserId == s.Buyer).OrderByDescending(n => n.Id).Select(n => n.Data).FirstAsync(Ct);
        JsonNode.Parse(stored)!["body"]!["en"]!.GetValue<string>().Should().Be(text);
    }

    [Fact]
    public async Task Q02_N2_a_refused_stores_products_are_off_sale_until_it_is_back_in_good_standing()
    {
        var s = await ShopAsync();
        var order = await PlaceAsync(s, s.V2);
        (await api.PostAsync("/api/client/carts", new JsonObject { ["provider_product_detail_id"] = s.V1, ["quantity"] = 1 }, s.Token)).Status.Should().Be(HttpStatusCode.OK);
        long line;
        await using (var db = api.CreateContext())
        {
            line = await db.CartItems.Where(i => i.ProviderListingVariantId == s.V1 && db.Carts.Any(c => c.Id == i.CartId && c.UserId == s.Buyer)).Select(i => i.Id).SingleAsync(Ct);
            db.Favourites.Add(new Favourite { UserId = s.Buyer, ProviderListingVariantId = s.V1 });
            await db.SaveChangesAsync(Ct);
        }

        var (_, emptyCart) = await api.SendAsync(HttpMethod.Get, "/api/client/carts", token: (await AccountAsync("514" + Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture), false)).Token);
        await SetBannedAsync(s.Store, true);
        try
        {
            (await api.SendAsync(HttpMethod.Get, $"/api/client/products/{s.L1}")).Status.Should().Be(HttpStatusCode.NotFound);
            var (_, found) = await api.SendAsync(HttpMethod.Get, "/api/client/products/search?type=product&name=Offsale", token: s.Token);
            found["data"]!.AsArray().Select(p => p!["id"]!.GetValue<long>()).Should().NotContain(s.L1);
            var (_, favourites) = await api.SendAsync(HttpMethod.Get, "/api/client/favourites", token: s.Token);
            favourites["data"]!.AsArray().Should().BeEmpty();

            var (cartStatus, cart) = await api.SendAsync(HttpMethod.Get, "/api/client/carts", token: s.Token);
            (cartStatus, cart.ToJsonString()).Should().Be((HttpStatusCode.OK, emptyCart.ToJsonString()), "the line is not shown");
            var (added, refused) = await api.PostAsync("/api/client/carts", new JsonObject { ["provider_product_detail_id"] = s.V2, ["quantity"] = 1 }, s.Token);
            (added, refused["errors"]!.AsObject().ContainsKey("provider_product_detail_id")).Should().Be((HttpStatusCode.UnprocessableEntity, true));
            (await api.SendAsync(HttpMethod.Put, "/api/client/carts/update_count", new JsonObject { ["cart_product_id"] = line, ["count"] = 1 }, s.Token)).Status
                .Should().Be(HttpStatusCode.NotFound);
            var (reordered, failed) = await api.PostAsync("/api/client/carts/reorder/" + order, token: s.Token);
            (reordered, failed["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.InternalServerError, "fail"));
            var (_, checkout) = await api.PostAsync("/api/client/orders", new JsonObject { ["address_id"] = s.Home, ["pay_type"] = "cash" }, s.Token);
            checkout["message"]!.GetValue<string>().Should().Be(LaravelTranslator.Default.Get("api.carts.cart_is_empty", "en"));
        }
        finally
        {
            await SetBannedAsync(s.Store, false);
        }

        // Back in good standing: everything is on sale again and the kept line shows.
        (await api.SendAsync(HttpMethod.Get, $"/api/client/products/{s.L1}")).Status.Should().Be(HttpStatusCode.OK);
        var (_, back) = await api.SendAsync(HttpMethod.Get, "/api/client/carts", token: s.Token);
        back.ToJsonString().Should().Contain($"\"id\":{line}");
        (await api.SendAsync(HttpMethod.Get, "/api/client/favourites", token: s.Token)).Body["data"]!.AsArray().Should().ContainSingle();
    }

    private static async Task<(HttpStatusCode Status, JsonNode Body)> SendAsync(WebApplicationFactory<ApiAssemblyMarker> host, HttpMethod method, string path, JsonNode json, string token)
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(method, path);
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
