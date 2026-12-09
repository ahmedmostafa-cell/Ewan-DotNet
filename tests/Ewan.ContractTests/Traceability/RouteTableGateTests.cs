using Ewan.API;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Ewan.ContractTests.Traceability;

/// <summary>
/// Design D23 route-table gate: .NET serves exactly Laravel's routes (for delivered stories, with Laravel's verbs
/// except HEAD) plus approved additions — nothing renamed, nothing extra.
/// </summary>
[Trait("Category", "S005")]
public sealed class RouteTableGateTests(WebApplicationFactory<ApiAssemblyMarker> factory) : IClassFixture<WebApplicationFactory<ApiAssemblyMarker>>
{
    private HashSet<(string Method, string Path)> DotNetRoutes()
    {
        using var client = factory.CreateClient();
        return factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"])
                .Select(m => (m, TraceabilityMatrix.NormalisePath(e.RoutePattern.RawText ?? ""))))
            .ToHashSet();
    }

    [Fact]
    public void Every_route_of_a_delivered_story_is_served_with_laravels_verbs()
    {
        var served = DotNetRoutes();
        var missing = TraceabilityMatrix.Manifest
            .Where(r => TraceabilityMatrix.Delivered.Contains(r.Owner))
            .SelectMany(r => r.Methods.Where(m => m != "HEAD").Select(m => (m, TraceabilityMatrix.NormalisePath(r.Path))))
            .Where(route => !served.Contains(route))
            .ToList();

        missing.Should().BeEmpty();
    }

    /// <summary>
    /// S-055: an approved addition is owed by its owner story — S-039 shipped without the Flutter product-details alias
    /// because only Laravel's routes were checked here.
    /// </summary>
    [Fact]
    public void Every_approved_addition_of_a_delivered_story_is_served()
    {
        var served = DotNetRoutes();
        var missing = TraceabilityMatrix.ApprovedAdditions
            .Where(a => TraceabilityMatrix.Delivered.Contains(a.Owner))
            .Select(a => (a.Method, TraceabilityMatrix.NormalisePath(a.Path)))
            .Where(route => !served.Contains(route))
            .ToList();

        TraceabilityMatrix.ApprovedAdditions.Should().Contain(a => TraceabilityMatrix.Delivered.Contains(a.Owner));
        missing.Should().BeEmpty();
    }

    [Fact]
    public void Dotnet_serves_no_route_outside_laravels_table_or_the_approved_additions()
    {
        var allowed = TraceabilityMatrix.Manifest
            .SelectMany(r => r.Methods.Select(m => (m, TraceabilityMatrix.NormalisePath(r.Path))))
            .Concat(TraceabilityMatrix.ApprovedAdditions.Select(a => (a.Method, TraceabilityMatrix.NormalisePath(a.Path))))
            .ToHashSet();

        DotNetRoutes().Where(route => !allowed.Contains(route)).Should().BeEmpty();
    }

    [Fact]
    public void Approved_additions_are_not_laravel_routes()
    {
        var laravel = TraceabilityMatrix.Manifest.SelectMany(r => r.Methods.Select(m => (m, TraceabilityMatrix.NormalisePath(r.Path)))).ToHashSet();

        TraceabilityMatrix.ApprovedAdditions.Should().NotBeEmpty();
        TraceabilityMatrix.ApprovedAdditions.Where(a => laravel.Contains((a.Method, TraceabilityMatrix.NormalisePath(a.Path)))).Should().BeEmpty();
    }
}
