using Ewan.Gateway;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy;

namespace Ewan.IntegrationTests.Gateway;

/// <summary>Spec FR-009: the gateway starts with zero routes and zero clusters.</summary>
[Trait("Category", "S001")]
public sealed class GatewayStartupTests(WebApplicationFactory<GatewayAssemblyMarker> factory)
    : IClassFixture<WebApplicationFactory<GatewayAssemblyMarker>>
{
    [Fact]
    public void Gateway_starts_with_no_routes_and_no_clusters()
    {
        using var client = factory.CreateClient();
        var state = factory.Services.GetRequiredService<IProxyStateLookup>();

        state.GetRoutes().Should().BeEmpty();
        state.GetClusters().Should().BeEmpty();
    }
}
