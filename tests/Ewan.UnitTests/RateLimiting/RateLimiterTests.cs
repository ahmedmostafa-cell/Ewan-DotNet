using System.Net;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Throttle;
using Ewan.Application.Errors;
using Ewan.Application.Identity;
using Ewan.Application.RateLimiting;
using Ewan.Domain.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Ewan.UnitTests.RateLimiting;

/// <summary>Spec S-010: throttle:api — key, refusal, identity at throttle time, headers on every response.</summary>
[Trait("Category", "S010")]
public sealed class RateLimiterTests
{
    private const string Secret = "unit-test-secret";
    private readonly FakeStore _store = new();

    [Fact]
    public async Task Key_is_md5_of_api_and_identity_and_the_61st_hit_is_refused()
    {
        var limiter = new LaravelRateLimiter(_store);

        LaravelRateLimiter.Key("3").Should().Be("d2bfa8e8b749d2772a21edee7b70a2b3", "recorded from Laravel (md5('api3'))");
        LaravelRateLimiter.Key(null).Should().Be(LaravelRateLimiter.Key(""));
        for (var i = 0; i < 60; i++)
        {
            (await limiter.AttemptAsync("3", 60, CancellationToken.None)).Should().BeTrue();
        }

        (await limiter.AttemptAsync("3", 60, CancellationToken.None)).Should().BeFalse();
        (await limiter.RemainingAsync("3", 60, CancellationToken.None)).Should().Be(0);
        (await limiter.RemainingAsync("4", 60, CancellationToken.None)).Should().Be(60);
    }

    [Fact]
    public async Task Public_routes_count_per_client_ip_even_with_a_valid_token()
    {
        var context = Context(auth: false, token: true);
        var (filter, headers) = Filter(context);

        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(context), _ => ValueTask.FromResult<object?>("ok"));
        await headers.FireAsync();

        _store.Hits.Should().Equal(LaravelRateLimiter.Key("203.0.113.7"));
        context.Response.Headers["X-RateLimit-Limit"].ToString().Should().Be("60");
        context.Response.Headers["X-RateLimit-Remaining"].ToString().Should().Be("59");
    }

    [Fact]
    public async Task Auth_routes_count_per_user_and_unauthenticated_requests_are_not_counted()
    {
        var user = Context(auth: true, token: true);
        var (filter, headers) = Filter(user);
        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(user), _ => ValueTask.FromResult<object?>("ok"));
        await headers.FireAsync();

        _store.Hits.Should().Equal(LaravelRateLimiter.Key("3"));
        user.Response.Headers["X-RateLimit-Limit"].ToString().Should().Be("240", "E-01: signed-in users get Laravel:AuthenticatedRateLimit (default 240)");
        user.Response.Headers["X-RateLimit-Remaining"].ToString().Should().Be("239");

        var guest = Context(auth: true, token: false);
        await FluentActions.Awaiting(() => Filter(guest).Filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(guest), _ => ValueTask.FromResult<object?>("ok")).AsTask())
            .Should().ThrowAsync<UnauthenticatedException>();
        _store.Hits.Should().HaveCount(1);
    }

    [Fact]
    [Trait("Category", "E01")]
    public async Task Signed_in_users_are_refused_only_past_their_own_limit_while_ips_keep_60()
    {
        RateLimitOptions.DefaultAuthenticatedPerMinute.Should().Be(240);
        new RateLimitOptions().AuthenticatedPerMinute.Should().Be(240);
        for (var i = 0; i < 60; i++)
        {
            await new LaravelRateLimiter(_store).AttemptAsync("3", 60, CancellationToken.None);
        }

        var user = Context(auth: true, token: true);
        var limits = new RateLimitOptions { AuthenticatedPerMinute = 61 };
        var options = new LaravelIdentityOptions { JwtSecret = Secret, TrustedProxies = "*" };
        var auth = new LaravelAuth(new HttpContextAccessor { HttpContext = user }, options, new NoRevocations(), new OneUser(), TimeProvider.System);
        var filter = new LaravelThrottleFilter(auth, new LaravelRateLimiter(_store), options, limits);

        (await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(user), _ => ValueTask.FromResult<object?>("ok"))).Should().Be("ok", "the 61st request is within a limit of 61");
        await FluentActions.Awaiting(() => filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(user), _ => ValueTask.FromResult<object?>("ok")).AsTask())
            .Should().ThrowAsync<HttpStatusException>().Where(e => e.StatusCode == 429);
    }

    [Fact]
    public async Task Over_the_limit_is_laravels_429_which_ewan_renders_as_403()
    {
        for (var i = 0; i < 60; i++)
        {
            await new LaravelRateLimiter(_store).AttemptAsync("203.0.113.7", LaravelRateLimiter.MaxAttempts, CancellationToken.None);
        }

        var context = Context(auth: false, token: false);
        var called = false;

        await FluentActions.Awaiting(() => Filter(context).Filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(context), _ => { called = true; return ValueTask.FromResult<object?>("ok"); }).AsTask())
            .Should().ThrowAsync<HttpStatusException>().Where(e => e.StatusCode == 429);
        called.Should().BeFalse();
    }

    [Fact]
    public async Task Guards_and_group_helper()
    {
        var context = Context(auth: false, token: false);
        var filter = Filter(context).Filter;
        await FluentActions.Awaiting(() => filter.InvokeAsync(null!, _ => ValueTask.FromResult<object?>(null)).AsTask()).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(context), null!).AsTask()).Should().ThrowAsync<ArgumentNullException>();

        var detached = new DefaultHttpContext();
        LaravelThrottleFilter.ClientIp(detached, "*").Should().BeNull();
        detached.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:192.0.2.9");
        LaravelThrottleFilter.ClientIp(detached, null).Should().Be("192.0.2.9");

        var unrouted = Context(auth: false, token: false);
        unrouted.SetEndpoint(null);
        await Filter(unrouted).Filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(unrouted), _ => ValueTask.FromResult<object?>("ok"));
        _store.Hits.Should().Equal(LaravelRateLimiter.Key("203.0.113.7"));

        WebApplication.CreateSlimBuilder().Build().MapLaravelApi().Should().NotBeNull();
        FluentActions.Invoking(() => ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)null!).MapLaravelApi()).Should().Throw<ArgumentNullException>();
    }

    private (LaravelThrottleFilter Filter, CapturingResponse Headers) Filter(HttpContext context)
    {
        var options = new LaravelIdentityOptions { JwtSecret = Secret, TrustedProxies = "*" };
        var auth = new LaravelAuth(new HttpContextAccessor { HttpContext = context }, options, new NoRevocations(), new OneUser(), TimeProvider.System);
        return (new LaravelThrottleFilter(auth, new LaravelRateLimiter(_store), options, new RateLimitOptions()), (CapturingResponse)context.Features.Get<IHttpResponseFeature>()!);
    }

    private static DefaultHttpContext Context(bool auth, bool token)
    {
        var context = new DefaultHttpContext();
        var response = new CapturingResponse();
        context.Features.Set<IHttpResponseFeature>(response);
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.7";
        if (token)
        {
            context.Request.Headers.Authorization = "Bearer " + LaravelJwt.Encode(
                LaravelJwt.UserClaims("http://ewan.test/api/x", 3, DateTimeOffset.UtcNow.AddMinutes(-1), "jti-3"), Secret);
        }

        context.Features.Set(new LaravelInput(new PhpMap()));
        var metadata = auth ? new EndpointMetadataCollection(LaravelAuthMetadata.Instance) : EndpointMetadataCollection.Empty;
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "route"));
        return context;
    }

    private sealed class CapturingResponse : HttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _starting = [];

        public override void OnStarting(Func<object, Task> callback, object state) => _starting.Add((callback, state));

        public async Task FireAsync()
        {
            foreach (var (callback, state) in _starting)
            {
                await callback(state);
            }
        }
    }

    private sealed class FakeStore : IRateLimitStore
    {
        private readonly Dictionary<string, long> _counters = [];

        public List<string> Hits { get; } = [];

        public Task<long> AttemptsAsync(string key, CancellationToken cancellationToken) => Task.FromResult(_counters.GetValueOrDefault(key));

        public Task<bool> TooManyAttemptsAsync(string key, int maxAttempts, CancellationToken cancellationToken) =>
            Task.FromResult(_counters.GetValueOrDefault(key) >= maxAttempts);

        public Task<long> HitAsync(string key, int decaySeconds, CancellationToken cancellationToken)
        {
            Hits.Add(key);
            return Task.FromResult(_counters[key] = _counters.GetValueOrDefault(key) + 1);
        }
    }

    private sealed class NoRevocations : IRevocationStore
    {
        public Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task RevokeAsync(string jti, DateTimeOffset? until, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class OneUser : IUserDirectory
    {
        public Task<User?> FindByIdAsync(ulong id, CancellationToken cancellationToken) =>
            Task.FromResult<User?>(id == 3 ? new User { Id = 3, FullName = "Ahmed Client" } : null);
    }
}
