using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Flows;

/// <summary>
/// S-055: the apps' journeys end to end on the simulation seed, every step through the API as the consumer sends it
/// (Flutter client app, Vue provider portal, Vue admin portal). Each step asserts only what the next screen reads, so
/// a break between stories shows up here even when every story's own tests pass.
/// </summary>
[Trait("Category", "S055")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class AppJourneyTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "secret1";
    private static int _sequence;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Text(JsonNode? node) => node!.GetValue<object>().ToString()!;

    private static long Id(JsonNode? node) => long.Parse(Text(node), CultureInfo.InvariantCulture);

    private async Task<(HttpStatusCode Status, JsonNode Body)> GetAsync(string path, string? token) =>
        await api.SendAsync(HttpMethod.Get, path, token: token);

    private static void Ok((HttpStatusCode Status, JsonNode Body) answer, string step) =>
        answer.Status.Should().Be(HttpStatusCode.OK, step + ": " + answer.Body.ToJsonString());

    /// <summary>Register → OTP → verified token, as the app's sign-up screens (A1, A2).</summary>
    private async Task<(long Id, string Token)> SignUpAsync()
    {
        var phone = "559" + Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture);
        var countries = await GetAsync("/api/client/countries", null);
        Ok(countries, "countries");
        var saudi = countries.Body["data"]!.AsArray().First(c => Text(c!["phone_code"]).TrimStart('+') == "966")!;

        var register = await api.PostAsync("/api/client/register", new JsonObject
        {
            ["full_name"] = "Journey " + phone,
            ["email"] = phone + "@journey.test",
            ["password"] = Password,
            ["country_id"] = Id(saudi["id"]),
            ["phone"] = phone,
            ["device_token"] = "journey-" + phone,
        });
        Ok(register, "register");
        var code = Text(register.Body["dev_message"]);

        var verify = await api.PostAsync("/api/client/verify", new JsonObject
        {
            ["country_id"] = Id(saudi["id"]),
            ["phone"] = phone,
            ["code"] = code,
            ["type"] = "android",
            ["device_token"] = "journey-" + phone,
        });
        Ok(verify, "verify");
        var token = verify.Body["data"]!["token"]!.GetValue<string>();
        await using var db = api.CreateContext();
        var id = await db.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
        return (id, token);
    }

    private async Task<string> StaffAsync(string slug)
    {
        var login = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = slug + "@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        Ok(login, slug + " login");
        return login.Body["data"]!["token"]!.GetValue<string>();
    }

    /// <summary>A seeded store with a verified product in stock; its portal token and one listed variant.</summary>
    private async Task<(string Token, long Variant, decimal Balance)> StoreAsync()
    {
        await using var db = api.CreateContext();
        var pick = await (
            from v in db.ProviderListingVariants
            join l in db.ProviderListings on v.ProviderListingId equals l.Id
            join u in db.Users on l.ProviderUserId equals u.Id
            join p in db.Products on l.ProductId equals p.Id
            where v.Quantity >= 5 && u.Email == "provider1@ewan.test" && p.VerificationStatus == "verified"
            orderby v.Id
            select new { v.Id, u.Phone, u.CountryId, UserId = u.Id }).FirstAsync(Ct);
        var balance = await db.Wallets.Where(w => w.UserId == pick.UserId).Select(w => w.Balance).SingleAsync(Ct);
        var login = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = pick.Phone,
            ["password"] = SimulationSeeder.DemoPassword,
            ["country_id"] = pick.CountryId,
            ["device_token"] = "journey-store",
            ["type"] = "android",
        });
        Ok(login, "provider login");
        return ((login.Body["data"]?["token"] ?? login.Body["token"])!.GetValue<string>(), pick.Id, balance);
    }

    /// <summary>The address form (D1) on a shipping city chosen from the app's city picker (R2).</summary>
    private async Task<long> AddressAsync(string token)
    {
        var cities = await GetAsync("/api/client/all_cities", token);
        Ok(cities, "cities");
        var city = Id(cities.Body["data"]![0]!["id"]);
        await using var db = api.CreateContext();
        var country = await db.Cities.Where(c => c.Id == city).Select(c => c.CountryId).SingleAsync(Ct);
        var me = await GetAsync("/api/client/profile", token);
        Ok(me, "profile");
        var created = await api.PostAsync("/api/client/addresses", new JsonObject
        {
            ["name"] = "Home",
            ["is_default"] = 1,
            ["full_name"] = "Journey Buyer",
            ["country_id"] = country,
            ["city_id"] = city,
            ["phone_code"] = "966",
            ["phone"] = Text(me.Body["data"]!["phone"]),
            ["lat"] = 24.7,
            ["lng"] = 46.6,
            ["location_description"] = "Building 7",
        }, token);
        Ok(created, "address");
        var list = await GetAsync("/api/client/addresses", token);
        Ok(list, "addresses");
        return Id(list.Body["data"]![0]!["id"]);
    }

    [Fact]
    public async Task A_new_client_buys_the_store_delivers_and_the_client_rates_it()
    {
        var (buyer, token) = await SignUpAsync();
        Ok(await GetAsync("/api/client/home", token), "home");
        Ok(await GetAsync("/api/client/count_of_values", token), "badges");
        var (store, variant, _) = await StoreAsync();

        // Product page → favourite → cart (K1–K3) → address → checkout (K7).
        Ok(await GetAsync("/api/v2/client/products/" + variant, token), "product page");
        var fav = await api.PostAsync($"/api/client/products/{variant}/fav", null, token);
        Ok(fav, "favourite");
        fav.Body["data"]!["is_fav"]!.GetValue<bool>().Should().BeTrue();
        Ok(await GetAsync("/api/client/favourites", token), "wishlist");

        var added = await api.PostAsync("/api/client/carts", new JsonObject { ["_method"] = "POST", ["provider_product_detail_id"] = variant, ["quantity"] = 2 }, token);
        Ok(added, "add to cart");
        var item = Id(added.Body["data"]!["items"]![0]!["id"]);
        var updated = await api.PostAsync("/api/client/carts/update_count", new JsonObject { ["_method"] = "PUT", ["cart_product_id"] = item, ["count"] = 1 }, token);
        Ok(updated, "change quantity");
        var cart = await api.PostAsync("/api/client/carts", new JsonObject { ["_method"] = "GET" }, token);
        Ok(cart, "cart");
        cart.Body["data"]!["items"]!.AsArray().Should().ContainSingle();
        cart.Body["total_price"]!.GetValue<decimal>().Should().BePositive();

        var address = await AddressAsync(token);
        var placed = await api.PostAsync("/api/client/orders", new JsonObject { ["address_id"] = address, ["pay_type"] = "cash" }, token);
        Ok(placed, "checkout");
        var order = Id(placed.Body["data"]!["id"]);
        var mine = await GetAsync("/api/client/orders", token);
        Ok(mine, "my orders");
        mine.Body["data"]!.AsArray().Select(o => Id(o!["id"])).Should().Contain(order);
        (await api.PostAsync("/api/client/carts", new JsonObject { ["_method"] = "GET" }, token)).Body["count_of_cart"]!.GetValue<int>().Should().Be(0, "checkout empties the cart");

        // The store sees it in the portal and moves it to delivered (direct delivery), then finished.
        var incoming = await GetAsync("/api/provider/orders", store);
        Ok(incoming, "provider orders");
        incoming.Body["data"]!.AsArray().Select(o => Id(o!["id"])).Should().Contain(order);
        Ok(await GetAsync("/api/provider/orders/" + order, store), "provider order");
        foreach (var status in new[] { "preparing", "delivered", "finished" })
        {
            Ok(await api.PostAsync("/api/provider/change_status/" + order, new JsonObject { ["status"] = status }, store), "status " + status);
        }

        var shown = await GetAsync("/api/client/orders/" + order, token);
        Ok(shown, "order details");
        Text(shown.Body["data"]!["status"]).Should().Be("finished");

        // The client rates the delivered item (V1); the store and the dashboard see the review.
        var rated = await api.PostAsync("/api/client/rates", new JsonObject { ["rate"] = 5, ["order_id"] = order, ["provider_product_detail_id"] = variant, ["review"] = "Great" }, token);
        Ok(rated, "rate");
        Ok(await GetAsync("/api/client/my_rates", token), "my rates");
        Ok(await GetAsync("/api/client/rates/" + variant, token), "product reviews");
        Ok(await GetAsync("/api/provider/my_rates", store), "store reviews");
        var admin = await StaffAsync("admin");
        var reviews = await GetAsync("/api/dashboard/rates", admin);
        Ok(reviews, "dashboard rates");
        Ok(await GetAsync("/api/dashboard/orders/" + order, admin), "dashboard order");
        Ok(await GetAsync("/api/dashboard/statistics", admin), "statistics");

        await using var db = api.CreateContext();
        (await db.Orders.Where(o => o.Id == order).Select(o => new { o.Status, o.UserId }).SingleAsync(Ct)).Should().Be(new { Status = "finished", UserId = buyer });
    }

    [Fact]
    public async Task A_client_cancels_and_withdraws_and_the_accountant_decides_within_the_accountant_role()
    {
        var (buyer, token) = await SignUpAsync();
        var (_, variant, _) = await StoreAsync();
        var address = await AddressAsync(token);
        Ok(await api.PostAsync("/api/client/carts", new JsonObject { ["_method"] = "POST", ["provider_product_detail_id"] = variant, ["quantity"] = 1 }, token), "add to cart");
        var placed = await api.PostAsync("/api/client/orders", new JsonObject { ["address_id"] = address, ["pay_type"] = "cash" }, token);
        Ok(placed, "checkout");
        var order = Id(placed.Body["data"]!["id"]);

        // Cancel with a reason picked from the app's list (O6 → O3).
        var reasons = await GetAsync("/api/client/reject_reasons", token);
        Ok(reasons, "reject reasons");
        var cancelled = await api.PostAsync("/api/client/orders/cancel_order/" + order, new JsonObject
        {
            ["reject_reason_id"] = Id(reasons.Body["data"]![0]!["id"]),
            ["status"] = "client_cancel",
        }, token);
        Ok(cancelled, "cancel");
        Text(cancelled.Body["data"]!["status"]).Should().Be("client_cancel");

        // Wallet: the client asks to withdraw what an admin credited (P1, P4).
        await using (var db = api.CreateContext())
        {
            var wallet = await db.Wallets.SingleOrDefaultAsync(w => w.UserId == buyer, Ct);
            if (wallet is null)
            {
                db.Wallets.Add(new Wallet { UserId = buyer, Balance = 120 });
            }
            else
            {
                wallet.Balance = 120;
            }

            await db.SaveChangesAsync(Ct);
        }

        var balance = await GetAsync("/api/client/wallet_transations", token);
        Ok(balance, "wallet");
        decimal.Parse(Text(balance.Body["balance"]), CultureInfo.InvariantCulture).Should().Be(120);
        Ok(await api.PostAsync("/api/client/withdrawals", new JsonObject
        {
            ["amount"] = "50",
            ["bank_name"] = "Rajhi",
            ["account_number"] = "6080 1016 7519",
            ["iban"] = "SA0380000000608010167519",
            ["city"] = "Riyadh",
        }, token), "withdrawal request");

        // The accountant sees the order and the request, decides the request, and is refused outside the role.
        var accountant = await StaffAsync("accountant");
        Ok(await GetAsync("/api/dashboard/orders/" + order, accountant), "accountant order");
        var requests = await GetAsync("/api/dashboard/withdrawals?status=pending", accountant);
        Ok(requests, "accountant withdrawals");
        long request;
        await using (var db = api.CreateContext())
        {
            request = await db.Withdrawals.Where(w => w.UserId == buyer).Select(w => w.Id).SingleAsync(Ct);
        }

        requests.Body["data"]!.AsArray().Select(w => Id(w!["id"])).Should().Contain(request);
        Ok(await api.PostAsync("/api/dashboard/change_status/" + request, new JsonObject { ["status"] = "accepted" }, accountant), "accept");
        decimal.Parse(Text((await GetAsync("/api/client/wallet_transations", token)).Body["balance"]), CultureInfo.InvariantCulture).Should().Be(70);

        Ok(await GetAsync("/api/dashboard/statistics", accountant), "statistics for any staff");
        (await api.PostAsync("/api/dashboard/charge/" + buyer, new JsonObject { ["amount"] = 10, ["type"] = "charge" }, accountant)).Status
            .Should().Be(HttpStatusCode.Forbidden, "wallet adjustments are outside the accountant's read-only money role");
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/orders/" + order, token: accountant)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync("/api/dashboard/withdrawals", token)).Status.Should().Be(HttpStatusCode.Unauthorized, "a client token never reaches the dashboard");
        (await GetAsync("/api/dashboard/withdrawals", null)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }
}
