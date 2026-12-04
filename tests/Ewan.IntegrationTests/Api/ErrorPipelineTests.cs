using System.Net;
using Ewan.API;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Ewan.IntegrationTests.Api;

/// <summary>
/// Spec S-008 through the real middleware pipeline: Laravel's router outcomes (404 / case-sensitive literals /
/// wrong verb 403 / plain OPTIONS 200), CORS on api/* responses and preflights, the invalid-override body.
/// </summary>
[Trait("Category", "S008")]
public sealed class ErrorPipelineTests(WebApplicationFactory<ApiAssemblyMarker> factory) : IClassFixture<WebApplicationFactory<ApiAssemblyMarker>>
{
    // PHP json_encode escapes every non-ASCII character as a lowercase backslash-u sequence.
    private static readonly string NotFoundBody = "{\"status\":\"fail\",\"message\":\"" + PhpEscape("الصفحة غير موجودة") + "\",\"data\":null}";

    private static string PhpEscape(string text) =>
        string.Concat(text.Select(c => c < 128 ? c.ToString() : "\\" + "u" + ((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public async Task Unknown_api_route_is_404_json_with_cors()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/client/no-such-route");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        (await BodyAsync(response)).Should().Be(NotFoundBody);
    }

    [Fact]
    public async Task Wrong_verb_on_a_known_path_is_403_page_not_found()
    {
        using var response = await SendAsync(HttpMethod.Post, "/health");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        response.Content.Headers.Contains("Allow").Should().BeFalse();
        (await BodyAsync(response)).Should().Be(NotFoundBody);
    }

    [Fact]
    public async Task Plain_options_on_a_known_path_is_200_with_allow()
    {
        using var response = await SendAsync(HttpMethod.Options, "/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.GetValues("Allow").Should().Equal("GET");
        (await BodyAsync(response)).Should().BeEmpty();
    }

    [Fact]
    public async Task Literal_segments_are_case_sensitive()
    {
        using var response = await SendAsync(HttpMethod.Get, "/HEALTH");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse("only api/* is CORS-enabled");
        (await BodyAsync(response)).Should().Be(NotFoundBody);
    }

    [Fact]
    public async Task Preflight_is_answered_before_routing()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/client/countries");
        request.Headers.Add("Origin", "https://admin.ewan.example");
        request.Headers.Add("Access-Control-Request-Method", "post");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Methods").Should().Equal("POST");
        response.Headers.GetValues("Access-Control-Allow-Headers").Should().Equal("authorization,content-type");
        response.Headers.GetValues("Access-Control-Max-Age").Should().Equal("0");
        string.Join(", ", response.Headers.GetValues("Vary")).Should().Be("Access-Control-Request-Method, Access-Control-Request-Headers");
    }

    [Fact]
    public async Task Invalid_method_override_is_bad_hostname_404()
    {
        using var content = new FormUrlEncodedContent([new("_method", "FOO BAR")]);

        using var response = await SendAsync(HttpMethod.Post, "/api/client/countries", content);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
        (await BodyAsync(response)).Should().Be("""{"message":"Bad hostname provided."}""");
    }

    [Fact]
    public async Task Head_gets_headers_without_a_body()
    {
        using var response = await SendAsync(HttpMethod.Head, "/api/client/no-such-route");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await BodyAsync(response)).Should().BeEmpty();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("Accept", "application/json");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static Task<string> BodyAsync(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
}
