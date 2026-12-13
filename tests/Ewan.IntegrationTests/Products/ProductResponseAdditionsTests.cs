using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Products;

/// <summary>
/// G-03: the additive product-response fields the dashboards asked for — B6 the catalogue variant's <c>price</c> /
/// <c>offer_price</c> in the dashboard <c>product_details</c>, B7 <c>size_guide_id</c> next to <c>size_guide</c>, B8
/// <c>data.verification_status</c> on the V2 own-product save answers (V1 unchanged).
/// </summary>
[Trait("Category", "G03")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProductResponseAdditionsTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Dashboard = "/api/v2/dashboard/products";
    private const string Own = "/api/v2/provider/own_products";
    private const string OwnV1 = "/api/provider/own_products";
    private const string Password = "Secret12!";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static int _sequence = 1200;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private static string S(long value) => value.ToString(CultureInfo.InvariantCulture);

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    /// <summary>A root category and its leaf (colours and sizes on), returning the leaf.</summary>
    private async Task<long> LeafCategoryAsync()
    {
        var n = Next();
        await using var db = api.CreateContext();
        var root = NewCategory($"G03Root{n}", null);
        db.Categories.Add(root);
        await db.SaveChangesAsync(Ct);
        var leaf = NewCategory($"G03Leaf{n}", root.Id);
        db.Categories.Add(leaf);
        await db.SaveChangesAsync(Ct);
        return leaf.Id;
    }

    private static Category NewCategory(string name, long? parent) => new()
    {
        ParentId = parent,
        HaveColor = true,
        HaveSize = true,
        IsActive = true,
        ProviderAddProduct = true,
        CreatedAt = DateTime.UtcNow,
        Translations = { new CategoryTranslation { Locale = "ar", Name = name + " ar", Slug = name }, new CategoryTranslation { Locale = "en", Name = name, Slug = name } },
    };

    private async Task<(User User, string Token)> ProviderAsync()
    {
        var phone = "517" + Next().ToString("D6", CultureInfo.InvariantCulture);
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "G03 " + phone,
                Email = "g" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Provider = new Provider { StoreName = "G03 store " + phone, Email = "gs" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 },
            });
            await db.SaveChangesAsync(Ct);
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "g03-" + phone,
            ["type"] = "android",
        });
        var token = (body["data"]?["token"] ?? body["token"])!.GetValue<string>();
        await using var read = api.CreateContext();
        return (await read.Users.SingleAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Provider, Ct), token);
    }

    /// <summary>A multipart request (PUT through <c>_method</c>) with PNGs under <paramref name="files"/>.</summary>
    private async Task<(HttpStatusCode Status, JsonNode Body)> FormAsync(string method, string path, List<(string Name, string Value)> fields, string[] files, string token)
    {
        using var client = api.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Host = "ewan.test";
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
        using var form = new MultipartFormDataContent();
        foreach (var (name, value) in method == "POST" ? fields : [.. fields, ("_method", method)])
        {
            form.Add(new StringContent(value, Encoding.UTF8), name);
        }

        foreach (var name in files)
        {
            var file = new ByteArrayContent(Convert.FromBase64String(Png));
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, name, "photo.png");
        }

        request.Content = form;
        using var response = await client.SendAsync(request, Ct);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!);
    }

    private async Task<JsonNode> ShowAsync(long id, string token)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, $"{Dashboard}/{id}", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!;
    }

    private async Task<JsonNode> ListedAsync(string code, string token)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, $"{Dashboard}?keyword={code}", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        return body["data"]!.AsArray().Should().ContainSingle().Subject!;
    }

    private static (double Price, double? Offer) Prices(JsonNode detail) =>
        (detail["price"]!.GetValue<double>(), detail["offer_price"]?.GetValue<double>());

    [Fact]
    public async Task Dashboard_variants_print_their_price_and_offer_price_and_an_update_by_id_shows_in_them()
    {
        var token = await AdminAsync();
        var leaf = await LeafCategoryAsync();
        var code = $"G03P-{Next()}";
        long id;
        long[] variants;
        await using (var db = api.CreateContext())
        {
            var product = new Product { Code = code, VerificationStatus = "verified", ReviewedAt = DateTime.UtcNow, IsActive = true };
            product.Translations.Add(new ProductTranslation { Locale = "en", Name = code, Desc = "desc" });
            product.Variants.Add(new ProductVariant { Price = 50.5m, OfferPrice = 40m, Quantity = 3 });
            product.Variants.Add(new ProductVariant { Price = 10m, Quantity = 1 });
            db.Products.Add(product);
            await db.SaveChangesAsync(Ct);
            db.ProductCategories.Add(new ProductCategory { ProductId = product.Id, CategoryId = leaf });
            await db.SaveChangesAsync(Ct);
            (id, variants) = (product.Id, product.Variants.Select(v => v.Id).ToArray());
        }

        foreach (var data in new[] { await ShowAsync(id, token), await ListedAsync(code, token) })
        {
            var details = data["product_details"]!.AsArray();
            details.Select(d => d!["id"]!.GetValue<long>()).Should().Equal(variants);
            Prices(details[0]!).Should().Be((50.5, (double?)40.0));
            Prices(details[1]!).Should().Be((10.0, (double?)null), "a variant without an offer prints offer_price null");
            details[1]!.AsObject().ContainsKey("offer_price").Should().BeTrue();
            details[0]!.AsObject().Select(p => p.Key).Should().ContainInConsecutiveOrder("limit_num", "price", "offer_price", "rate_avg");
        }

        var owner = await ProviderAsync();
        var (status, body) = await api.SendAsync(HttpMethod.Put, $"{Dashboard}/{id}", new JsonObject
        {
            ["provider_id"] = owner.User.Id,
            ["product_details"] = new JsonArray(
                new JsonObject { ["product_detail_id"] = variants[0], ["price"] = 60, ["offer_price"] = 45 },
                new JsonObject { ["product_detail_id"] = variants[1], ["price"] = 12, ["offer_price"] = 9 }),
        }, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!["product_details"]!.AsArray().Select(d => Prices(d!)).Should().Equal((60.0, (double?)45.0), (12.0, (double?)9.0));
        (await ShowAsync(id, token))["product_details"]!.AsArray().Select(d => Prices(d!)).Should().Equal((60.0, (double?)45.0), (12.0, (double?)9.0));
    }

    [Fact]
    public async Task Size_guide_id_names_the_guide_image_and_the_dashboard_image_route_removes_it()
    {
        var token = await AdminAsync();
        var leaf = await LeafCategoryAsync();
        var (owner, _) = await ProviderAsync();
        var n = Next();
        var code = $"G03G-{n}";
        var fields = new List<(string Name, string Value)>
        {
            ("en[name]", $"Guide{n}"), ("en[desc]", "desc"), ("ar[name]", $"Guide{n} ar"), ("ar[desc]", "وصف"),
            ("provider_id", S(owner.Id)), ("category_ids[0]", S(leaf)), ("code", code),
            ("product_details[0][quantity]", "2"), ("product_details[0][price]", "30"),
        };
        var (status, body) = await FormAsync("POST", Dashboard, fields, ["products_image[0][image]", "size_guide"], token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var id = body["data"]!["id"]!.GetValue<long>();
        long guideId;
        await using (var db = api.CreateContext())
        {
            guideId = await db.ProductImages.Where(i => i.ProductId == id && i.Option == "size_guide").Select(i => i.Id).SingleAsync(Ct);
        }

        foreach (var data in new[] { body["data"]!, await ShowAsync(id, token), await ListedAsync(code, token) })
        {
            (data["size_guide_id"]!.GetValue<long>(), data["size_guide"]!.GetValue<string>()).Should()
                .Match<(long Id, string Url)>(g => g.Id == guideId && g.Url.Contains($"/storage/images/products/{id}/", StringComparison.Ordinal));
            data.AsObject().Select(p => p.Key).Should().ContainInConsecutiveOrder("size_guide", "size_guide_id");
        }

        (status, body) = await api.SendAsync(HttpMethod.Delete, $"{Dashboard}/images/{guideId}", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        foreach (var data in new[] { await ShowAsync(id, token), await ListedAsync(code, token) })
        {
            (data["size_guide"], data["size_guide_id"]).Should().Be(((JsonNode?)null, (JsonNode?)null), "without a guide both are null");
            data.AsObject().ContainsKey("size_guide_id").Should().BeTrue();
        }

        await using (var db = api.CreateContext())
        {
            (await db.ProductImages.CountAsync(i => i.ProductId == id && i.Option == "product", Ct)).Should().Be(1, "only the guide was removed");
        }
    }

    [Fact]
    public async Task V2_own_product_saves_print_the_verification_status_of_the_product_they_describe()
    {
        var leaf = await LeafCategoryAsync();
        var (_, token) = await ProviderAsync();
        var n = Next();
        List<(string Name, string Value)> Fields(string name, string code) =>
        [
            ("ar[name]", $"{name}{n} ar"), ("ar[desc]", "وصف"), ("en[name]", $"{name}{n}"), ("en[desc]", $"{name} desc"),
            ("price", "100"), ("quantity", "5"), ("limit_num", "2"), ("category_ids[]", S(leaf)), ("code", code),
        ];

        var (status, body) = await FormAsync("POST", Own, Fields("Lamp", $"G03O-{n}"), ["images[]"], token);
        (status, body["data"]!["verification_status"]?.GetValue<string>()).Should().Be((HttpStatusCode.OK, "pending"), body.ToJsonString());
        var lamp = body["data"]!["id"]!.GetValue<long>();

        (status, body) = await FormAsync("POST", OwnV1, Fields("Desk", $"G03V1-{n}"), ["images[]"], token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!.AsObject().ContainsKey("verification_status").Should().BeFalse("V1 answers are unchanged");
        var desk = body["data"]!["id"]!.GetValue<long>();
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{OwnV1}/{desk}", new JsonObject { ["quantity"] = 4 }, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["data"]!.AsObject().ContainsKey("verification_status").Should().BeFalse("V1 answers are unchanged");

        await using (var db = api.CreateContext())
        {
            await db.Products.Where(p => p.Id == lamp).ExecuteUpdateAsync(s => s.SetProperty(p => p.VerificationStatus, "verified"), Ct);
            await db.ProductVariants.Where(v => v.ProductId == lamp).ExecuteUpdateAsync(s => s.SetProperty(v => v.LimitNum, (int?)null), Ct);
        }

        // Unchanged values: edited in place, the saved product is still verified.
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{Own}/{lamp}", new JsonObject
        {
            ["en"] = new JsonObject { ["name"] = $"Lamp{n}", ["desc"] = "Lamp desc" },
            ["price"] = 100,
            ["offer_price"] = null,
            ["limit_num"] = null,
            ["code"] = $"G03O-{n}",
            ["category_ids"] = new JsonArray(leaf),
        }, token: token);
        (status, body["verification_required"]!.GetValue<bool>(), body["data"]!["id"]!.GetValue<long>(), body["data"]!["verification_status"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.OK, false, lamp, "verified"), body.ToJsonString());

        // A change to the verified product: the answer describes the new revision, pending review.
        (status, body) = await api.SendAsync(HttpMethod.Put, $"{Own}/{lamp}", new JsonObject { ["price"] = 150 }, token: token);
        (status, body["verification_required"]!.GetValue<bool>(), body["data"]!["verification_status"]!.GetValue<string>())
            .Should().Be((HttpStatusCode.OK, true, "pending"), body.ToJsonString());
        body["data"]!["id"]!.GetValue<long>().Should().NotBe(lamp);
    }
}
