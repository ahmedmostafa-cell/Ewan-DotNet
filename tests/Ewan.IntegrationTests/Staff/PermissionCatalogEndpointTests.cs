using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Staff;

/// <summary>
/// S-032 behaviour the seed-agnostic goldens cannot reach: in-use deletes refused (decision 1), partial updates of
/// <c>key</c>/<c>icon</c>, side bar ordering of new rows, and the missing-row branches of every route.
/// </summary>
[Trait("Category", "S032")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class PermissionCatalogEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private static int _sequence = 700;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Next() => Interlocked.Increment(ref _sequence).ToString(CultureInfo.InvariantCulture);

    private static JsonObject Names(string en) => new() { ["ar"] = new JsonObject { ["name"] = "اسم " + en }, ["en"] = new JsonObject { ["name"] = en } };

    private async Task<string> SuperAdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        return body["data"]!["token"]!.GetValue<string>();
    }

    [Fact]
    public async Task Labels_keep_unsent_fields_go_last_in_the_side_bar_and_refuse_deletes_while_in_use()
    {
        var token = await SuperAdminAsync();
        var name = "Label " + Next();
        var body = Names(name);
        body["key"] = "k" + name;
        body["icon"] = "fa-x";
        (await api.PostAsync("/api/dashboard/permission_label", body, token)).Status.Should().Be(HttpStatusCode.OK);

        long id, used;
        await using (var db = api.CreateContext())
        {
            var label = await db.PermissionLabels.SingleAsync(l => l.Translations.Any(t => t.Name == name), Ct);
            label.Ordering.Should().Be(await db.PermissionLabels.MaxAsync(l => l.Ordering, Ct), "a new label goes last");
            id = label.Id;
            used = await db.PermissionCategories.Select(c => c.PermissionLabelId).FirstAsync(Ct);
        }

        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/permission_label/{id}", Names(name + " 2"), token)).Status.Should().Be(HttpStatusCode.OK);
        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/permission_label/{id}", token: token);
        (shown["data"]?["key"]?.GetValue<string>(), shown["data"]?["icon"]?.GetValue<string>()).Should().Be(("k" + name, "fa-x"), "unsent fields are kept: " + shown.ToJsonString());
        var cleared = Names(name);
        cleared["icon"] = null;
        (await api.SendAsync(HttpMethod.Patch, $"/api/dashboard/permission_label/{id}", cleared, token)).Status.Should().Be(HttpStatusCode.OK);
        (await api.SendAsync(HttpMethod.Get, $"/api/dashboard/permission_label/{id}", token: token)).Body["data"]!["icon"].Should().BeNull();

        var labels = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/permission_label", token: token)).Body;
        labels["meta"]!["per_page"]!.GetValue<int>().Should().Be(25);
        labels["data"]![0]!["id"]!.GetValue<long>().Should().Be(id, "newest first");
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/permission_label_not_paginated", token: token)).Body["data"]![0]!["id"]!.GetValue<long>().Should().Be(id);

        var (refused, refusedBody) = await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/permission_label/{used}", token: token);
        (refused, refusedBody["status"]!.GetValue<string>()).Should().Be((HttpStatusCode.UnprocessableEntity, "fail"), "decision 1: no cascade");
        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/permission_label/{id}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.PermissionLabels.AnyAsync(l => l.Id == used, Ct)).Should().BeTrue();
            (await db.PermissionLabels.AnyAsync(l => l.Id == id, Ct)).Should().BeFalse();
        }

        foreach (var (method, path) in new[] { (HttpMethod.Get, "999999"), (HttpMethod.Put, "999999"), (HttpMethod.Delete, "999999") })
        {
            (await api.SendAsync(method, "/api/dashboard/permission_label/" + path, method == HttpMethod.Put ? Names("Missing") : null, token)).Status
                .Should().Be(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task Categories_move_between_labels_list_their_permissions_and_refuse_deletes_while_in_use()
    {
        var token = await SuperAdminAsync();
        long[] labels;
        long used;
        await using (var db = api.CreateContext())
        {
            labels = await db.PermissionLabels.OrderBy(l => l.Id).Select(l => l.Id).Take(2).ToArrayAsync(Ct);
            used = await db.Permissions.Select(p => p.PermissionCategoryId).FirstAsync(Ct);
        }

        var name = "Category " + Next();
        var body = Names(name);
        body["permission_label_id"] = "abc";
        (await api.PostAsync("/api/dashboard/permission_category", body, token)).Body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("permission_label_id");
        body["permission_label_id"] = labels[0];
        body["key"] = "c" + name;
        body["icon"] = "fa-c";
        (await api.PostAsync("/api/dashboard/permission_category", body, token)).Status.Should().Be(HttpStatusCode.OK);

        long id;
        await using (var db = api.CreateContext())
        {
            var category = await db.PermissionCategories.SingleAsync(c => c.Translations.Any(t => t.Name == name), Ct);
            category.Ordering.Should().Be(await db.PermissionCategories.MaxAsync(c => c.Ordering, Ct));
            id = category.Id;
        }

        var moved = Names(name);
        moved["permission_label_id"] = labels[1];
        (await api.SendAsync(HttpMethod.Put, $"/api/dashboard/permission_category/{id}", moved, token)).Status.Should().Be(HttpStatusCode.OK);
        var (_, shown) = await api.SendAsync(HttpMethod.Get, $"/api/dashboard/permission_category/{id}", token: token);
        (shown["data"]!["permission_label"]!["id"]!.GetValue<long>(), shown["data"]!["key"]!.GetValue<string>(), shown["data"]!["icon"]!.GetValue<string>())
            .Should().Be((labels[1], "c" + name, "fa-c"), "unsent fields are kept");

        var all = (await api.SendAsync(HttpMethod.Get, "/api/dashboard/permission_category_not_paginated", token: token, locale: "ar")).Body["data"]!.AsArray();
        all[0]!["id"]!.GetValue<long>().Should().Be(id);
        all.Single(c => c!["id"]!.GetValue<long>() == used)!["permissions"]!.AsArray().Should().NotBeEmpty();
        all[0]!["permission_label"]!.GetValue<string>().Should().NotBeNullOrEmpty();
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/permission_category?page=1", token: token)).Body["meta"]!["per_page"]!.GetValue<int>().Should().Be(25);

        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/permission_category/{used}", token: token)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await api.SendAsync(HttpMethod.Delete, $"/api/dashboard/permission_category/{id}", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.PermissionCategories.AnyAsync(c => c.Id == used, Ct)).Should().BeTrue();
            (await db.PermissionCategories.AnyAsync(c => c.Id == id, Ct)).Should().BeFalse();
        }

        moved["permission_label_id"] = labels[0];
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Put, HttpMethod.Delete })
        {
            (await api.SendAsync(method, "/api/dashboard/permission_category/999999", method == HttpMethod.Put ? moved : null, token)).Status.Should().Be(HttpStatusCode.NotFound);
        }
    }
}
