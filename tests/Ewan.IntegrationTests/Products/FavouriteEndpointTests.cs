using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Products;

/// <summary>S-040: favourites of the token user or the guest token, V1 and V2 (verified products only).</summary>
[Trait("Category", "S040")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class FavouriteEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private static int _sequence = 800;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(int N, long User, string Token, long Verified, long Rejected, long Gone, long Bare);

    private async Task<Setup> SetupAsync()
    {
        var n = Interlocked.Increment(ref _sequence);
        var phone = "516" + n.ToString("D6", CultureInfo.InvariantCulture);
        await using var db = api.CreateContext();
        var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = "Fav " + phone,
            Email = "fv" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            PhoneVerifiedAt = DateTime.UtcNow,
            CountryId = saudi.Id,
            Provider = new Provider { StoreName = "Fav " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 },
        };
        db.Users.Add(user);
        var color = await db.Colors.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
        var size = await db.Sizes.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync(Ct);
        Product Make(string status)
        {
            var product = new Product { Code = "F" + n + status, VerificationStatus = status, CreatedAt = DateTime.UtcNow };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = "Fav " + status, Slug = "fav-" + status + n });
            product.Variants.Add(new ProductVariant { ColorId = color, SizeId = size, Quantity = 2, Price = 10, CreatedAt = DateTime.UtcNow });
            return product;
        }

        var verified = Make("verified");
        var rejected = Make("rejected");
        var gone = Make("verified");
        var bare = new Product { Code = "B" + n, VerificationStatus = "verified", CreatedAt = DateTime.UtcNow, Variants = { new ProductVariant { Quantity = 1, Price = 1, CreatedAt = DateTime.UtcNow } } };
        db.Products.AddRange(verified, rejected, gone, bare);
        await db.SaveChangesAsync(Ct);
        ProviderListingVariant List(Product p)
        {
            var listing = new ProviderListing { ProviderUserId = user.Id, ProductId = p.Id, Variants = { new ProviderListingVariant { ProductVariantId = p.Variants[0].Id, Quantity = 2, Price = 10, PriceAfter = 8, Percentage = 20, IsOffer = true } } };
            db.ProviderListings.Add(listing);
            return listing.Variants[0];
        }

        var lv = List(verified);
        var lr = List(rejected);
        var lg = List(gone);
        var lb = List(bare);
        await db.SaveChangesAsync(Ct);
        gone.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(Ct);

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "fv-" + phone,
            ["type"] = "android",
        });
        return new Setup(n, user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>(), lv.Id, lr.Id, lg.Id, lb.Id);
    }

    private async Task<bool> FavAsync(string prefix, long id, string? guest, string? token = null)
    {
        var json = new JsonObject { ["provider_product_detail_id"] = id };
        if (guest is not null)
        {
            json["guest_token"] = guest;
        }

        var (status, body) = await api.PostAsync($"{prefix}/products/{id}/fav", json, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!["is_fav"]!.GetValue<bool>();
    }

    private async Task<List<long>> ListAsync(string path, string? token = null)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, path, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return [.. body["data"]!.AsArray().Select(f => f!["id"]!.GetValue<long>())];
    }

    [Fact]
    public async Task Guests_and_users_toggle_their_own_favourites()
    {
        var s = await SetupAsync();
        var guest = $"fg{s.N}";
        (await FavAsync("/api/client", s.Verified, guest)).Should().BeTrue();
        (await FavAsync("/api/client", s.Rejected, guest)).Should().BeTrue();
        (await FavAsync("/api/client", s.Gone, guest)).Should().BeTrue();
        (await FavAsync("/api/client", s.Bare, guest)).Should().BeTrue();
        (await FavAsync("/api/client", s.Verified, null, s.Token)).Should().BeTrue();
        (await FavAsync("/api/client", s.Bare, null)).Should().BeTrue("a token-less guest row, which nobody lists");
        await using (var db = api.CreateContext())
        {
            db.Favourites.Add(new Favourite { UserId = s.User, GuestToken = "stray" + s.N, ProviderListingVariantId = s.Rejected });
            await db.SaveChangesAsync(Ct);
        }

        (await ListAsync($"/api/client/favourites?guest_token={guest}")).Should().Equal(s.Verified, s.Rejected, s.Gone, s.Bare);
        (await ListAsync($"/api/v2/client/favourites?guest_token={guest}")).Should().Equal(s.Verified, s.Bare);
        (await ListAsync("/api/client/favourites", s.Token)).Should().Equal(s.Verified);
        (await ListAsync("/api/client/favourites")).Should().BeEmpty();

        var (_, body) = await api.SendAsync(HttpMethod.Get, $"/api/client/favourites?guest_token={guest}");
        var items = body["data"]!.AsArray();
        var first = items[0]!;
        (first["is_fav"]!.GetValue<bool>(), first["color"]!["id"], first["size"]!["id"], first["price_after"]!.GetValue<double>(), first["product"]!["name"]!.GetValue<string>())
            .Should().Match<(bool, JsonNode?, JsonNode?, double, string)>(x => x.Item1 && x.Item2 != null && x.Item3 != null && x.Item4 == 8 && x.Item5 == "Fav verified");
        var gone = items[2]!;
        (gone["product"]!["name"], gone["product"]!["media"]!.AsArray().Count, gone["color"], gone["features"]!.AsArray().Count)
            .Should().Be(((JsonNode?)null, 0, (JsonNode?)null, 0), "a gone product: FavProductResource's else values, no variant");
        (items[3]!["color"], items[3]!["product"]!["name"]!.GetValue<string>()).Should().Be(((JsonNode?)null, ""));

        (await FavAsync("/api/client", s.Verified, guest)).Should().BeFalse();
        (await FavAsync("/api/client", s.Verified, null, s.Token)).Should().BeFalse();
        (await ListAsync("/api/client/favourites", s.Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task V2_refuses_unverified_products_and_both_validate_the_body_id()
    {
        var s = await SetupAsync();
        var (refused, body) = await api.PostAsync($"/api/v2/client/products/{s.Rejected}/fav", new JsonObject { ["provider_product_detail_id"] = s.Rejected, ["guest_token"] = "x" });
        (refused, body["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"));
        (await api.PostAsync($"/api/v2/client/products/{s.Gone}/fav", new JsonObject { ["provider_product_detail_id"] = s.Gone })).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity, "the product is gone");
        (await FavAsync("/api/v2/client", s.Verified, $"v{s.N}")).Should().BeTrue();

        foreach (var route in new[] { "999999", "abc" })
        {
            (await api.PostAsync($"/api/client/products/{route}/fav", new JsonObject { ["provider_product_detail_id"] = s.Verified })).Status
                .Should().Be(HttpStatusCode.UnprocessableEntity, "the route id is validated, the body's is ignored: " + route);
        }

        (await api.PostAsync($"/api/client/products/{s.Verified}/fav", new JsonObject { ["guest_token"] = new JsonArray() })).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        var (ok, toggled) = await api.PostAsync($"/api/client/products/{s.Verified}/fav", new JsonObject { ["provider_product_detail_id"] = 999999, ["guest_token"] = $"b{s.N}" });
        (ok, toggled["data"]!["is_fav"]!.GetValue<bool>()).Should().Be((HttpStatusCode.OK, true), "a wrong body id is replaced by the route's");
        (await FavAsync("/api/client", s.Verified, null)).Should().BeTrue("a guest without a token still toggles (token-less row, as Laravel)");
    }
}
