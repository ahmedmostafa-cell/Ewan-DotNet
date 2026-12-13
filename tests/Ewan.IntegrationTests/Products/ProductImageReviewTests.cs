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
/// G-01: product images survive review. A1 — a revision carries the original's photos and size guide plus the sent ones,
/// and approval (verify or the V2 admin edit) syncs the original to it by option and file, keeping unchanged rows. A2 — the
/// provider cannot delete a product's last photo, and a deleted photo is also removed from the pending revision.
/// </summary>
[Trait("Category", "G01")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ProductImageReviewTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string Own = "/api/v2/provider/own_products";
    private const string Verification = "/api/v2/dashboard/verification/products";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static int _sequence = 1300;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Next() => Interlocked.Increment(ref _sequence);

    private sealed record Image(long Id, string Option, string File);

    private sealed record Store(long UserId, string Token, long Category);

    /// <summary>A provider with a store and a category open to its own products.</summary>
    private async Task<Store> StoreAsync()
    {
        var phone = "519" + Next().ToString("D6", CultureInfo.InvariantCulture);
        long category;
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            db.Users.Add(new User
            {
                AccountType = AccountTypes.Provider,
                FullName = "Img " + phone,
                Email = "i" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Provider = new Provider { StoreName = "Img store " + phone, Email = "is" + phone + "@ewan.test", PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2 },
            });
            var lamps = new Category
            {
                IsActive = true,
                ProviderAddProduct = true,
                CreatedAt = DateTime.UtcNow,
                Translations = { new CategoryTranslation { Locale = "ar", Name = "مصابيح " + phone, Slug = "img" + phone }, new CategoryTranslation { Locale = "en", Name = "Lamps " + phone, Slug = "img" + phone } },
            };
            db.Categories.Add(lamps);
            await db.SaveChangesAsync(Ct);
            category = lamps.Id;
        }

        var (_, body) = await api.PostAsync("/api/provider/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "img-" + phone,
            ["type"] = "android",
        });
        await using var read = api.CreateContext();
        var user = await read.Users.SingleAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Provider, Ct);
        return new Store(user.Id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>(), category);
    }

    private async Task<string> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    /// <summary>
    /// A multipart request (PUT through <c>_method</c>) with PNGs under <paramref name="files"/>. Every file has its own
    /// client name: uploads are named <c>&lt;unix seconds&gt;___file_&lt;client name&gt;</c> (pre-existing P1).
    /// </summary>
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
            form.Add(file, name, $"photo{Next()}.png");
        }

        request.Content = form;
        using var response = await client.SendAsync(request, Ct);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!);
    }

    /// <summary>A verified own product with <paramref name="photos"/> photos and a size guide.</summary>
    private async Task<long> VerifiedAsync(Store store, int photos)
    {
        var n = Next();
        var (status, body) = await FormAsync("POST", Own,
            [("ar[name]", $"Lamp{n} ar"), ("ar[desc]", "وصف"), ("en[name]", $"Lamp{n}"), ("en[desc]", "desc"), ("price", "100"), ("quantity", "5"), ("limit_num", "2"),
             ("category_ids[]", store.Category.ToString(CultureInfo.InvariantCulture))],
            [.. Enumerable.Repeat("images[]", photos), "size_guide"], store.Token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        var id = body["data"]!["id"]!.GetValue<long>();
        await using var db = api.CreateContext();
        await db.Products.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.VerificationStatus, "verified"), Ct);
        return id;
    }

    /// <summary>The provider's PUT on a verified product: its pending revision's id.</summary>
    private async Task<long> ReviseAsync(Store store, long product, List<(string Name, string Value)> fields, string[] files)
    {
        var (status, body) = await FormAsync("PUT", $"{Own}/{product}", fields, files, store.Token);
        (status, body["verification_required"]?.GetValue<bool>()).Should().Be((HttpStatusCode.OK, true), body.ToJsonString());
        return body["data"]!["id"]!.GetValue<long>();
    }

    private async Task<Image[]> ImagesAsync(long product)
    {
        await using var db = api.CreateContext();
        return await db.ProductImages.Where(i => i.ProductId == product && i.ProductVariantId == null).OrderBy(i => i.Id)
            .Select(i => new Image(i.Id, i.Option, i.File)).ToArrayAsync(Ct);
    }

    private string Stored(long product, string file) =>
        Path.Combine(api.StorageRoot, "public", "images", "products", product.ToString(CultureInfo.InvariantCulture), file);

    private async Task VerifyAsync(long revision)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Post, $"{Verification}/{revision}/verify", new JsonObject(), await AdminAsync());
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
    }

    private Task<(HttpStatusCode Status, JsonNode Body)> DeleteAsync(long image, Store store, string locale = "en") =>
        api.SendAsync(HttpMethod.Delete, $"/api/provider/products/images/{image}", token: store.Token, locale: locale);

    [Fact]
    public async Task A1_a_revision_with_a_new_photo_keeps_the_originals_and_approval_adds_it()
    {
        var store = await StoreAsync();
        var product = await VerifiedAsync(store, photos: 3);
        var before = await ImagesAsync(product);
        var revision = await ReviseAsync(store, product, [], ["images[]"]);

        var copies = await ImagesAsync(revision);
        (copies.Count(i => i.Option == "product"), copies.Count(i => i.Option == "size_guide")).Should().Be((4, 1), "the original's 3 photos and size guide are copied, then the sent photo added");
        copies.Select(i => i.File).Should().Contain(before.Select(i => i.File));
        copies.Should().OnlyContain(i => File.Exists(Stored(revision, i.File)));

        await VerifyAsync(revision);
        var after = await ImagesAsync(product);
        after.Count(i => i.Option == "product").Should().Be(4, "ticket A1: 3 + 1 new → 4, not 1");
        after.Take(before.Length).Should().Equal(before, "unchanged images keep their rows (ids) and files");
        after.Should().OnlyContain(i => File.Exists(Stored(product, i.File)));
        using var client = api.Factory.CreateClient();
        foreach (var image in before)
        {
            (await client.GetAsync($"/storage/images/products/{product}/{image.File}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK, "the photos the apps already show still load");
        }
    }

    [Fact]
    public async Task A1_the_V2_admin_edit_of_a_revision_merges_the_same_way()
    {
        var store = await StoreAsync();
        var product = await VerifiedAsync(store, photos: 3);
        var before = await ImagesAsync(product);
        var revision = await ReviseAsync(store, product, [], ["images[]"]);

        var (status, body) = await api.SendAsync(HttpMethod.Put, $"/api/v2/dashboard/products/{revision}", new JsonObject { ["provider_id"] = store.UserId }, await AdminAsync());
        (status, body["data"]?["id"]?.GetValue<long>()).Should().Be((HttpStatusCode.OK, product), body.ToJsonString());
        var after = await ImagesAsync(product);
        after.Count(i => i.Option == "product").Should().Be(4);
        after.Take(before.Length).Should().Equal(before);
        after.Should().OnlyContain(i => File.Exists(Stored(product, i.File)));
    }

    [Fact]
    public async Task A1_a_photo_and_size_guide_removed_from_the_revision_go_on_approval()
    {
        var store = await StoreAsync();
        var product = await VerifiedAsync(store, photos: 3);
        var before = await ImagesAsync(product);
        var revision = await ReviseAsync(store, product, [("price", "120")], []);
        var copies = await ImagesAsync(revision);
        var dropped = copies.First(i => i.Option == "product");
        (await DeleteAsync(dropped.Id, store)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync(copies.Single(i => i.Option == "size_guide").Id, store)).Status.Should().Be(HttpStatusCode.OK);
        (await ImagesAsync(product)).Should().Equal(before, "deleting from the revision leaves the live product until approval");

        await VerifyAsync(revision);
        var after = await ImagesAsync(product);
        after.Should().Equal(before.Where(i => i.Option == "product" && i.File != dropped.File), "the removed photo and size guide go; the others keep their rows");
        before.Where(i => i.File == dropped.File || i.Option == "size_guide").Should().OnlyContain(i => !File.Exists(Stored(product, i.File)), "their files go too");
    }

    [Fact]
    public async Task A1_a_price_only_revision_leaves_the_images_as_they_were()
    {
        var store = await StoreAsync();
        var product = await VerifiedAsync(store, photos: 3);
        var before = await ImagesAsync(product);
        var revision = await ReviseAsync(store, product, [("price", "120")], []);

        await VerifyAsync(revision);
        (await ImagesAsync(product)).Should().Equal(before, "same rows, same files");
        before.Should().OnlyContain(i => File.Exists(Stored(product, i.File)));
    }

    [Fact]
    public async Task A2_the_last_photo_cannot_be_deleted_but_a_size_guide_can()
    {
        var store = await StoreAsync();
        var product = await VerifiedAsync(store, photos: 1);
        var images = await ImagesAsync(product);
        var photo = images.Single(i => i.Option == "product");

        var (status, body) = await DeleteAsync(photo.Id, store);
        (status, body.ToJsonString()).Should().Be((HttpStatusCode.UnprocessableEntity, """{"status":"fail","data":null,"message":"A product must keep at least one image."}"""));
        (await DeleteAsync(photo.Id, store, "ar")).Body["message"]!.GetValue<string>().Should().Be("لا يمكن حذف آخر صورة للمنتج");
        (await ImagesAsync(product)).Should().Contain(photo);
        File.Exists(Stored(product, photo.File)).Should().BeTrue("nothing is deleted");

        (status, body) = await DeleteAsync(images.Single(i => i.Option == "size_guide").Id, store);
        (status, body["messages"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "deleted successfully"), "size guides can always be deleted");
        (await ImagesAsync(product)).Should().Equal(photo);
    }

    [Fact]
    public async Task A2_a_photo_deleted_from_the_original_leaves_the_pending_revision_too()
    {
        var store = await StoreAsync();
        var product = await VerifiedAsync(store, photos: 3);
        var originals = await ImagesAsync(product);
        var revision = await ReviseAsync(store, product, [("price", "120")], []);
        var copies = await ImagesAsync(revision);
        var photos = originals.Where(i => i.Option == "product").ToArray();
        var (a, b, c, guide) = (photos[0], photos[1], photos[2], originals.Single(i => i.Option == "size_guide"));

        // A photo and the size guide: the revision's copies go with them.
        (await DeleteAsync(a.Id, store)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync(guide.Id, store)).Status.Should().Be(HttpStatusCode.OK);
        (await ImagesAsync(revision)).Select(i => i.File).Should().Equal(b.File, c.File);
        File.Exists(Stored(revision, a.File)).Should().BeFalse();

        // The revision's last photo stays (analysis F3): the provider removed the other copy from the revision itself.
        (await DeleteAsync(copies.Single(i => i.File == b.File).Id, store)).Status.Should().Be(HttpStatusCode.OK);
        (await DeleteAsync(c.Id, store)).Status.Should().Be(HttpStatusCode.OK);
        (await ImagesAsync(revision)).Select(i => i.File).Should().Equal(c.File);

        await VerifyAsync(revision);
        (await ImagesAsync(product)).Should().ContainSingle("approval brings back neither the deleted photo nor the size guide").Which.File.Should().Be(c.File);
    }

    [Fact]
    public async Task A1_a_revision_without_photos_made_before_G01_leaves_the_originals_photos()
    {
        var store = await StoreAsync();
        long product, revision;
        await using (var db = api.CreateContext())
        {
            var original = new Product { OwnerProviderUserId = store.UserId, VerificationStatus = "verified" };
            original.Translations.Add(new ProductTranslation { Locale = "en", Name = "Legacy", Desc = "Legacy desc" });
            original.Images.Add(new ProductImage { Option = "product", File = "kept.png" });
            original.Images.Add(new ProductImage { Option = "size_guide", File = "old-guide.png" });
            db.Products.Add(original);
            await db.SaveChangesAsync(Ct);
            var pending = new Product { OwnerProviderUserId = store.UserId, VerificationStatus = "pending", RevisionOfProductId = original.Id };
            pending.Translations.Add(new ProductTranslation { Locale = "en", Name = "Legacy", Desc = "Legacy desc" });
            pending.Images.Add(new ProductImage { Option = "size_guide", File = "new-guide.png" });
            db.Products.Add(pending);
            await db.SaveChangesAsync(Ct);
            (product, revision) = (original.Id, pending.Id);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Stored(product, "old-guide.png"))!);
        await File.WriteAllTextAsync(Stored(product, "old-guide.png"), "x", Ct);
        await VerifyAsync(revision);
        (await ImagesAsync(product)).Select(i => (i.Option, i.File)).Should().Equal([("product", "kept.png"), ("size_guide", "new-guide.png")],
            "decision 6: the photo stays, the size guide is the revision's");
        File.Exists(Stored(product, "old-guide.png")).Should().BeFalse();
    }
}
