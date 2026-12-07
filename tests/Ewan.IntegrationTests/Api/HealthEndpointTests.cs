using System.Net;
using Ewan.API;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Ewan.IntegrationTests.Api;

/// <summary>contracts/health.md — byte parity with Laravel production's nginx /health.</summary>
[Trait("Category", "S001")]
public sealed class HealthEndpointTests(WebApplicationFactory<ApiAssemblyMarker> factory) : IClassFixture<WebApplicationFactory<ApiAssemblyMarker>>
{
    [Fact]
    public async Task Health_returns_200_text_plain_ok()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        response.Content.Headers.ContentType.CharSet.Should().BeNull("nginx sends text/plain without a charset");
        (await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))
            .Should().Equal("ok"u8.ToArray());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/not-a-route")]
    [InlineData("/healthz")]
    public async Task Any_other_path_is_not_served(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
