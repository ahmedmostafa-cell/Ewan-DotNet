using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Features.Help;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Help;

/// <summary>S-020 behaviour: app help pages, contact messages, dashboard settings.</summary>
[Trait("Category", "S020")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class HelpEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("client", "about", "about")]
    [InlineData("client", "terms", "terms")]
    [InlineData("client", "policy", "privacy")]
    [InlineData("provider", "about", "about")]
    [InlineData("provider", "terms", "terms")]
    [InlineData("provider", "policy", "privacy")]
    public async Task Help_pages_list_one_kind_by_ordering(string app, string page, string type)
    {
        List<long> expected;
        await using (var db = api.CreateContext())
        {
            if (!await db.ContentBlocks.AnyAsync(b => b.Type == type && b.Ordering == -1, Ct))
            {
                // a newer block that sorts first: ordering, not id, decides
                db.ContentBlocks.Add(new ContentBlock { Type = type, Ordering = -1 });
                await db.SaveChangesAsync(Ct);
            }

            expected = await db.ContentBlocks.Where(b => b.Type == type).OrderBy(b => b.Ordering).ThenBy(b => b.Id).Select(b => b.Id).ToListAsync(Ct);
        }

        var list = await api.SendJsonAsync(HttpMethod.Get, $"/api/{app}/{page}");

        list.Body["data"]!.AsArray().Select(b => b!["id"]!.GetValue<long>()).Should().Equal(expected);
        list.Body["data"]![0]!.AsObject().Select(p => p.Key).Should().Equal("id", "title", "desc", "image", "created_at");
        list.Body["data"]![1]!["image"]!.GetValue<string>().Should().Contain($"/storage/images/").And.EndWith("-en.jpg");
    }

    [Fact]
    public async Task Contact_info_and_return_policy_read_settings_as_strings()
    {
        await using (var db = api.CreateContext())
        {
            await db.Settings.Where(s => s.Key == "facebook" || s.Key == "return_policy_ar" || s.Key == "return_policy_en").ExecuteDeleteAsync(Ct);
            db.Settings.AddRange(new Setting { Key = "facebook", Value = "https://facebook.com/ewan" }, new Setting { Key = "return_policy_ar", Value = "سياسة" });
            await db.SaveChangesAsync(Ct);
        }

        var info = (await api.SendJsonAsync(HttpMethod.Get, "/api/client/contact")).Body["data"]!;
        info["social"]!["facebook"]!.GetValue<string>().Should().Be("https://facebook.com/ewan");
        info["social"]!["tik_tok"]!.GetValue<string>().Should().BeEmpty("a missing setting is false → \"\"");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/provider/contact")).Body["data"]!.ToJsonString().Should().Be(info.ToJsonString());
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/return_policy", locale: "ar")).Body["data"]!["return_policy"]!.GetValue<string>().Should().Be("سياسة");
        (await api.SendJsonAsync(HttpMethod.Get, "/api/client/return_policy")).Body["data"]!["return_policy"]!.GetValue<string>().Should().BeEmpty();
    }

    [Fact]
    public async Task Contact_messages_normalise_the_phone_and_take_the_users_id()
    {
        var client = await api.TokenForAsync(u => u.AccountType == AccountTypes.Client);
        var sent = await api.SendJsonAsync(HttpMethod.Post, "/api/client/contact", client, new JsonObject
        {
            ["full_name"] = "Ahmed Test",
            ["phone_code"] = "966",
            ["phone"] = "0٥٠٠٠٠٠٠٠١٢",
            ["content"] = "Where is my order?",
            ["user_id"] = 1,
        });

        sent.Body["message"]!.GetValue<string>().Should().Be("Send successfully");
        await using var db = api.CreateContext();
        var contact = await db.Contacts.OrderByDescending(c => c.Id).FirstAsync(Ct);
        contact.Phone.Should().Be("5000000012");
        contact.PhoneCode.Should().Be("966");
        contact.Message.Should().Be("Where is my order?");
        contact.UserId.Should().NotBe(1, "the token's user replaces any user_id sent");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/provider/contact", json: new JsonObject { ["content"] = "Hi there" })).Status.Should().Be(HttpStatusCode.OK, "provider fields are optional");
        (await api.SendJsonAsync(HttpMethod.Post, "/api/client/contact", json: new JsonObject { ["content"] = "Hi there" })).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public void Mobile_numbers_are_filtered_like_laravel()
    {
        HelpHandlers.FilterMobileNumber("۰۵۱۲").Should().Be("512");
        HelpHandlers.FilterMobileNumber("512").Should().Be("512");
        HelpHandlers.FilterMobileNumber("00512").Should().Be("0512", "only one leading zero is dropped");
        HelpHandlers.FilterMobileNumber("٪5ۺ").Should().Be("٪5ۺ", "only the two digit blocks are converted");
        var overlay = new ValidationOverrides(new Ewan.API.Compat.Input.LaravelValidationData(new Ewan.API.Compat.Input.LaravelInput(
            Ewan.API.Compat.Input.PhpFormParser.Parse([new("tags[]", "a"), new("name", "x")]))), new Dictionary<string, object?> { ["name"] = "y" });
        overlay.Value("name").Should().Be("y");
        overlay.Has("missing").Should().BeFalse();
        overlay.Expand("tags.*").Should().Equal("tags.0");
    }

    [Fact]
    public async Task Settings_page_and_store_answer_the_previous_settings_refreshed()
    {
        var token = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
        var page = await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/settings", token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(25);
        await using (var db = api.CreateContext())
        {
            await db.Settings.Where(s => s.Key == "snapchat").ExecuteDeleteAsync(Ct);
        }

        var saved = await api.SendJsonAsync(HttpMethod.Post, "/api/dashboard/settings", token, new JsonObject
        {
            ["app_percentage"] = 9,
            ["allowed_days_for_return"] = "3",
            ["min_provider_wallet"] = -5,
            ["snapchat"] = "https://snapchat.com/ewan",
            ["lat"] = 24.5,
            ["youtube"] = null,
        });

        saved.Body["message"]!.GetValue<string>().Should().Be("Data saved successfully", "Q-03 (F404): Laravel printed the raw key app/driver.auth.personal_info_added_successfully");
        var data = saved.Body["data"]!.AsArray();
        data.Single(s => s!["key"]!.GetValue<string>() == "app_percentage")!["value"]!.GetValue<string>().Should().Be("9");
        data.Should().NotContain(s => s!["key"]!.GetValue<string>() == "snapchat", "settings created by this request are not listed");
        await using var check = api.CreateContext();
        (await check.Settings.SingleAsync(s => s.Key == "snapchat", Ct)).Value.Should().Be("https://snapchat.com/ewan");
        (await check.Settings.SingleAsync(s => s.Key == "lat", Ct)).Value.Should().Be("24.5");
        (await check.Settings.SingleAsync(s => s.Key == "youtube", Ct)).Value.Should().BeNull("an explicit null is stored as null");
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Settings_need_staff_with_the_settings_permission(string method)
    {
        (await api.SendJsonAsync(new HttpMethod(method), "/api/dashboard/settings")).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), "/api/dashboard/settings", await api.TokenForAsync(u => u.Email == "accountant@ewan.test"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await api.SendJsonAsync(new HttpMethod(method), "/api/dashboard/settings", await api.TokenForAsync(u => u.AccountType == AccountTypes.Provider))).Status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
    }
}
