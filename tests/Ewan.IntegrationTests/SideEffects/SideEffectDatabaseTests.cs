using System.Net;
using System.Text;
using Dapper;
using Ewan.Golden;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.Infrastructure.SideEffects;
using Ewan.Infrastructure.Storage;
using Ewan.IntegrationTests.Infrastructure;

namespace Ewan.IntegrationTests.SideEffects;

/// <summary>Spec S-012 on the seeded schema: settings reader, notification rows, FCM OAuth and failure paths.</summary>
[Trait("Category", "S012")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class SideEffectDatabaseTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() =>
        await SharedMySql.ResetAsync(db.ConnectionString.Value, SeedLoader.Read(RepoRoot.File("tests", "Ewan.ContractTests", "Seeds"), "full"));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Settings_follow_the_setting_helper()
    {
        var ct = TestContext.Current.CancellationToken;
        var settings = new LaravelSettings(new EwanConnectionFactory(db.ConnectionString),
            new LocalPublicDisk(new LaravelStorageOptions { Root = Path.GetTempPath(), Driver = "public", AppUrl = "http://ewan.test" }));

        (await settings.GetAsync("use_sms_service", "http://h", ct)).Should().Be("disable");
        (await settings.GetAsync("no_such_key", "http://h", ct)).Should().Be(false);
        (await settings.GetAsync("project_name", "http://h", ct)).Should().Be("Ewan");
        (await settings.GetAsync("logo", "http://h", ct)).Should().Be("http://ewan.test/storage/images/setting/logo.png");
        (await settings.GetAsync("phone", "http://h", ct)).Should().Be("0500000000");
        (await settings.GetAsync("phones", "http://h", ct)).Should().Be("0500000000,0110000000");

        await Execute("DELETE FROM settings WHERE `key` IN ('project_name', 'logo', 'phones')");
        (await settings.GetAsync("project_name", "http://h", ct)).Should().Be("Alamyia");
        (await settings.GetAsync("logo", "https://req.example/", ct)).Should().Be("https://req.example/dashboardAssets/images/icons/logo_sm.png");
        (await settings.GetAsync("phone", "http://h", ct)).Should().BeNull();

        await Execute("INSERT INTO settings (`key`, value) VALUES ('phones', '[5, 1.5, true, false, null]')");
        (await settings.GetAsync("phones", "http://h", ct)).Should().Be("5,1.5,1,,");
        (await settings.GetAsync("phone", "http://h", ct)).Should().Be(5L);
        await Execute("UPDATE settings SET value = '\"x\"' WHERE `key` = 'phones'");
        await FluentActions.Awaiting(() => settings.GetAsync("phones", "http://h", ct)).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => settings.GetAsync(null!, "r", ct)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => settings.GetAsync("k", null!, ct)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Notification_rows_are_laravels_database_channel_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        var writer = new NotificationWriter(new EwanConnectionFactory(db.ConnectionString), new FixedTime(DateTimeOffset.Parse("2026-12-04T12:30:45.789Z", System.Globalization.CultureInfo.InvariantCulture)));

        await writer.WriteAsync(@"App\Notifications\ManagementNotification", 3, """{"title":"t"}""", ct);

        await using var connection = await new EwanConnectionFactory(db.ConnectionString).OpenAsync(ct);
        var row = await connection.QuerySingleAsync("SELECT id, type, notifiable_type, notifiable_id, data, read_at, DATE_FORMAT(created_at, '%Y-%m-%d %H:%i:%s') AS created FROM notifications WHERE notifiable_id = 3 AND data = '{\"title\":\"t\"}'");
        ((string)row.id).Should().MatchRegex("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$");
        ((string)row.notifiable_type).Should().Be(@"App\Models\User");
        ((string)row.created).Should().Be("2026-12-04 15:30:45", "Asia/Riyadh, whole seconds");
        ((object?)row.read_at).Should().BeNull();
        await FluentActions.Awaiting(() => writer.WriteAsync(null!, 1, "{}", ct)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => writer.WriteAsync("t", 1, null!, ct)).Should().ThrowAsync<ArgumentNullException>();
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

        (await notifier.PushAsync(null, null, [3, 5], ct)).Should().Be(2);
        requests.Where(r => r.RequestUri!.Host == "fcm.googleapis.com").Should().OnlyContain(r => r.Headers.GetValues("Authorization").Single() == "Bearer ya29.test");

        fcmStatus = HttpStatusCode.Unauthorized;
        (await notifier.PushAsync("t", "b", [3], ct)).Should().Be(0);
        await FluentActions.Awaiting(() => Notifier(r => r.RequestUri!.Host == "oauth2.googleapis.com" ? new HttpResponseMessage { Content = new StringContent("{}") } : new HttpResponseMessage()).PushAsync("t", "b", [3], ct))
            .Should().ThrowAsync<InvalidOperationException>("an OAuth answer without access_token is PHP's undefined array key");
        await FluentActions.Awaiting(() => Notifier(r => r.RequestUri!.Host == "oauth2.googleapis.com" ? new HttpResponseMessage { Content = new StringContent("not json") } : new HttpResponseMessage()).PushAsync("t", "b", [3], ct))
            .Should().ThrowAsync<InvalidOperationException>();
        (await Notifier(r => r.RequestUri!.Host == "oauth2.googleapis.com" ? new HttpResponseMessage { Content = new StringContent("""{"access_token":"x"}""") } : throw new HttpRequestException("down")).PushAsync("t", "b", [3], ct))
            .Should().Be(0, "a transport failure counts as not sent");
        (await notifier.PushAsync("t", "b", [999], ct)).Should().Be(0, "users without devices");
        await FluentActions.Awaiting(() => notifier.PushAsync("t", "b", null!, ct)).Should().ThrowAsync<ArgumentNullException>();
    }

    private FcmPushNotifier Notifier(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new EwanConnectionFactory(db.ConnectionString), new FakeFactory(respond),
            new LaravelServicesOptions { FirebaseCredentials = SideEffectCapture.FakeFirebaseCredentials() }, TimeProvider.System);

    private async Task Execute(string sql)
    {
        await using var connection = await new EwanConnectionFactory(db.ConnectionString).OpenAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync(sql);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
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
