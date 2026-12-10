using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.SideEffects;
using Ewan.Domain.Model;
using Ewan.Golden;
using Ewan.Infrastructure.Data;
using Ewan.Infrastructure.SideEffects;
using Ewan.Infrastructure.Storage;
using Ewan.IntegrationTests.Data;
using Microsoft.EntityFrameworkCore;

namespace Ewan.IntegrationTests.SideEffects;

/// <summary>Spec S-012 on the new schema (R-04 FR-003): settings reader, notification rows, FCM OAuth and failure paths.</summary>
[Trait("Category", "S012")]
[Trait("Category", "R04")]
public sealed class SideEffectDatabaseTests(NewSchemaFixture db) : IClassFixture<NewSchemaFixture>, IAsyncLifetime
{
    private long _client;
    private long _provider;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var context = db.CreateContext();
        await context.Settings.ExecuteDeleteAsync(ct);
        var client = new User { FullName = "Ahmed Client", PhoneCode = "966", Phone = Unique() };
        var provider = new User { AccountType = AccountTypes.Provider, FullName = "Shop", PhoneCode = "966", Phone = Unique() };
        context.Users.AddRange(client, provider);
        await context.SaveChangesAsync(ct);
        _client = client.Id;
        _provider = provider.Id;
        context.Devices.AddRange(
            new Device { UserId = client.Id, DeviceToken = "android-" + client.Id, Type = "android" },
            new Device { UserId = provider.Id, DeviceToken = "ios-" + provider.Id, Type = "ios" });
        context.Settings.AddRange(
            new Setting { Key = "use_sms_service", Value = "disable" },
            new Setting { Key = "project_name", Value = "Ewan" },
            new Setting { Key = "logo", Value = "logo.png", Type = "file" },
            new Setting { Key = "phones", Value = """["0500000000","0110000000"]""", Type = "json" });
        await context.SaveChangesAsync(ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Settings_follow_the_setting_helper()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var context = db.CreateContext();
        var settings = new LaravelSettings(context,
            new LocalPublicDisk(new LaravelStorageOptions { Root = Path.GetTempPath(), Driver = "public", AppUrl = "http://ewan.test" }));

        (await settings.GetAsync("use_sms_service", "http://h", ct)).Should().Be("disable");
        (await settings.GetAsync("no_such_key", "http://h", ct)).Should().Be(false);
        (await settings.GetAsync("project_name", "http://h", ct)).Should().Be("Ewan");
        (await settings.GetAsync("logo", "http://h", ct)).Should().Be("http://ewan.test/storage/images/setting/logo.png");
        (await settings.GetAsync("phone", "http://h", ct)).Should().Be("0500000000");
        (await settings.GetAsync("phones", "http://h", ct)).Should().Be("0500000000,0110000000");

        await Change(c => c.Settings.Where(x => x.Key == "project_name" || x.Key == "logo" || x.Key == "phones").ExecuteDeleteAsync(ct));
        (await settings.GetAsync("project_name", "http://h", ct)).Should().Be("Alamyia");
        (await settings.GetAsync("logo", "https://req.example/", ct)).Should().Be("https://req.example/dashboardAssets/images/icons/logo_sm.png");
        (await settings.GetAsync("phone", "http://h", ct)).Should().BeNull();

        await Change(c =>
        {
            c.Settings.Add(new Setting { Key = "phones", Value = "[5, 1.5, true, false, null]" });
            return c.SaveChangesAsync(ct);
        });
        (await settings.GetAsync("phones", "http://h", ct)).Should().Be("5,1.5,1,,");
        (await settings.GetAsync("phone", "http://h", ct)).Should().Be(5L);
        await Change(c => c.Settings.Where(x => x.Key == "phones").ExecuteUpdateAsync(u => u.SetProperty(x => x.Value, "\"x\""), ct));
        await FluentActions.Awaiting(() => settings.GetAsync("phones", "http://h", ct)).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => settings.GetAsync(null!, "r", ct)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => settings.GetAsync("k", null!, ct)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Notification_rows_are_laravels_database_channel_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var context = db.CreateContext())
        {
            await new NotificationWriter(context).WriteAsync(@"App\Notifications\ManagementNotification", (ulong)_client, """{"title":"t"}""", ct);
        }

        await using var read = db.CreateContext();
        var row = await read.Notifications.SingleAsync(n => n.UserId == _client, ct);
        row.Uuid.ToString().Should().MatchRegex("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$");
        row.Type.Should().Be(@"App\Notifications\ManagementNotification");
        row.Data.Should().Be("""{"title":"t"}""");
        row.ReadAt.Should().BeNull();
        row.CreatedAt.Should().Be(db.Clock.GetUtcNow().UtcDateTime, "stamped in UTC by the interceptor");

        var writer = new NotificationWriter(read);
        await FluentActions.Awaiting(() => writer.WriteAsync(null!, 1, "{}", ct)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => writer.WriteAsync("t", 1, null!, ct)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => writer.WriteAsync("t", ulong.MaxValue, "{}", ct)).Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Push_uses_the_oauth_token_and_counts_only_200s()
    {
        var ct = TestContext.Current.CancellationToken;
        var requests = new List<HttpRequestMessage>();
        var fcmStatus = HttpStatusCode.OK;
        var notifier = Notifier(request =>
        {
            requests.Add(request);
            return request.RequestUri!.Host == "oauth2.googleapis.com"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"ya29.test"}""") }
                : new HttpResponseMessage(fcmStatus);
        });

        (await notifier.PushAsync(null, null, [(ulong)_client, (ulong)_provider, ulong.MaxValue], null, ct)).Should().Be(2, "one Android and one iOS device; an id beyond the schema range is ignored");
        requests.Where(r => r.RequestUri!.Host == "fcm.googleapis.com").Should().OnlyContain(r => r.Headers.GetValues("Authorization").Single() == "Bearer ya29.test");

        fcmStatus = HttpStatusCode.Unauthorized;
        (await notifier.PushAsync("t", "b", [(ulong)_client], null, ct)).Should().Be(0);
        (await Notifier(r => r.RequestUri!.Host == "oauth2.googleapis.com" ? new HttpResponseMessage { Content = new StringContent("{}") } : new HttpResponseMessage()).PushAsync("t", "b", [(ulong)_client], null, ct))
            .Should().Be(0, "an OAuth answer without access_token (PHP's undefined array key) is not sent, never a failed request (S-055)");
        (await Notifier(r => r.RequestUri!.Host == "oauth2.googleapis.com" ? new HttpResponseMessage { Content = new StringContent("not json") } : new HttpResponseMessage()).PushAsync("t", "b", [(ulong)_client], null, ct))
            .Should().Be(0);
        (await Notifier(_ => throw new InvalidOperationException("no request expected"), "").PushAsync("t", "b", [(ulong)_client], null, ct))
            .Should().Be(0, "no Firebase credentials configured: nothing is sent and the caller carries on");
        (await Notifier(r => r.RequestUri!.Host == "oauth2.googleapis.com" ? new HttpResponseMessage { Content = new StringContent("""{"access_token":"x"}""") } : throw new HttpRequestException("down")).PushAsync("t", "b", [(ulong)_client], null, ct))
            .Should().Be(0, "a transport failure counts as not sent");
        (await notifier.PushAsync("t", "b", [999_999], null, ct)).Should().Be(0, "users without devices");
        await FluentActions.Awaiting(() => notifier.PushAsync("t", "b", null!, null, ct)).Should().ThrowAsync<ArgumentNullException>();
    }

    private static string Unique() => "5" + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    [Trait("Category", "Q06")]
    public async Task Q06_F119_a_push_carries_the_notification_keys_on_both_platforms()
    {
        var ct = TestContext.Current.CancellationToken;
        var sent = new List<JsonNode>();
        var notifier = Notifier(request =>
        {
            if (request.RequestUri!.Host == "oauth2.googleapis.com")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"ya29.test"}""") };
            }

            sent.Add(JsonNode.Parse(request.Content!.ReadAsStringAsync(ct).GetAwaiter().GetResult())!["message"]!);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        (await notifier.PushAsync("t", "b", [(ulong)_client, (ulong)_provider], PushData.Of("provider", "preparing", 42), ct)).Should().Be(2);
        sent.Select(m => m["data"]?.ToJsonString()).Should().Equal(
            """{"click_action":"FLUTTER_NOTIFICATION_CLICK","notify_type":"provider","notify_status":"preparing","notify_id":"42"}""",
            """{"notify_type":"provider","notify_status":"preparing","notify_id":"42"}""");

        // Without keys the message is Laravel's: Android carries click_action only, iOS no data.
        sent.Clear();
        (await notifier.PushAsync("t", "b", [(ulong)_client, (ulong)_provider], new Dictionary<string, string>(), ct)).Should().Be(2);
        sent.Select(m => m["data"]?.ToJsonString()).Should().Equal("""{"click_action":"FLUTTER_NOTIFICATION_CLICK"}""", null);
    }

    private FcmPushNotifier Notifier(Func<HttpRequestMessage, HttpResponseMessage> respond, string? credentials = null) =>
        new(db.CreateContext(), new FakeFactory(respond),
            new LaravelServicesOptions { FirebaseCredentials = credentials ?? SideEffectCapture.FakeFirebaseCredentials() }, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FcmPushNotifier>.Instance);

    private async Task Change(Func<AppDbContext, Task> change)
    {
        await using var context = db.CreateContext();
        await change(context);
    }

    private sealed class FakeFactory(Func<HttpRequestMessage, HttpResponseMessage> respond) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(respond));

        private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(respond(request));
        }
    }
}
