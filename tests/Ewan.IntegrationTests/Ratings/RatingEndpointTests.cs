using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Ratings;

/// <summary>S-048: client ratings (own order lines only, one per line), the variant's average, the provider's and the dashboard's ratings.</summary>
[Trait("Category", "S048")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class RatingEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string R = "/api/client/rates";
    private const string DR = "/api/dashboard/rates";
    private static int _sequence = 990;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Seller S1 (token Seller) sells V1 (product A, with an image) and V2 (product B, no image); Other is another store; Buyer and
    /// Rival are clients with an order each (Order: V1 + V2, Second: V1 only, RivalOrder: V1).
    /// </summary>
    private sealed record Shop(long Buyer, string Token, long Rival, string RivalToken, long S1, string Seller, string Other, long V1, long V2, long ProductB,
        long Order, long Second, long RivalOrder, long Title);

    private async Task<(long Id, string Token)> AccountAsync(string phone, bool store)
    {
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Rate " + phone,
                Email = "ra" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Rate " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "ra-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var id = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
        await read.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(Ct);
        return (id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    private async Task<Shop> ShopAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        string Phone(int k) => "517" + (n * 10 + k).ToString("D6", CultureInfo.InvariantCulture);
        var (s1, seller) = await AccountAsync(Phone(1), true);
        var (_, other) = await AccountAsync(Phone(2), true);
        var (buyer, token) = await AccountAsync(Phone(3), false);
        var (rival, rivalToken) = await AccountAsync(Phone(4), false);
        await using var db = api.CreateContext();
        Product Make(string name)
        {
            var product = new Product { Code = "RA" + n + name, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Rated " + name, Slug = "ra-rated-" + name + n });
            product.Variants.Add(new ProductVariant { Quantity = 9, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var (pa, pb) = (Make("a"), Make("b"));
        db.Products.AddRange(pa, pb);
        await db.SaveChangesAsync(Ct);
        db.ProductImages.Add(new ProductImage { ProductId = pa.Id, Option = "product", File = "a.png" });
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

        // The title has no Arabic text: an Arabic request prints a null title.
        var title = new RateTitle();
        title.Translations.Add(new RateTitleTranslation { Locale = "en", Name = "Fit " + n });
        db.RateTitles.Add(title);
        await db.SaveChangesAsync(Ct);
        Order Place(long user, params long[] variants)
        {
            var checkout = new Checkout { UserId = user, Code = "RA" + n + "-" + user + "-" + variants.Length };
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
        return new Shop(buyer, token, rival, rivalToken, s1, seller, other, v1.Id, v2.Id, pb.Id, first.Id, second.Id, theirs.Id, title.Id);
    }

    private static JsonObject Rate(long order, long variant, object rate, Action<JsonObject>? more = null)
    {
        var body = new JsonObject { ["order_id"] = order, ["provider_product_detail_id"] = variant, ["rate"] = JsonValue.Create(rate) };
        more?.Invoke(body);
        return body;
    }

    private async Task<decimal> AverageAsync(long variant)
    {
        await using var db = api.CreateContext();
        return await db.ProviderListingVariants.Where(v => v.Id == variant).Select(v => v.RateAvg).SingleAsync(Ct);
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    [Fact]
    [Trait("Category", "Q06")]
    public async Task A_client_rates_only_lines_of_its_own_orders_and_a_repeat_replaces_the_rating()
    {
        var s = await ShopAsync();

        // Decision 1: someone else's order, and a variant that is not a line of the order, are refused.
        var (status, body) = await api.PostAsync(R, Rate(s.RivalOrder, s.V1, 4), s.Token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity, body.ToJsonString());
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("order_id");
        (status, body) = await api.PostAsync(R, Rate(s.Second, s.V2, 4), s.Token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity, body.ToJsonString());
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("provider_product_detail_id");

        // A half star is kept (the average sees it) and printed truncated; emoji is a string; the title follows the locale.
        (status, body) = await api.PostAsync(R, Rate(s.Order, s.V1, 4.5, b =>
        {
            b["emoji"] = 3;
            b["review"] = "Soft and warm";
            b["rate_title_id"] = s.Title;
        }), s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var first = body["data"]!["id"]!.GetValue<long>();
        body["data"]!["rate"]!.GetValue<long>().Should().Be(4);
        body["data"]!["emoji"]!.GetValue<string>().Should().Be("3");
        body["data"]!["rate_title"]!["title"]!.GetValue<string>().Should().StartWith("Fit ");
        body["data"]!["user"]!["id"]!.GetValue<long>().Should().Be(s.Buyer);
        body["data"]!["images"]!.AsArray().Should().BeEmpty();
        (await AverageAsync(s.V1)).Should().Be(4.5m);

        // Decision 2: rating the same line again replaces it (and its images); the average follows.
        (status, body) = await api.PostFormAsync(R,
            [("order_id", s.Order.ToString(CultureInfo.InvariantCulture)), ("provider_product_detail_id", s.V1.ToString(CultureInfo.InvariantCulture)), ("rate", "2")],
            "images[0]", s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["id"]!.GetValue<long>().Should().Be(first);
        body["data"]!["emoji"].Should().BeNull();
        body["data"]!["rate_title"].Should().BeNull();
        body["data"]!["images"]![0]!["url"]!.GetValue<string>().Should().Contain("images/provider_product_rates/", "Q-06 (QC F118): a list, not an object keyed from 1");
        (status, body) = await api.PostFormAsync(R,
            [("order_id", s.Order.ToString(CultureInfo.InvariantCulture)), ("provider_product_detail_id", s.V1.ToString(CultureInfo.InvariantCulture)), ("rate", "3")],
            "images[0]", s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["images"]!.AsArray().Should().ContainSingle();
        await using (var db = api.CreateContext())
        {
            (await db.Ratings.CountAsync(r => r.OrderId == s.Order && r.ProviderListingVariantId == s.V1, Ct)).Should().Be(1);
            (await db.RatingImages.CountAsync(i => i.RatingId == first, Ct)).Should().Be(1);
        }

        (await AverageAsync(s.V1)).Should().Be(3m);

        // The same variant from another order of the user is a second rating.
        (status, body) = await api.PostAsync(R, Rate(s.Second, s.V1, 4), s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        (await AverageAsync(s.V1)).Should().Be(3.5m);

        // Show: own only.
        (status, body) = await api.SendAsync(HttpMethod.Get, R + "/show/" + first, token: s.Token, locale: "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["rate"]!.GetValue<long>().Should().Be(3);
        (status, _) = await api.SendAsync(HttpMethod.Get, R + "/show/" + first, token: s.RivalToken);
        status.Should().Be(HttpStatusCode.NotFound);
        (status, _) = await api.SendAsync(HttpMethod.Get, R + "/show/abc", token: s.Token);
        status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_variant_list_prints_star_shares_and_the_own_lists_follow_the_user_and_the_store()
    {
        var s = await ShopAsync();
        (await api.PostAsync(R, Rate(s.Order, s.V1, 5, b => b["rate_title_id"] = s.Title), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync(R, Rate(s.Second, s.V1, 2), s.Token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync(R, Rate(s.RivalOrder, s.V1, 2), s.RivalToken)).Status.Should().Be(HttpStatusCode.OK);
        (await api.PostAsync(R, Rate(s.Order, s.V2, 1), s.Token)).Status.Should().Be(HttpStatusCode.OK);

        // Thirds are floats, an exact share is an integer, a missing star is 0.
        var (status, body) = await api.SendAsync(HttpMethod.Get, R + "/" + s.V1, token: s.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!.AsArray().Should().HaveCount(3);
        body["num_of_reviews"]!.GetValue<long>().Should().Be(3);
        body["avg_rate"]!.GetValue<double>().Should().Be(3);
        body["five_stars"]!.GetValue<double>().Should().BeApproximately(33.333, 0.001);
        body["two_stars"]!.GetValue<double>().Should().BeApproximately(66.667, 0.001);
        body["four_stars"]!.GetValue<long>().Should().Be(0);
        (status, body) = await api.SendAsync(HttpMethod.Get, R + "/" + s.V2, token: s.Token);
        status.Should().Be(HttpStatusCode.OK);
        body["one_star"]!.GetValue<long>().Should().Be(100);
        (status, body) = await api.SendAsync(HttpMethod.Get, R + "/abc", token: s.Token);
        status.Should().Be(HttpStatusCode.OK);
        body["num_of_reviews"]!.GetValue<long>().Should().Be(0);
        body["avg_rate"]!.GetValue<long>().Should().Be(0);
        body["five_stars"]!.GetValue<long>().Should().Be(0);

        // My rates: the variant, its product's name and first image (none for B); the Arabic title is missing (null).
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/my_rates", token: s.Token, locale: "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var mine = body["data"]!.AsArray();
        mine.Should().HaveCount(3);
        var withTitle = mine.Single(r => r!["rate"]!.GetValue<long>() == 5)!;
        withTitle["rate_title"]!["title"].Should().BeNull();
        withTitle["provider_product"]!["id"]!.GetValue<long>().Should().Be(s.V1);
        withTitle["provider_product"]!["media"]!["image"]!.GetValue<string>().Should().EndWith("a.png");
        var onB = mine.Single(r => r!["rate"]!.GetValue<long>() == 1)!;
        onB["provider_product"]!["media"].Should().BeNull();
        onB["provider_product"]!["name"]!.GetValue<string>().Should().Be("");

        // A variant image is under the variant's folder.
        await using (var db = api.CreateContext())
        {
            var variant = await db.ProductVariants.Where(v => v.ProductId == s.ProductB).Select(v => v.Id).SingleAsync(Ct);
            db.ProductImages.Add(new ProductImage { ProductId = s.ProductB, ProductVariantId = variant, Option = "product_detail", File = "b.png" });
            await db.SaveChangesAsync(Ct);
            (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/my_rates", token: s.Token);
            status.Should().Be(HttpStatusCode.OK);
            body["data"]!.AsArray().Single(r => r!["rate"]!.GetValue<long>() == 1)!["provider_product"]!["media"]!["image"]!.GetValue<string>()
                .Should().EndWith($"images/products/{s.ProductB}/{variant}/b.png");
        }

        // The store sees every rating of its orders; another store none.
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/my_rates", token: s.Seller);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!.AsArray().Should().HaveCount(4);
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/my_rates", token: s.Other);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!.AsArray().Should().BeEmpty();

        // A deleted product prints a null name and media; a deleted rater a null user.
        await api.SqlAsync($"UPDATE products SET deleted_at = NOW() WHERE id = {s.ProductB}");
        await api.SqlAsync($"UPDATE users SET deleted_at = NOW() WHERE id = {s.Rival}");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/my_rates", token: s.Token);
        status.Should().Be(HttpStatusCode.OK);
        onB = body["data"]!.AsArray().Single(r => r!["rate"]!.GetValue<long>() == 1)!;
        onB["provider_product"]!["name"].Should().BeNull();
        onB["provider_product"]!["media"].Should().BeNull();
        (status, body) = await api.SendAsync(HttpMethod.Get, R + "/" + s.V1, token: s.Token);
        status.Should().Be(HttpStatusCode.OK);
        body["data"]!.AsArray().Count(r => r!["user"] is null).Should().Be(1);
    }

    [Fact]
    public async Task The_dashboard_lists_shows_and_deletes_ratings_and_the_average_follows()
    {
        var s = await ShopAsync();
        var admin = await AdminAsync();
        var (_, created) = await api.PostAsync(R, Rate(s.Order, s.V1, 5, b =>
        {
            b["emoji"] = 2;
            b["rate_title_id"] = s.Title;
        }), s.Token);
        var first = created["data"]!["id"]!.GetValue<long>();
        var (_, other) = await api.PostAsync(R, Rate(s.Second, s.V1, 3), s.Token);
        var second = other["data"]!["id"]!.GetValue<long>();

        // Show: the store, the rater, the order (SimpleOrderResource) and the listing (provider SimpleProductResource).
        var (status, body) = await api.SendAsync(HttpMethod.Get, DR + "/" + first, token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var data = body["data"]!;
        data["provider"]!["id"]!.GetValue<long>().Should().Be(s.S1);
        data["user"]!["id"]!.GetValue<long>().Should().Be(s.Buyer);
        data["order"]!["id"]!.GetValue<long>().Should().Be(s.Order);
        data["order"]!["media"]!.AsArray().Should().HaveCount(1);
        data["provider_product"]!["product_details"]!.AsArray().Should().HaveCount(1);
        data["emoji"]!.GetValue<string>().Should().Be("2");
        data["rate"]!.GetValue<long>().Should().Be(5);
        data.AsObject().ContainsKey("created_at").Should().BeFalse();
        (await api.SendAsync(HttpMethod.Get, DR + "/abc", token: admin)).Status.Should().Be(HttpStatusCode.NotFound);

        // A deleted store and rater print null.
        await api.SqlAsync($"UPDATE users SET deleted_at = NOW() WHERE id IN ({s.S1}, {s.Buyer})");
        (status, body) = await api.SendAsync(HttpMethod.Get, DR + "/" + second, token: admin, locale: "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["provider"].Should().BeNull();
        body["data"]!["user"].Should().BeNull();
        await api.SqlAsync($"UPDATE users SET deleted_at = NULL WHERE id IN ({s.S1}, {s.Buyer})");

        // List: today's window (Riyadh) has both, newest first; a future one, or an unreadable to_date, has none.
        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh")).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (status, body) = await api.SendAsync(HttpMethod.Get, DR + "?from_date=" + today, token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var ids = body["data"]!.AsArray().Select(r => r!["id"]!.GetValue<long>()).ToList();
        ids.Should().Contain([first, second]);
        ids.IndexOf(second).Should().BeLessThan(ids.IndexOf(first));
        body["meta"]!["per_page"]!.GetValue<long>().Should().Be(15);
        (status, body) = await api.SendAsync(HttpMethod.Get, DR + "?from_date=2999-01-01", token: admin);
        status.Should().Be(HttpStatusCode.OK);
        body["meta"]!["total"]!.GetValue<long>().Should().Be(0);
        (status, body) = await api.SendAsync(HttpMethod.Get, DR + "?from_date=" + today + "&to_date=never", token: admin);
        status.Should().Be(HttpStatusCode.OK);
        body["meta"]!["total"]!.GetValue<long>().Should().Be(0);
        (status, body) = await api.SendAsync(HttpMethod.Get, DR, token: admin);
        status.Should().Be(HttpStatusCode.OK);
        body["meta"]!["total"]!.GetValue<long>().Should().BeGreaterThanOrEqualTo(2);

        // Delete: the average is recomputed (decision 4), to 0 once none is left.
        (await AverageAsync(s.V1)).Should().Be(4m);
        (status, body) = await api.SendAsync(HttpMethod.Delete, DR + "/" + first, token: admin);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["messages"]!.GetValue<string>().Should().Be("deleted successfully");
        (await AverageAsync(s.V1)).Should().Be(3m);
        (status, _) = await api.SendAsync(HttpMethod.Delete, DR + "/" + first, token: admin);
        status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, DR + "/" + second, token: admin)).Status.Should().Be(HttpStatusCode.OK);
        (await AverageAsync(s.V1)).Should().Be(0m);

        // Staff only.
        (status, _) = await api.SendAsync(HttpMethod.Get, DR, token: s.Token);
        status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }
}
