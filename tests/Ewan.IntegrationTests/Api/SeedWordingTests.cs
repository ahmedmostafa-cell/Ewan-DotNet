using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Localization;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Api;

/// <summary>
/// G-04 on the seeded demo database: colour and size are flags of the main category in the seed (C9) and the product
/// form's options follow the root flags; the Arabic/English title attributes read as titles (C11); a refused delivery
/// agent delete says why (C12); the rate-title list searches by keyword (C13). Each fact shows the bug case fixed and
/// the legitimate case unchanged.
/// </summary>
[Trait("Category", "G04")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class SeedWordingTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private async Task<long> IdOfAsync(string englishName)
    {
        await using var db = api.CreateContext();
        return await db.Categories.Where(c => c.Translations.Any(t => t.Locale == "en" && t.Name == englishName)).Select(c => c.Id).SingleAsync(Ct);
    }

    private static string S(long value) => value.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public async Task C9_the_demo_seed_flags_the_main_category_and_a_clothing_product_saves_with_colour_and_size()
    {
        await using (var db = api.CreateContext())
        {
            var categories = await db.Categories.Include(c => c.Translations).ToListAsync(Ct);
            var sized = await db.CategorySizes.Select(l => l.CategoryId).Distinct().ToListAsync(Ct);
            categories.Where(c => c.ParentId != null).Should().NotBeEmpty().And.OnlyContain(c => !c.HaveColor && !c.HaveSize, "the save and the API read the flags of the root");
            foreach (var root in categories.Where(c => c.ParentId == null))
            {
                var clothing = categories.Any(c => c.ParentId == root.Id && sized.Contains(c.Id));
                (root.HaveColor, root.HaveSize).Should().Be((clothing, clothing), root.Translations.Single(t => t.Locale == "en").Name);
            }
        }

        var token = await Admin();
        var dresses = await IdOfAsync("Dresses");
        var perfumes = await IdOfAsync("Perfumes");
        long provider, color, size;
        await using (var db = api.CreateContext())
        {
            provider = await db.Users.Where(u => u.AccountType == AccountTypes.Provider).OrderBy(u => u.Id).Select(u => u.Id).FirstAsync(Ct);
            color = await db.Colors.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(Ct);
            size = await db.CategorySizes.Where(l => l.CategoryId == dresses).Select(l => l.SizeId).FirstAsync(Ct);
        }

        List<(string, string)> Product(long category, string code) =>
        [
            ("ar[name]", "فستان " + code), ("ar[desc]", "وصف"), ("en[name]", "Dress " + code), ("en[desc]", "desc"),
            ("provider_id", S(provider)), ("category_ids[0]", S(category)), ("code", code),
            ("product_details[0][color_id]", S(color)), ("product_details[0][size_id]", S(size)), ("product_details[0][quantity]", "5"),
            ("product_details[0][price]", "50"), ("product_details[0][code]", code + "-1"),
        ];

        var saved = await api.SendFormAsync(HttpMethod.Post, "/api/dashboard/products", token, Product(dresses, "G04-DRESS"), "products_image[0][image]");
        saved.Status.Should().Be(HttpStatusCode.OK, "before G-04 the seeded clothing root had no flags and this was a 422: " + saved.Body.ToJsonString());

        var refused = await api.SendFormAsync(HttpMethod.Post, "/api/dashboard/products", token, Product(perfumes, "G04-PERFUME"), "products_image[0][image]");
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, "perfumes are not sold by colour");
        refused.Body["message"]!.GetValue<string>().Should().Be(LaravelTranslator.Default.Get("dashboard.error.you_cant_add_color_in_this_category", "en"));
    }

    [Fact]
    public async Task C9_get_categories_features_offers_colours_and_sizes_only_under_a_flagged_root()
    {
        var token = await Admin();
        var dresses = await IdOfAsync("Dresses");
        var perfumes = await IdOfAsync("Perfumes");
        int colors;
        await using (var db = api.CreateContext())
        {
            colors = await db.Colors.CountAsync(Ct);
        }

        var clothing = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/get_categories_features?category_ids[]={dresses}", token)).Body["data"]!;
        clothing["colors"]!.AsArray().Should().HaveCount(colors);
        clothing["sizes"]!.AsArray().Should().NotBeEmpty();

        var perfume = (await api.SendJsonAsync(HttpMethod.Get, $"/api/dashboard/get_categories_features?category_ids[]={perfumes}", token)).Body["data"]!;
        perfume["colors"]!.AsArray().Should().BeEmpty("the save refuses a colour under an unflagged root, so the form must not offer one");
        perfume["sizes"]!.AsArray().Should().BeEmpty();

        var none = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/get_categories_features", token)).Body["data"]!;
        none["colors"]!.AsArray().Should().HaveCount(colors, "with no category the answer is as before");
        none["sizes"]!.AsArray().Should().BeEmpty();
    }

    [Fact]
    public async Task C11_a_missing_title_names_the_arabic_and_english_title()
    {
        var token = await Admin();

        var en = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/rate_titles", token, new JsonObject());
        en.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        en.Body["errors"]!["ar.title"]![0]!.GetValue<string>().Should().Be("The Arabic title field is required.");
        en.Body["errors"]!["en.title"]![0]!.GetValue<string>().Should().Be("The English title field is required.");

        var ar = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/rate_titles", token, new JsonObject(), "ar");
        ar.Body["errors"]!["ar.title"]![0]!.GetValue<string>().Should().Contain("العنوان باللغة العربية").And.NotContain("الفاعلية");
        ar.Body["errors"]!["en.title"]![0]!.GetValue<string>().Should().Contain("العنوان باللغة الإنجليزية").And.NotContain("الفاعلية");
    }

    [Theory]
    [InlineData("en", "This delivery agent has orders and cannot be deleted. Deactivate them instead.")]
    [InlineData("ar", "لا يمكن حذف المندوب لأن لديه طلبات. يمكنك إيقافه بدلاً من ذلك.")]
    public async Task C12_a_refused_delivery_agent_delete_says_he_has_orders(string locale, string message)
    {
        var token = await Admin();
        long withOrders;
        await using (var db = api.CreateContext())
        {
            withOrders = await db.Orders.Where(o => o.DeliveryAgentId != null).Select(o => o.DeliveryAgentId!.Value).FirstAsync(Ct);
        }

        var refused = await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/delivery_agents/{withOrders}", token, locale: locale);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        refused.Body["messages"]!.GetValue<string>().Should().Be(message);

        var phone = locale == "en" ? "579950001" : "579950002";
        var fresh = (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/delivery_agents", token, new JsonObject { ["name"] = "G04 " + locale, ["phone_code"] = "966", ["phone"] = phone }))
            .Body["data"]!["id"]!.GetValue<long>();
        var deleted = await api.SendJsonAsync(HttpMethod.Delete, $"/api/dashboard/delivery_agents/{fresh}", token, locale: locale);
        (deleted.Status, deleted.Body["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.OK, "success"), "an agent without orders is still deleted");
    }

    [Fact]
    public async Task C13_the_rate_title_list_searches_arabic_and_english_titles()
    {
        var token = await Admin();
        foreach (var (en, ar) in new[] { ("G04 Speedy", "سريع جي"), ("G04 Packing", "تغليف جي") })
        {
            (await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/rate_titles", token, new JsonObject
            {
                ["ar"] = new JsonObject { ["title"] = ar },
                ["en"] = new JsonObject { ["title"] = en },
            })).Status.Should().Be(HttpStatusCode.Created);
        }

        async Task<string[]> TitlesAsync(string query) =>
            (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/rate_titles" + query, token)).Body["data"]!.AsArray()
                .Select(t => t!["en"]!["title"]!.GetValue<string>()).ToArray();

        (await TitlesAsync("?keyword=Speedy")).Should().Equal("G04 Speedy");
        (await TitlesAsync("?keyword=" + Uri.EscapeDataString("تغليف"))).Should().Equal("G04 Packing");
        (await TitlesAsync("?keyword=G04")).Should().Equal("G04 Packing", "G04 Speedy");

        long total;
        await using (var db = api.CreateContext())
        {
            total = await db.RateTitles.LongCountAsync(Ct);
        }

        (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/rate_titles", token)).Body["meta"]!["total"]!.GetValue<long>().Should().Be(total, "no keyword lists every title");
    }
}
