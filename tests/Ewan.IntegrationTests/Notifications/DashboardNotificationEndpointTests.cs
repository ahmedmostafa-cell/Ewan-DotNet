using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.Infrastructure.Seeding;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Notifications;

/// <summary>S-052: the dashboard's notifications — own list and unread count, broadcast, own notifications show / read / delete (Q-02).</summary>
[Trait("Category", "S052")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class DashboardNotificationEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string Management =
        "{\"sender_data\":\"{\\\"phone\\\":\\\"5\\\",\\\"full_name\\\":\\\"Sender\\\"}\",\"notify_type\":\"order\",\"notify_id\":7,\"title\":{\"ar\":\"عنوان\",\"en\":\"Title\"},\"body\":{\"ar\":\"نص\",\"en\":\"Body\"}}";

    private static int _sequence = 990;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(long Id, string Token)> AdminAsync()
    {
        var (_, body) = await api.PostAsync("/api/dashboard/login", new JsonObject { ["email"] = "superadmin@ewan.test", ["password"] = SimulationSeeder.DemoPassword });
        await using var db = api.CreateContext();
        var id = await db.Users.Where(u => u.Email == "superadmin@ewan.test").Select(u => u.Id).SingleAsync(Ct);
        return (id, body["data"]!["token"]!.GetValue<string>());
    }

    /// <summary>A client or provider account (no login).</summary>
    private async Task<long> UserAsync(string type)
    {
        var n = Interlocked.Increment(ref _sequence);
        var phone = "510" + n.ToString("D6", CultureInfo.InvariantCulture);
        await using var db = api.CreateContext();
        var user = new User
        {
            AccountType = type,
            FullName = "Broadcast " + phone,
            Email = "bc" + phone + "@ewan.test",
            PhoneCode = "966",
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(Password),
            IsActive = true,
            Locale = "en",
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    }

    private async Task<string> NotifyAsync(long user, string data, DateTime? createdAt = null, DateTime? readAt = null)
    {
        await using var db = api.CreateContext();
        var row = new Notification
        {
            Uuid = Guid.NewGuid(),
            UserId = user,
            Type = @"App\Notifications\ManagementNotification",
            Data = data,
            ReadAt = readAt,
            CreatedAt = createdAt ?? DateTime.UtcNow,
        };
        db.Notifications.Add(row);
        await db.SaveChangesAsync(Ct);
        return row.Uuid.ToString("D");
    }

    [Fact]
    public async Task The_staff_list_filters_by_read_state_and_counts_the_page_unread()
    {
        var (admin, token) = await AdminAsync();
        await using (var db = api.CreateContext())
        {
            await db.Notifications.Where(n => n.UserId == admin).ExecuteDeleteAsync(Ct);
        }

        var start = DateTime.UtcNow.AddHours(-3);
        var read = await NotifyAsync(admin, Management, start, start.AddMinutes(5));
        for (var i = 1; i <= 21; i++)
        {
            await NotifyAsync(admin, Management, start.AddMinutes(i));
        }

        var withoutSender = await NotifyAsync(admin, "{\"title\":{\"en\":\"T\",\"ar\":\"ع\"},\"body\":{\"en\":\"B\",\"ar\":\"ب\"}}", DateTime.UtcNow.AddMinutes(-1));

        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/unread-notification-count", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        body["data"]!["unread"]!.GetValue<int>().Should().Be(22);

        // All, newest first, 20 a page; unread_count is the page's.
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["meta"]!["total"]!.GetValue<int>().Should().Be(23);
        body["unread_count"]!.GetValue<int>().Should().Be(20);
        var data = body["data"]!.AsArray();
        data[0]!["id"]!.GetValue<string>().Should().Be(withoutSender);
        data[0]!.AsObject().Select(p => p.Key).Should().Equal("id", "created_time", "created_at", "read_at", "is_readed", "title", "body", "sender_data");
        data[0]!["sender_data"].Should().BeNull();
        var second = data[1]!;
        second.AsObject().Select(p => p.Key).Should().Equal("id", "created_time", "created_at", "read_at", "is_readed", "sender_data", "notify_type", "notify_id", "title", "body");
        second["sender_data"]!["full_name"]!.GetValue<string>().Should().Be("Sender");
        second["title"]!.GetValue<string>().Should().Be("Title");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications?page=2", token: token);
        body["unread_count"]!.GetValue<int>().Should().Be(2);

        // The listing does not mark anything read (unlike the client's).
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/unread-notification-count", token: token)).Body["data"]!["unread"]!.GetValue<int>().Should().Be(22);

        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications?type=read", token: token, locale: "ar");
        body["data"]!.AsArray().Select(d => d!["id"]!.GetValue<string>()).Should().Equal(read);
        body["data"]![0]!["title"]!.GetValue<string>().Should().Be("عنوان");
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications?type=unread", token: token)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(22);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications?type=other", token: token)).Body["meta"]!["total"]!.GetValue<int>().Should().Be(23);

        // Staff only.
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications")).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_broadcast_reaches_the_chosen_audience_and_staff_notifications_are_shown_read_and_deleted()
    {
        var (admin, token) = await AdminAsync();

        // Pushes go to devices; tests have no Firebase credentials.
        await using (var db = api.CreateContext())
        {
            await db.Devices.ExecuteDeleteAsync(Ct);
        }

        // Validation.
        var (status, body) = await api.PostAsync("/api/dashboard/notifications", new JsonObject(), token);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("type", "title", "body");
        (status, body) = await api.PostAsync("/api/dashboard/notifications", new JsonObject { ["type"] = "user", ["title"] = "ab", ["body"] = "Hello all" }, token);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("user_ids", "title");
        (status, body) = await api.PostAsync("/api/dashboard/notifications",
            new JsonObject { ["type"] = "user", ["user_ids"] = new JsonArray(99999999), ["title"] = "Hello", ["body"] = "Hello all" }, token);
        body["errors"]!.AsObject().Select(e => e.Key).Should().Equal("user_ids.0");

        // Chosen users: a deleted one passes validation and is skipped.
        var chosen = await UserAsync(AccountTypes.Client);
        var deleted = await UserAsync(AccountTypes.Provider);
        await using (var db = api.CreateContext())
        {
            await db.Users.Where(u => u.Id == deleted).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTime.UtcNow), Ct);
        }

        (status, body) = await api.PostAsync("/api/dashboard/notifications",
            new JsonObject { ["type"] = "user", ["user_ids"] = new JsonArray(chosen, deleted), ["title"] = "Sale today", ["body"] = "Everything 10% off" }, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        await using (var db = api.CreateContext())
        {
            var sent = await db.Notifications.Where(n => n.Data.Contains("Sale today")).ToListAsync(Ct);
            sent.Select(n => n.UserId).Should().Equal(chosen);
            sent[0].Type.Should().Be(@"App\Notifications\ManagementNotification");
            sent[0].Data.Should().StartWith("{\"sender_data\":\"{\\\"phone\\\":").And.Contain("\"notify_type\":\"management\",\"title\":{\"en\":\"Sale today\",\"ar\":\"Sale today\"}");
        }

        // Audiences: providers, clients, everyone but staff.
        foreach (var (type, title) in new[] { ("provider", "Provider news"), ("client", "Client news"), ("all", "Everyone news") })
        {
            (status, body) = await api.PostAsync("/api/dashboard/notifications", new JsonObject { ["type"] = type, ["title"] = title, ["body"] = "Read this" }, token, "ar");
            status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        }

        await using (var db = api.CreateContext())
        {
            async Task<List<string>> TypesAsync(string title) => await db.Notifications.Where(n => n.Data.Contains(title))
                .Join(db.Users, n => n.UserId, u => u.Id, (n, u) => u.AccountType).Distinct().ToListAsync(Ct);
            (await TypesAsync("Provider news")).Should().Equal(AccountTypes.Provider);
            (await TypesAsync("Client news")).Should().Equal(AccountTypes.Client);
            (await TypesAsync("Everyone news")).Should().BeEquivalentTo([AccountTypes.Client, AccountTypes.Provider]);
            (await db.Notifications.CountAsync(n => n.Data.Contains("Everyone news"), Ct)).Should().Be(await db.Users.CountAsync(u => u.AccountType != AccountTypes.Staff, Ct));
        }

        // Show: the caller's own notification, marked read; another staff member's (Q-02, QC F311) or a client's is 404.
        long otherStaff;
        await using (var db = api.CreateContext())
        {
            otherStaff = await db.Users.Where(u => u.AccountType == AccountTypes.Staff && u.Id != admin).Select(u => u.Id).FirstAsync(Ct);
        }

        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications/" + await NotifyAsync(otherStaff, Management), token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        var staffNote = await NotifyAsync(admin, Management);
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications/" + staffNote, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        body["data"]!["is_readed"]!.GetValue<bool>().Should().BeTrue();
        var clientNote = await NotifyAsync(chosen, Management);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications/" + clientNote, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, "/api/dashboard/notifications/abc", token: token)).Status.Should().Be(HttpStatusCode.NotFound);

        // read_notification: staff notifications only; keeps the first read time.
        var unread = await NotifyAsync(admin, Management);
        (status, body) = await api.PostAsync("/api/dashboard/" + unread + "/read_notification", null, token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        await using (var db = api.CreateContext())
        {
            (await db.Notifications.Where(n => n.Uuid == Guid.Parse(unread)).Select(n => n.ReadAt).SingleAsync(Ct)).Should().NotBeNull();
            (await db.Notifications.Where(n => n.Uuid == Guid.Parse(clientNote)).Select(n => n.ReadAt).SingleAsync(Ct)).Should().BeNull();
        }

        (await api.PostAsync("/api/dashboard/" + clientNote + "/read_notification", null, token)).Status.Should().Be(HttpStatusCode.NotFound);

        // Delete.
        (status, body) = await api.SendAsync(HttpMethod.Delete, "/api/dashboard/notifications/" + staffNote, token: token, locale: "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("status", "data", "messages");
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/notifications/" + staffNote, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Delete, "/api/dashboard/notifications/" + clientNote, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_staff_can_broadcast()
    {
        // Laravel let any token broadcast to everyone; the dashboard routes are staff-only here (R-03).
        var phone = "510" + Interlocked.Increment(ref _sequence).ToString("D6", CultureInfo.InvariantCulture);
        await using (var db = api.CreateContext())
        {
            db.Users.Add(new User
            {
                FullName = "Not staff",
                Email = "ns" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                Locale = "en",
            });
            await db.SaveChangesAsync(Ct);
        }

        var (_, login) = await api.PostAsync("/api/client/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = 1,
            ["device_token"] = "ns-" + phone,
            ["type"] = "android",
        });
        var client = login["data"]!["token"]!.GetValue<string>();
        var before = await CountNotificationsAsync();

        var (status, _) = await api.PostAsync("/api/dashboard/notifications", new JsonObject { ["type"] = "all", ["title"] = "Hello", ["body"] = "Hello all" }, client);

        status.Should().Be(HttpStatusCode.Unauthorized, "Q-05 (F305): an account the dashboard does not serve is told it is signed out");
        (await CountNotificationsAsync()).Should().Be(before);
    }

    private async Task<int> CountNotificationsAsync()
    {
        await using var db = api.CreateContext();
        return await db.Notifications.CountAsync(Ct);
    }
}
