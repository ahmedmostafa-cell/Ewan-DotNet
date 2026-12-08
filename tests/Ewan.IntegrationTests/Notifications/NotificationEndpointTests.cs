using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Identity;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.Notifications;

/// <summary>S-051: the client's and the provider's notifications — list (then all read), unread count, show (marks read), delete, delete all.</summary>
[Trait("Category", "S051")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class NotificationEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    private const string Password = "Secret12!";
    private const string Localised =
        "{\"sender_data\":\"{}\",\"notify_type\":\"management\",\"notify_id\":5,\"title\":{\"ar\":\"عنوان\",\"en\":\"Title\"},\"body\":{\"ar\":\"نص\",\"en\":\"Body\"},\"id\":\"data id\"}";

    private static int _sequence = 990;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A verified client (or a provider with a store) and its token.</summary>
    private async Task<(long Id, string Token)> AccountAsync(bool store)
    {
        var n = Interlocked.Increment(ref _sequence);
        var phone = "511" + n.ToString("D6", CultureInfo.InvariantCulture);
        long country;
        await using (var db = api.CreateContext())
        {
            var saudi = await db.Countries.FirstAsync(c => c.PhoneCode == "966", Ct);
            country = saudi.Id;
            db.Users.Add(new User
            {
                AccountType = store ? AccountTypes.Provider : AccountTypes.Client,
                FullName = "Notified " + phone,
                Email = "nt" + phone + "@ewan.test",
                PhoneCode = "966",
                Phone = phone,
                Password = LaravelPasswordHasher.Hash(Password),
                IsActive = true,
                PhoneVerifiedAt = DateTime.UtcNow,
                CountryId = saudi.Id,
                Locale = "en",
                Provider = store ? new Provider { StoreName = "Notified " + phone, PhoneCode = "966", Phone = phone, RegisterCompleteStep = 2, Lat = 24.7m, Lng = 46.6m } : null,
            });
            await db.SaveChangesAsync(Ct);
        }

        var (status, body) = await api.PostAsync(store ? "/api/provider/login" : "/api/client/login", new JsonObject
        {
            ["phone"] = phone,
            ["password"] = Password,
            ["country_id"] = country,
            ["device_token"] = "nt-" + phone,
            ["type"] = "android",
        });
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        await using var read = api.CreateContext();
        var id = await read.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync(Ct);
        await read.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(Ct);
        return (id, (body["data"]?["token"] ?? body["token"])!.GetValue<string>());
    }

    /// <summary>A stored notification of <paramref name="user"/>; its UUID text.</summary>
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

    private async Task<int> UnreadAsync(string token)
    {
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/notifications/unread_notifications_count", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        return body["data"]!["count"]!.GetValue<int>();
    }

    [Fact]
    public async Task The_list_pages_newest_first_and_then_marks_everything_read()
    {
        var (client, token) = await AccountAsync(false);
        var (other, _) = await AccountAsync(false);
        var otherUuid = await NotifyAsync(other, Localised);
        var start = DateTime.UtcNow.AddMinutes(-30);
        var read = await NotifyAsync(client, Localised, start, start.AddMinutes(1));
        for (var i = 1; i <= 21; i++)
        {
            await NotifyAsync(client, Localised, start.AddMinutes(i));
        }

        (await UnreadAsync(token)).Should().Be(21);
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/notifications", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body["meta"]!["per_page"]!.GetValue<int>().Should().Be(20);
        body["meta"]!["total"]!.GetValue<int>().Should().Be(22);
        var data = body["data"]!.AsArray();
        data.Should().HaveCount(20);
        var first = data[0]!;
        first.AsObject().Select(p => p.Key).Should().Equal(
            "id", "created_time", "created_at", "read_at", "is_readed", "sender_data", "notify_type", "notify_id", "title", "body", "order_id");
        Guid.TryParseExact(first["id"]!.GetValue<string>(), "D", out _).Should().BeTrue();
        first["created_time"]!.GetValue<string>().Should().Be("9 minutes ago");
        first["created_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{2}/\d{2}/\d{4}$");
        first["read_at"].Should().BeNull();
        first["is_readed"]!.GetValue<bool>().Should().BeFalse();
        first["title"]!.GetValue<string>().Should().Be("Title");
        first["body"]!.GetValue<string>().Should().Be("Body");
        first["order_id"]!.GetValue<int>().Should().Be(5);

        // Everything was marked read after the page was taken; page 2 shows it (the read one is the oldest).
        (await UnreadAsync(token)).Should().Be(0);
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/notifications?page=2", token: token, locale: "ar");
        status.Should().Be(HttpStatusCode.OK);
        data = body["data"]!.AsArray();
        data.Should().HaveCount(2);
        data[1]!["id"]!.GetValue<string>().Should().Be(read);
        data[1]!["read_at"]!.GetValue<string>().Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{6}Z$");
        data[1]!["is_readed"]!.GetValue<bool>().Should().BeTrue();
        data[1]!["title"]!.GetValue<string>().Should().Be("عنوان");
        await using (var db = api.CreateContext())
        {
            (await db.Notifications.CountAsync(n => n.UserId == other && n.ReadAt == null, Ct)).Should().Be(1);
        }

        // Delete one (own only), then all (own only).
        (await api.SendAsync(HttpMethod.Delete, "/api/client/notifications/" + otherUuid, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (status, body) = await api.SendAsync(HttpMethod.Delete, "/api/client/notifications/" + read, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        body["message"]!.GetValue<string>().Should().Be("deleted successfully");
        (await api.SendAsync(HttpMethod.Get, "/api/client/notifications/" + read, token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (status, body) = await api.SendAsync(HttpMethod.Delete, "/api/client/delete_all_notifications", token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("status", "message", "data");
        (status, body) = await api.SendAsync(HttpMethod.Get, "/api/client/notifications", token: token);
        body["data"]!.AsArray().Should().BeEmpty();
        await using (var db = api.CreateContext())
        {
            (await db.Notifications.CountAsync(n => n.UserId == other, Ct)).Should().Be(1);
        }

        (await api.SendAsync(HttpMethod.Get, "/api/client/notifications")).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Show_marks_read_and_prints_the_stored_data_as_Laravel()
    {
        var (provider, token) = await AccountAsync(true);
        var localised = await NotifyAsync(provider, Localised, DateTime.UtcNow.AddHours(-2));

        // Show marks an unread notification read and prints it read.
        var (status, body) = await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/" + localised, token: token);
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.AsObject().Select(p => p.Key).Should().Equal("data", "status", "message");
        body["data"]!["is_readed"]!.GetValue<bool>().Should().BeTrue();
        body["data"]!["read_at"]!.GetValue<string>().Should().EndWith("Z");
        body["data"]!["created_time"]!.GetValue<string>().Should().Be("2 hours ago");
        await using (var db = api.CreateContext())
        {
            var readAt = await db.Notifications.Where(n => n.Uuid == Guid.Parse(localised)).Select(n => n.ReadAt).SingleAsync(Ct);
            readAt.Should().NotBeNull();

            // A second show keeps the first read time.
            (status, _) = await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/" + localised, token: token);
            status.Should().Be(HttpStatusCode.OK);
            (await db.Notifications.AsNoTracking().Where(n => n.Uuid == Guid.Parse(localised)).Select(n => n.ReadAt).SingleAsync(Ct)).Should().Be(readAt);
        }

        // Data without localised title and body is printed as stored (no order_id).
        async Task<JsonNode> ShowAsync(string data, string locale = "en")
        {
            var uuid = await NotifyAsync(provider, data);
            var (code, answer) = await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/" + uuid, token: token, locale: locale);
            code.Should().Be(HttpStatusCode.OK, answer.ToJsonString());
            return answer["data"]!;
        }

        var plain = await ShowAsync("{\"notify_type\":\"admin\",\"title\":\"Hello\",\"body\":{\"en\":\"x\"},\"notify_id\":9}");
        plain["title"]!.GetValue<string>().Should().Be("Hello");
        plain["body"]!["en"]!.GetValue<string>().Should().Be("x");
        plain.AsObject().ContainsKey("order_id").Should().BeFalse();
        (await ShowAsync("{\"notify_type\":\"admin\"}")).AsObject().ContainsKey("order_id").Should().BeFalse();
        (await ShowAsync("{\"title\":{\"en\":\"t\"}}"))["title"]!["en"]!.GetValue<string>().Should().Be("t");
        (await ShowAsync("{\"title\":{\"en\":\"t\"},\"body\":\"b\"}"))["body"]!.GetValue<string>().Should().Be("b");

        // order_id: notify_id when truthy, else null; a stored order_id is replaced in place.
        (await ShowAsync("{\"title\":{\"en\":\"t\"},\"body\":{\"en\":\"b\"},\"notify_id\":0}"))["order_id"].Should().BeNull();
        var noNotify = await ShowAsync("{\"order_id\":3,\"title\":{\"en\":\"t\"},\"body\":{\"en\":\"b\"}}");
        noNotify["order_id"].Should().BeNull();
        noNotify.AsObject().Select(p => p.Key).Should().Equal("id", "created_time", "created_at", "read_at", "is_readed", "order_id", "title", "body");

        // A title without the request's locale fails, as PHP's undefined array key.
        var english = await NotifyAsync(provider, "{\"title\":{\"en\":\"t\"},\"body\":{\"en\":\"b\"}}");
        (await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/" + english, token: token, locale: "ar")).Status.Should().Be(HttpStatusCode.InternalServerError);

        // Keys: the UUID text only; the provider has no unread-count route (it is the show route).
        (await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/abc", token: token)).Status.Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/" + localised.Replace("-", "", StringComparison.Ordinal), token: token)).Status
            .Should().Be(HttpStatusCode.NotFound);
        (await api.SendAsync(HttpMethod.Get, "/api/provider/notifications/unread_notifications_count", token: token)).Status.Should().Be(HttpStatusCode.NotFound);

        // The provider's delete routes.
        (status, body) = await api.SendAsync(HttpMethod.Delete, "/api/provider/notifications/" + localised, token: token, locale: "ar");
        status.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        (await api.SendAsync(HttpMethod.Delete, "/api/provider/delete_all_notifications", token: token)).Status.Should().Be(HttpStatusCode.OK);
        await using (var db = api.CreateContext())
        {
            (await db.Notifications.CountAsync(n => n.UserId == provider, Ct)).Should().Be(0);
        }
    }
}
