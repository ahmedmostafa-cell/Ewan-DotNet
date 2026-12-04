using System.Net;
using System.Text;
using Ewan.Golden;
using Ewan.Infrastructure.SideEffects;

namespace Ewan.UnitTests.SideEffects;

/// <summary>Spec S-012: capture harness, OAuth and failure paths of the FCM and OurSMS services.</summary>
[Trait("Category", "S012")]
public sealed class SideEffectServiceTests
{
    [Fact]
    public async Task Capture_records_business_calls_fails_oauth_and_refuses_other_hosts()
    {
        var capture = new SideEffectCapture();
        using var client = new HttpClient(capture.CreateHandler());

        using var response = await client.PostAsync(new Uri("http://api.oursms.com/api-a/msgs"), new StringContent("a=b"), TestContext.Current.CancellationToken);
        await client.PostAsync(new Uri("https://fcm.googleapis.com/v1/x"), new StringContent("""{"k":1}"""), TestContext.Current.CancellationToken);
        await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://fcm.googleapis.com/empty"), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var effects = capture.Drain();
        effects.Select(e => (e.Host, e.Path, e.TextBody)).Should().Equal(("api.oursms.com", "/api-a/msgs", "a=b"), ("fcm.googleapis.com", "/v1/x", null), ("fcm.googleapis.com", "/empty", ""));
        effects[1].Body!["k"]!.GetValue<int>().Should().Be(1);
        capture.Drain().Should().BeEmpty();
        await FluentActions.Awaiting(() => client.GetAsync(new Uri("https://oauth2.googleapis.com/token"), TestContext.Current.CancellationToken)).Should().ThrowAsync<HttpRequestException>();
        await FluentActions.Awaiting(() => client.GetAsync(new Uri("https://example.com/"), TestContext.Current.CancellationToken)).Should().ThrowAsync<HttpRequestException>();
        await FluentActions.Awaiting(() => capture.HandleAsync(new HttpRequestMessage(), CancellationToken.None)).Should().ThrowAsync<HttpRequestException>();
        Encoding.UTF8.GetString(Convert.FromBase64String(SideEffectCapture.FakeFirebaseCredentials())).Should().Contain("private_key");
    }

    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Sms_throws_on_anything_but_200(HttpStatusCode status)
    {
        var sender = new OurSmsSender(new FakeFactory(_ => new HttpResponseMessage(status)), new LaravelServicesOptions { SmsToken = "t" });

        await FluentActions.Awaiting(() => sender.SendAsync("5", "m", CancellationToken.None)).Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task Sms_needs_a_configured_token_and_encodes_like_http_build_query()
    {
        await FluentActions.Awaiting(() => new OurSmsSender(new FakeFactory(_ => new HttpResponseMessage()), new LaravelServicesOptions()).SendAsync("5", "m", CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => new OurSmsSender(new FakeFactory(_ => new HttpResponseMessage()), new LaravelServicesOptions { SmsToken = "t" }).SendAsync(null!, "m", CancellationToken.None))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => new OurSmsSender(new FakeFactory(_ => new HttpResponseMessage()), new LaravelServicesOptions { SmsToken = "t" }).SendAsync("5", null!, CancellationToken.None))
            .Should().ThrowAsync<ArgumentNullException>();
        OurSmsSender.UrlEncode("a b~*-_.é").Should().Be("a+b%7E%2A-_.%C3%A9");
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
