using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Features.Home;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Home;

/// <summary>S-053: dashboard statistics, the provider's home, the provider's reject reasons.</summary>
[Trait("Category", "S053")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class HomeEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";

    private static readonly string[] Keys =
    [
        "clients", "active_clients", "providers", "active_providers", "products", "new_orders", "accepted_orders", "exit_from_the_store_orders",
        "in_the_way_orders",
        "delivered_orders", "finished_orders", "client_cancel_orders", "provider_cancel_orders", "provider_reject_orders", "returned_orders",
        "daily", "weekly", "monthly", "yearly",
    ];

    private static int _sequence;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => "509" + Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture);

    private async Task<string> AdminTokenAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    private static User NewUser(string type, string phone, bool active = true) => new()
    {
        AccountType = type,
        FullName = "Home " + phone,
        Email = "home" + phone + "@ewan.test",
        PhoneCode = "966",
        Phone = phone,
        Password = LaravelPasswordHasher.Hash(Password),
        IsActive = active,
        PhoneVerifiedAt = DateTime.UtcNow,
        Locale = "en",
    };

    private async Task<string> LoginAsync(string type, string phone)
    {
        var (_, body) = await api.PostAsync($"/api/{type}/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "home-" + phone,
            ["type"] = "android",
        });
        return (body["data"]?["token"] ?? body["token"])!.GetValue<string>();
    }

    private static Product NewProduct(long? owner, bool active = true) => new()
    {
        Code = "H" + Next(),
        OwnerProviderUserId = owner,
        VerificationStatus = "verified",
        IsActive = active,
        Translations = { new ProductTranslation { Locale = "en", Name = "Home product", Desc = "d", Slug = "home-" + Next() } },
        Variants = { new ProductVariant { Quantity = 5 } },
    };

    private async Task<Dictionary<string, JsonNode?>> StatisticsAsync(string token)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/statistics", token: token);
        status.Should().Be(HttpStatusCode.OK);
        body["status"]!.GetValue<string>().Should().Be("success");
        body["message"]!.GetValue<string>().Should().BeEmpty();
        var rows = body["data"]!.AsArray();
        rows.Select(r => r!["title"]!.GetValue<string>()).Should().Equal(
            "Clients", "Active Clients", "Providers", "Active Providers", "Products", "New Orders", "Accepted Orders", "Orders That Left the Store",
            "Orders In The Way To Clients",
            "Delivered Orders", "Finished Orders", "Orders Canceled By Clients", "Orders Canceled By Providers", "Rejected Orders", "Returned Orders",
            "Daily Earnings", "Weekly Earnings", "Monthly Earnings", "Yearly Earnings");
        rows.Should().AllSatisfy(r =>
        {
            r!["id"]!.GetValue<long>().Should().BeInRange(0, 999);
            r["is_active"]!.GetValue<long>().Should().Be(1);
        });
        rows[0]!["route"]!.GetValue<string>().Should().Be("/users/show-all");
        rows[7]!["route"]!.GetValue<string>().Should().Be("/orders/show-all?status=exit_from_the_store");
        rows[14]!["route"]!.GetValue<string>().Should().Be("/orders/show-all?status=returned_orders");
        rows[15]!["route"].Should().BeNull();
        return Keys.Zip(rows).ToDictionary(p => p.First, p => p.Second!["count"]);
    }

    private static long Count(Dictionary<string, JsonNode?> rows, string key) => rows[key]!.GetValue<long>();

    private static decimal Money(Dictionary<string, JsonNode?> rows, string key) => rows[key]?.GetValue<decimal>() ?? 0m;

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Statistics_count_users_products_orders_and_finished_earnings_like_laravel()
    {
        var token = await AdminTokenAsync();
        var before = await StatisticsAsync(token);
        var now = DateTime.UtcNow;
        var riyadh = LaravelPeriods.Riyadh(now);
        var week = LaravelPeriods.PreviousWeek(riyadh);
        var month = LaravelPeriods.PreviousMonth(riyadh);
        await using (var db = api.CreateContext())
        {
            var buyer = NewUser(AccountTypes.Client, Next());
            var gone = NewUser(AccountTypes.Client, Next(), active: false);
            gone.DeletedAt = now; // Laravel's User has no soft deletes: still counted.
            var seller = NewUser(AccountTypes.Provider, Next(), active: false);
            db.Users.AddRange(buyer, gone, seller, NewUser(AccountTypes.Staff, Next()));
            await db.SaveChangesAsync(Ct);

            var live = NewProduct(seller.Id);
            var deleted = NewProduct(seller.Id);
            deleted.DeletedAt = now;
            db.Products.AddRange(live, NewProduct(seller.Id, active: false), deleted);
            await db.SaveChangesAsync(Ct);
            var revision = NewProduct(seller.Id);
            revision.RevisionOfProductId = live.Id;
            db.Products.Add(revision);

            var n = 0;
            Order Place(string status, DateTime created, decimal appPrice = 0)
            {
                var checkout = new Checkout { UserId = buyer.Id, Code = "ST" + Next() + "-" + n++ };
                var order = new Order { UserId = buyer.Id, ProviderUserId = seller.Id, Status = status, AppPrice = appPrice, ReceiptCode = checkout.Code, CreatedAt = created };
                checkout.Orders.Add(order);
                db.Checkouts.Add(checkout);
                return order;
            }

            foreach (var status in new[] { "pending", "preparing", "exit_from_the_store", "in_the_way", "delivered", "client_cancel", "provider_cancel", "provider_reject" })
            {
                Place(status, now);
            }

            var returned = Place("delivered", now);
            Place("finished", now, 7m); // Q-06 (DEC-S053-2): today's earnings
            Place("finished", week.From.AddHours(1), 10.25m);
            Place("finished", month.From.AddHours(2), 20m);
            Place("finished", now.AddDays(-300), 40.5m);
            Place("finished", now.AddDays(-400), 1000m); // outside every period
            Place("delivered", week.From.AddHours(3), 500m); // not finished: no earnings
            await db.SaveChangesAsync(Ct);
            db.Returns.Add(new OrderReturn { OrderId = returned.Id, UserId = buyer.Id });
            await db.SaveChangesAsync(Ct);
        }

        var after = await StatisticsAsync(token);
        long Delta(string key) => Count(after, key) - Count(before, key);
        Delta("clients").Should().Be(2);
        Delta("active_clients").Should().Be(1);
        Delta("providers").Should().Be(1);
        Delta("active_providers").Should().Be(0);
        Delta("products").Should().Be(1);
        foreach (var key in new[] { "new_orders", "accepted_orders", "exit_from_the_store_orders", "in_the_way_orders", "client_cancel_orders", "provider_cancel_orders", "provider_reject_orders", "returned_orders" })
        {
            Delta(key).Should().Be(1, key);
        }

        Delta("delivered_orders").Should().Be(3);
        Delta("finished_orders").Should().Be(5);

        decimal Expected((DateTime From, DateTime To) period) =>
            new[] { (now, 7m), (week.From.AddHours(1), 10.25m), (month.From.AddHours(2), 20m) }.Where(o => o.Item1 >= period.From && o.Item1 < period.To).Sum(o => o.Item2);
        (Money(after, "weekly") - Money(before, "weekly")).Should().Be(Expected(week));
        (Money(after, "monthly") - Money(before, "monthly")).Should().Be(Expected(month));
        (Money(after, "yearly") - Money(before, "yearly")).Should().Be(77.75m);

        // Q-06 (DEC-S053-2): daily is today in Riyadh (Laravel's was "created at this very second", always empty).
        (Money(after, "daily") - Money(before, "daily")).Should().Be(Expected(LaravelPeriods.Today(riyadh)));
    }

    [Fact]
    public async Task Statistics_are_for_staff_only()
    {
        var phone = Next();
        await using (var db = api.CreateContext())
        {
            db.Users.Add(NewUser(AccountTypes.Client, phone));
            await db.SaveChangesAsync(Ct);
        }

        var (status, _) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/statistics", token: await LoginAsync("client", phone));
        status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }

    [Fact]
    public async Task The_provider_home_shows_the_store_one_image_per_product_the_listing_count_and_the_balance()
    {
        var (phone, bare) = (Next(), Next());
        long seller;
        var images = new List<long>();
        await using (var db = api.CreateContext())
        {
            var country = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var user = NewUser(AccountTypes.Provider, phone);
            user.CountryId = country.Id;
            user.Provider = new Provider
            {
                StoreName = "Home shop",
                Phone = phone,
                PhoneCode = "966",
                RegisterCompleteStep = 2,
                ImageFile = "shop.jpg",
                Lat = 24.7m,
                Lng = 46.6m,
                LocationDescription = "Olaya",
            };
            var other = NewUser(AccountTypes.Provider, bare);
            other.CountryId = country.Id;
            other.Provider = new Provider { Phone = bare, PhoneCode = "966", RegisterCompleteStep = 2 };
            db.Users.AddRange(user, other);
            await db.SaveChangesAsync(Ct);
            seller = user.Id;
            db.Wallets.Add(new Wallet { UserId = seller, Balance = 12.50m });

            var products = Enumerable.Range(0, 10).Select(_ => NewProduct(seller)).ToList();
            var deleted = NewProduct(seller);
            deleted.DeletedAt = DateTime.UtcNow;
            var foreign = NewProduct(other.Id);
            db.Products.AddRange([.. products, deleted, foreign]);
            await db.SaveChangesAsync(Ct);
            var revision = NewProduct(seller);
            revision.RevisionOfProductId = products[0].Id;
            db.Products.Add(revision);
            await db.SaveChangesAsync(Ct);

            // Each product's first image is the one shown; product 1 only has a variant image (stored under the variant).
            var start = DateTime.UtcNow.AddHours(-1);
            for (var i = 0; i < products.Count; i++)
            {
                var p = products[i];
                var first = i == 1
                    ? new ProductImage { ProductId = p.Id, ProductVariantId = p.Variants[0].Id, Option = "product_detail", File = "v.jpg", CreatedAt = start.AddMinutes(i) }
                    : new ProductImage { ProductId = p.Id, Option = "product", File = "p.jpg", CreatedAt = start.AddMinutes(i) };
                db.ProductImages.Add(first);
                await db.SaveChangesAsync(Ct);
                images.Add(first.Id);
                db.ProductImages.Add(new ProductImage { ProductId = p.Id, Option = "product", File = "later.jpg", CreatedAt = start.AddMinutes(30 + i) });
            }

            db.ProductImages.AddRange(
                new ProductImage { ProductId = deleted.Id, Option = "product", File = "x.jpg", CreatedAt = DateTime.UtcNow },
                new ProductImage { ProductId = foreign.Id, Option = "product", File = "x.jpg", CreatedAt = DateTime.UtcNow },
                new ProductImage { ProductId = revision.Id, Option = "product", File = "x.jpg", CreatedAt = DateTime.UtcNow });
            var listing = new ProviderListing { ProviderUserId = seller, ProductId = products[0].Id };
            listing.Variants.Add(new ProviderListingVariant { ProductVariantId = products[0].Variants[0].Id, Quantity = 1, Price = 5 });
            db.ProviderListings.Add(listing);
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/home", token: await LoginAsync("provider", phone), locale: "ar");
        status.Should().Be(HttpStatusCode.OK);
        body["status"]!.GetValue<string>().Should().Be("success");
        var data = body["data"]!.AsArray();
        data.Select(d => d!["type"]!.GetValue<string>()).Should().Equal("provider_data", "products", "balance", "finance_request");
        var store = data[0]!["data"]!;
        data[0]!["text"].Should().BeNull();
        store["store_name"]!.GetValue<string>().Should().Be("Home shop");
        store["image"]!.GetValue<string>().Should().EndWith("/images/providers/shop.jpg");
        store["lat"]!.GetValue<double>().Should().Be(24.7);
        store["location_instruction"].Should().BeNull();
        store["is_open"]!.GetValue<bool>().Should().BeTrue();
        store["is_pay_his_arrears"]!.GetValueKind().Should().BeOneOf(System.Text.Json.JsonValueKind.True, System.Text.Json.JsonValueKind.False);

        var shown = data[1]!["data"]!.AsArray();
        data[1]!["text"]!.GetValue<string>().Should().Be("المنتجات");
        shown.Select(i => i!["id"]!.GetValue<long>()).Should().Equal(Enumerable.Range(2, 8).Reverse().Select(i => images[i]));
        shown.Should().AllSatisfy(i => i!["image"]!.GetValue<string>().Should().EndWith("/p.jpg"));

        // One listed variant less the 8 images shown: Laravel prints the negative difference.
        data[1]!["count"]!.GetValue<long>().Should().Be(-7);
        data[2]!["wallet"]!.GetValue<double>().Should().Be(12.5);
        data[2]!["currency"]!.GetValue<string>().Should().Be("ر.س");
        data[3]!["data"].Should().BeNull();

        // A store with no image, listings or wallet; its one product image comes from its own product.
        var (_, plain) = await api.SendAsync(HttpMethod.Get, "/api/provider/home", token: await LoginAsync("provider", bare));
        var parts = plain["data"]!.AsArray();
        parts[0]!["data"]!["image"]!.GetValue<string>().Should().EndWith("/dashboardAssets/images/backgrounds/avatar.jpg");
        parts[0]!["data"]!["store_name"].Should().BeNull();
        parts[1]!["data"]!.AsArray().Should().ContainSingle().Which!["image"]!.GetValue<string>().Should().EndWith("/x.jpg");
        parts[1]!["count"]!.GetValue<long>().Should().Be(0);
        parts[2]!["wallet"]!.GetValue<double>().Should().Be(0);
    }

    [Fact]
    [Trait("Category", "Q05")]
    public async Task The_variant_image_is_stored_under_the_variant_and_a_client_token_is_refused()
    {
        var (phone, clientPhone) = (Next(), Next());
        long product, variant;
        await using (var db = api.CreateContext())
        {
            var country = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            var user = NewUser(AccountTypes.Provider, phone);
            user.CountryId = country.Id;
            user.Provider = new Provider { Phone = phone, PhoneCode = "966", RegisterCompleteStep = 2 };
            var client = NewUser(AccountTypes.Client, clientPhone);
            client.CountryId = country.Id;
            db.Users.AddRange(user, client);
            await db.SaveChangesAsync(Ct);
            var p = NewProduct(user.Id);
            db.Products.Add(p);
            await db.SaveChangesAsync(Ct);
            (product, variant) = (p.Id, p.Variants[0].Id);
            db.ProductImages.Add(new ProductImage { ProductId = product, ProductVariantId = variant, Option = "product_detail", File = "v.jpg" });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/home", token: await LoginAsync("provider", phone));
        body["data"]![1]!["data"]![0]!["image"]!.GetValue<string>().Should().EndWith($"/images/products/{product}/{variant}/v.jpg");

        // Q-05: a client's token is refused on provider routes (Laravel read the client's missing store: 500).
        var (status, error) = await api.SendAsync(HttpMethod.Get, "/api/provider/home", token: await LoginAsync("client", clientPhone));
        status.Should().Be(HttpStatusCode.Unauthorized);
        error["message"]!.GetValue<string>().Should().Be("These sign-in details are not for a store account");
    }

    [Fact]
    public async Task The_provider_reject_reasons_need_no_login_and_filter_by_type()
    {
        await using (var db = api.CreateContext())
        {
            var reason = new RejectReason { Type = "provider" };
            reason.Translations.Add(new RejectReasonTranslation { Locale = "en", Name = "Out of stock " + Next() });
            db.RejectReasons.Add(reason);
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/reject_reasons?type=provider");
        status.Should().Be(HttpStatusCode.OK);
        body["status"]!.GetValue<string>().Should().Be("success");
        body["data"]!.AsArray().Should().NotBeEmpty().And.AllSatisfy(r => r!["type"]!.GetValue<string>().Should().Be("provider"));
    }
}
