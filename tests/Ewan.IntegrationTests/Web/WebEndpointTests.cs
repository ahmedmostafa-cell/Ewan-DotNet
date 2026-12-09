using System.Net;
using Ewan.IntegrationTests.Auth;
using Ewan.IntegrationTests.Infrastructure;

namespace Ewan.IntegrationTests.Web;

/// <summary>S-054: Laravel's web routes — <c>/test</c> kept, the retired Blade admin routes answer "page not found".</summary>
[Trait("Category", "S054")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class WebEndpointTests(ClientAuthFixture api) : IClassFixture<ClientAuthFixture>
{
    public static TheoryData<string, string> Retired => new()
    {
        { "GET", "/" },
        { "GET", "/dashboard/login" },
        { "POST", "/dashboard/login" },
        { "GET", "/activate/abc" },
        { "POST", "/setPassword" },
        { "GET", "/password/reset" },
        { "POST", "/password/email" },
        { "GET", "/password/reset/some-token" },
        { "POST", "/password/reset" },
        { "POST", "/logout" },
        { "GET", "/broadcasting/auth" },
        { "POST", "/broadcasting/auth" },
    };

    [Fact]
    public async Task Test_answers_true_as_html_like_laravel()
    {
        using var client = api.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/test", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.ToString().Should().Be("text/html; charset=UTF-8");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("true");
    }

    [Theory]
    [MemberData(nameof(Retired))]
    public async Task A_retired_web_route_answers_page_not_found(string method, string path)
    {
        var (status, body) = await api.SendAsync(new HttpMethod(method), path);

        status.Should().Be(HttpStatusCode.NotFound);
        body.AsObject().Select(p => p.Key).Should().Equal("status", "message", "data");
        body["status"]!.GetValue<string>().Should().Be("fail");
        body["message"]!.GetValue<string>().Should().Be("Page not found", "Q-03 (F503): English request, English text (Laravel answered Arabic in every language)");
        body["data"].Should().BeNull();
    }
}
