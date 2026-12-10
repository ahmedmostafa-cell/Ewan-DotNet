using System.Net;
using System.Text.Json.Nodes;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Delivery;

/// <summary>F-01: delivery men for the admin dashboard — list, active list, show, store, update, delete, permissions.</summary>
[Trait("Category", "F01")]
[Collection(Infrastructure.SeededDatabaseGroup.Name)]
public sealed class DeliveryAgentEndpointTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    private const string Base = "/api/dashboard/delivery_agents";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_adds_reads_updates_and_deletes_a_delivery_man()
    {
        var token = await Admin();
        var created = await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Fahad F01", "579910001"));
        created.Status.Should().Be(HttpStatusCode.OK);
        created.Body["message"]!.GetValue<string>().Should().Be("added successfully");
        var data = created.Body["data"]!;
        data.AsObject().Select(p => p.Key).Should().Equal("id", "name", "phone_code", "phone", "is_active", "orders_count", "created_at");
        data["is_active"]!.GetValue<bool>().Should().BeTrue("a new delivery man is active unless told otherwise");
        data["orders_count"]!.GetValue<int>().Should().Be(0);
        data["phone_code"]!.GetValue<string>().Should().Be("966");
        var id = data["id"]!.GetValue<long>();

        (await api.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", token)).Body["data"]!["name"]!.GetValue<string>().Should().Be("Fahad F01");
        var updated = await api.SendJsonAsync(HttpMethod.Patch, $"{Base}/{id}", token, new JsonObject { ["is_active"] = 0 });
        updated.Body["message"]!.GetValue<string>().Should().Be("update successfully");
        updated.Body["data"]!["is_active"]!.GetValue<bool>().Should().BeFalse();
        updated.Body["data"]!["phone"]!.GetValue<string>().Should().Be("579910001", "absent fields stay as they were");
        var renamed = await api.SendJsonAsync(HttpMethod.Put, $"{Base}/{id}", token, new JsonObject { ["name"] = "Fahad Two", ["phone"] = "579910001" });
        renamed.Status.Should().Be(HttpStatusCode.OK, "his own phone is not a duplicate");
        renamed.Body["data"]!["name"]!.GetValue<string>().Should().Be("Fahad Two");

        (await api.SendJsonAsync(HttpMethod.Delete, $"{Base}/{id}", token)).Body["status"]!.GetValue<string>().Should().Be("success");
        (await api.SendJsonAsync(HttpMethod.Get, $"{Base}/{id}", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Patch, $"{Base}/{id}", token, new JsonObject { ["name"] = "Ghost" })).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Delete, $"{Base}/{id}", token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendJsonAsync(HttpMethod.Get, $"{Base}/abc", token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_list_pages_by_ten_filters_and_the_picker_lists_only_active_men()
    {
        var token = await Admin();
        var active = (await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Picker Active F01", "579920001"))).Body["data"]!;
        var idle = (await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Picker Idle F01", "579920002", active: "0"))).Body["data"]!;
        idle["is_active"]!.GetValue<bool>().Should().BeFalse();

        var page = await api.SendJsonAsync(HttpMethod.Get, Base, token);
        page.Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(10);
        page.Body["data"]![0]!["id"]!.GetValue<long>().Should().Be(idle["id"]!.GetValue<long>(), "newest first");

        var byName = (await api.SendJsonAsync(HttpMethod.Get, Base + "?keyword=Picker", token)).Body["data"]!.AsArray();
        byName.Select(a => a!["name"]!.GetValue<string>()).Should().BeEquivalentTo("Picker Active F01", "Picker Idle F01");
        (await api.SendJsonAsync(HttpMethod.Get, Base + "?keyword=579920002", token)).Body["data"]!.AsArray().Should().ContainSingle("phone matches");
        (await api.SendJsonAsync(HttpMethod.Get, Base + "?keyword=Picker&is_active=0", token)).Body["data"]!.AsArray()
            .Select(a => a!["name"]!.GetValue<string>()).Should().Equal("Picker Idle F01");
        (await api.SendJsonAsync(HttpMethod.Get, Base + "?keyword=Picker&is_active=1", token)).Body["data"]!.AsArray()
            .Select(a => a!["name"]!.GetValue<string>()).Should().Equal("Picker Active F01");
        (await api.SendJsonAsync(HttpMethod.Get, Base + "?keyword=Picker&is_active=x", token)).Body["data"]!.AsArray().Should().HaveCount(2, "an unknown flag does not filter");

        var picker = (await api.SendJsonAsync(HttpMethod.Get, "/api/dashboard/delivery_agents_without_pagination", token)).Body["data"]!.AsArray();
        picker.Should().NotBeEmpty();
        picker.Should().OnlyContain(a => a!["is_active"]!.GetValue<bool>());
        picker.Select(a => a!["name"]!.GetValue<string>()).Should().Contain("Picker Active F01").And.NotContain("Picker Idle F01").And.BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public async Task Store_validates_required_fields_the_country_digits_and_a_unique_phone()
    {
        var token = await Admin();
        var empty = await api.SendJsonAsync(HttpMethod.Post, Base, token, new JsonObject());
        empty.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        empty.Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("name", "phone_code", "phone");

        (await Errors(Agent("Short F01", "5799300"))).Should().Equal("phone"); // Saudi numbers have 9 digits
        (await Errors(Agent("Letters F01", "57993000x"))).Should().Equal("phone");
        (await Errors(Agent(new string('a', 256), "579930001"))).Should().Equal("name");
        (await Errors(Agent("Code F01", "579930001", code: "9661234"))).Should().Equal("phone_code");
        (await Errors(Agent("Flag F01", "579930001", active: "maybe"))).Should().Equal("is_active");
        var other = await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Egypt F01", "1012345678", code: "20"));
        other.Status.Should().Be(HttpStatusCode.OK, "Egypt's own digit rule applies to an Egyptian number");

        (await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("First F01", "579930002"))).Status.Should().Be(HttpStatusCode.OK);
        (await Errors(Agent("Second F01", "579930002"))).Should().Equal("phone");
        var second = (await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Third F01", "579930003"))).Body["data"]!["id"];
        (await api.SendJsonAsync(HttpMethod.Patch, $"{Base}/{second}", token, new JsonObject { ["phone"] = "579930002" })).Status
            .Should().Be(HttpStatusCode.UnprocessableEntity, "another man's phone is a duplicate on update too");

        async Task<IEnumerable<string>> Errors(JsonObject body) =>
            (await api.SendJsonAsync(HttpMethod.Post, Base, token, body)).Body["errors"]!.AsObject().Select(e => e.Key);
    }

    [Fact]
    public async Task A_delivery_man_with_history_cannot_be_deleted()
    {
        var token = await Admin();
        await using var db = api.CreateContext();
        var withOrders = (await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Courier F01", "579940002"))).Body["data"]!["id"]!.GetValue<long>();
        var assigned = await db.Orders.OrderByDescending(o => o.Id).FirstAsync(Ct);
        assigned.DeliveryAgentId = withOrders;
        await db.SaveChangesAsync(Ct);
        var refused = await api.SendJsonAsync(HttpMethod.Delete, $"{Base}/{withOrders}", token);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        refused.Body["status"]!.GetValue<string>().Should().Be("fail");
        (await api.SendJsonAsync(HttpMethod.Get, $"{Base}/{withOrders}", token)).Body["data"]!["orders_count"]!.GetValue<int>()
            .Should().Be(await db.Orders.CountAsync(o => o.DeliveryAgentId == withOrders, Ct));

        var collector = (await api.SendJsonAsync(HttpMethod.Post, Base, token, Agent("Collector F01", "579940001"))).Body["data"]!["id"]!.GetValue<long>();
        var order = await db.Orders.OrderBy(o => o.Id).FirstAsync(Ct);
        var staff = await db.Users.Where(u => u.Email == "accountant@ewan.test").Select(u => u.Id).FirstAsync(Ct);
        db.CashCollections.Add(new CashCollection
        {
            OrderId = order.Id,
            DeliveryAgentId = collector,
            ExpectedAmount = 10m,
            CollectedAmount = 10m,
            CollectedAt = DateTime.UtcNow,
            RecordedByUserId = staff,
        });
        await db.SaveChangesAsync(Ct);
        (await api.SendJsonAsync(HttpMethod.Delete, $"{Base}/{collector}", token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity, "cash he collected keeps its courier");
        (await db.DeliveryAgents.AnyAsync(a => a.Id == collector, Ct)).Should().BeTrue();
    }

    [Theory]
    [InlineData("POST", Base)]
    [InlineData("PUT", Base + "/1")]
    [InlineData("PATCH", Base + "/1")]
    [InlineData("DELETE", Base + "/1")]
    public async Task Changes_need_the_delivery_men_permission(string method, string path)
    {
        (await api.SendJsonAsync(new HttpMethod(method), path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(new HttpMethod(method), path, await Accountant())).Status.Should().Be(HttpStatusCode.Forbidden, "the accountant only reads delivery men");
        (await api.SendJsonAsync(new HttpMethod(method), path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Provider))).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Base)]
    [InlineData(Base + "/1")]
    [InlineData("/api/dashboard/delivery_agents_without_pagination")]
    public async Task Reads_are_open_to_the_accountant_and_closed_to_others(string path)
    {
        (await api.SendJsonAsync(HttpMethod.Get, path)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await api.SendJsonAsync(HttpMethod.Get, path, await Accountant())).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendJsonAsync(HttpMethod.Get, path, await api.TokenForAsync(u => u.AccountType == AccountTypes.Client))).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static JsonObject Agent(string name, string phone, string code = "966", string? active = null)
    {
        var body = new JsonObject { ["name"] = name, ["phone_code"] = code, ["phone"] = phone };
        if (active is not null)
        {
            body["is_active"] = active;
        }

        return body;
    }

    private Task<string> Admin() => api.TokenForAsync(u => u.Email == "superadmin@ewan.test");

    private Task<string> Accountant() => api.TokenForAsync(u => u.Email == "accountant@ewan.test");
}
