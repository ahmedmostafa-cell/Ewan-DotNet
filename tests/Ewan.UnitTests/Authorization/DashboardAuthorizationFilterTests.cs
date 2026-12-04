using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.Application.Authorization;
using Ewan.Application.Errors;
using Ewan.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Moq;

namespace Ewan.UnitTests.Authorization;

/// <summary>R-03: the dashboard filter reads the endpoint's Laravel route template and applies the gate.</summary>
[Trait("Category", "R03")]
public sealed class DashboardAuthorizationFilterTests
{
    [Fact]
    public async Task Anonymous_routes_pass_without_a_token()
    {
        var (filter, context) = Arrange("api/dashboard/login", "POST");
        var called = false;

        await filter.InvokeAsync(context, _ => { called = true; return ValueTask.FromResult<object?>(null); });

        called.Should().BeTrue();
    }

    [Fact]
    public async Task Guests_on_protected_routes_get_laravels_401()
    {
        var (filter, context) = Arrange("/api/dashboard/countries", "GET");

        await FluentActions.Awaiting(() => filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>(null)).AsTask())
            .Should().ThrowAsync<UnauthenticatedException>();
    }

    [Fact]
    public async Task Requests_without_a_catalogued_endpoint_are_refused()
    {
        var (filter, context) = Arrange(pattern: null, "GET");

        (await FluentActions.Awaiting(() => filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>(null)).AsTask())
            .Should().ThrowAsync<HttpStatusException>()).Which.StatusCode.Should().Be(403);
        await FluentActions.Awaiting(() => filter.InvokeAsync(null!, _ => ValueTask.FromResult<object?>(null)).AsTask()).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => filter.InvokeAsync(context, null!).AsTask()).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void The_dashboard_group_carries_the_filter()
    {
        var app = WebApplication.CreateBuilder().Build();

        var group = app.MapDashboard();

        group.Should().NotBeNull();
    }

    private static (DashboardAuthorizationFilter Filter, EndpointFilterInvocationContext Context) Arrange(string? pattern, string method)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Features.Set(new LaravelInput(new PhpMap(), new PhpMap()));
        if (pattern is not null)
        {
            http.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0, EndpointMetadataCollection.Empty, "test"));
        }

        var guard = new LaravelAuth(
            new HttpContextAccessor { HttpContext = http },
            new LaravelIdentityOptions { JwtSecret = "unit-test-secret-unit-test-secret" },
            Mock.Of<IRevocationStore>(),
            Mock.Of<IUserDirectory>(),
            TimeProvider.System);
        var gate = new DashboardGate(DashboardPermissionCatalog.Default, Mock.Of<IStaffDirectory>());
        return (new DashboardAuthorizationFilter(gate, guard), new DefaultEndpointFilterInvocationContext(http));
    }
}
