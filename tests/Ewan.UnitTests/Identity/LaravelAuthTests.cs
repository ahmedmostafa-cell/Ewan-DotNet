using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.Application.Errors;
using Ewan.Application.Identity;
using Ewan.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Ewan.UnitTests.Identity;

/// <summary>Spec S-009: the auth('api') guard — optional user, auth:api, login (token minting) and logout.</summary>
[Trait("Category", "S009")]
public sealed class LaravelAuthTests
{
    private const string Secret = "unit-test-secret";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_764_851_400);
    private readonly FakeRevocations _revocations = new();
    private readonly FakeDirectory _users = new() { [3] = new User { Id = 3, FullName = "Ahmed Client" } };

    [Fact]
    public async Task No_token_is_a_guest_and_auth_api_rejects_it()
    {
        var auth = Guard(Context());

        (await auth.UserAsync(CancellationToken.None)).Should().BeNull();
        await FluentActions.Awaiting(() => auth.RequireUserAsync(CancellationToken.None)).Should().ThrowAsync<UnauthenticatedException>();
    }

    [Fact]
    public async Task A_valid_token_resolves_the_user_once_per_request()
    {
        var auth = Guard(Context(header: "Bearer " + Token(3)));

        (await auth.UserAsync(CancellationToken.None))!.FullName.Should().Be("Ahmed Client");
        (await auth.RequireUserAsync(CancellationToken.None)).Id.Should().Be(3UL);
        _users.Lookups.Should().Be(1);
    }

    [Fact]
    public async Task Tokens_are_read_from_query_and_input_too()
    {
        (await Guard(Context(query: Token(3))).UserAsync(CancellationToken.None)).Should().NotBeNull();
        (await Guard(Context(input: Token(3))).UserAsync(CancellationToken.None)).Should().NotBeNull();
    }

    public static TheoryData<string> GuestTokens => new()
    {
        "garbage",
        LaravelJwt.Encode(Claims(3, "sub", "abc"), Secret),
        LaravelJwt.Encode(Claims(3, "prv", "foreign"), Secret),
        LaravelJwt.Encode(Claims(3, "sub", "42"), Secret),
        LaravelJwt.Encode(Claims(3), "another-secret"),
    };

    [Theory]
    [MemberData(nameof(GuestTokens))]
    public async Task Invalid_foreign_and_orphan_tokens_are_guests(string token) =>
        (await Guard(Context(header: "Bearer " + token)).UserAsync(CancellationToken.None)).Should().BeNull();

    [Fact]
    public async Task Revoked_tokens_are_guests_and_tokens_without_jti_skip_the_blacklist()
    {
        _revocations.Revoked.Add("jti-3");
        var withoutJti = LaravelJwt.Encode(Claims(3).Where(c => c.Key != "jti").ToList(), Secret);

        (await Guard(Context(header: "Bearer " + Token(3))).UserAsync(CancellationToken.None)).Should().BeNull();
        (await Guard(Context(header: "Bearer " + withoutJti)).UserAsync(CancellationToken.None)).Should().NotBeNull();
        _revocations.Checked.Should().Equal("jti-3");
    }

    [Fact]
    public async Task Login_mints_a_laravel_token_for_the_request_url_and_logout_revokes_it()
    {
        var context = Context(path: "/api/client/login/", queryString: "?x=1");
        var auth = Guard(context);
        var user = _users[3];

        var token = auth.Login(user);
        var decoded = LaravelJwt.Decode(token, Secret, Now);
        var payload = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Pad(token.Split('.')[1])));

        decoded.Valid.Should().BeTrue();
        decoded.Subject.Should().Be("3");
        payload.Should().StartWith("{\"iss\":\"http://ewan.test/api/client/login\",\"iat\":1764851400,\"nbf\":1764851400,\"jti\":\"");
        (await auth.UserAsync(CancellationToken.None)).Should().BeSameAs(user);

        await auth.LogoutAsync(CancellationToken.None);

        _revocations.Revoked.Should().Equal(decoded.Jti);
        (await auth.UserAsync(CancellationToken.None)).Should().BeNull();
        await FluentActions.Awaiting(() => auth.LogoutAsync(CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Logout_of_a_token_without_jti_revokes_nothing()
    {
        var withoutJti = LaravelJwt.Encode(Claims(3).Where(c => c.Key != "jti").ToList(), Secret);
        var auth = Guard(Context(header: "Bearer " + withoutJti));

        await auth.LogoutAsync(CancellationToken.None);

        _revocations.Revoked.Should().BeEmpty();
    }

    [Fact]
    public async Task Guard_needs_a_request_and_validates_arguments()
    {
        var detached = new LaravelAuth(new HttpContextAccessor(), new LaravelIdentityOptions { JwtSecret = Secret }, _revocations, _users, new FixedTime());

        await FluentActions.Awaiting(() => detached.UserAsync(CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
        FluentActions.Invoking(() => Guard(Context()).Login(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Auth_api_filter_lets_users_through_and_rejects_guests()
    {
        var user = Context(header: "Bearer " + Token(3));
        var filter = new LaravelAuthFilter(Guard(user));
        var called = false;

        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(user), _ => { called = true; return ValueTask.FromResult<object?>(null); });

        called.Should().BeTrue();
        var guest = Context();
        await FluentActions.Awaiting(() => new LaravelAuthFilter(Guard(guest)).InvokeAsync(new DefaultEndpointFilterInvocationContext(guest), _ => ValueTask.FromResult<object?>(null)).AsTask())
            .Should().ThrowAsync<UnauthenticatedException>();
        await FluentActions.Awaiting(() => filter.InvokeAsync(null!, _ => ValueTask.FromResult<object?>(null)).AsTask()).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(user), null!).AsTask()).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Auth_api_is_attached_as_an_endpoint_filter()
    {
        var app = WebApplication.CreateSlimBuilder().Build();

        app.MapGet("/x", () => "ok").RequireLaravelAuth().Should().NotBeNull();
        FluentActions.Invoking(() => ((RouteHandlerBuilder)null!).RequireLaravelAuth()).Should().Throw<ArgumentNullException>();
    }

    private static List<KeyValuePair<string, object>> Claims(ulong id, string? replace = null, string? value = null) =>
        LaravelJwt.UserClaims("http://ewan.test/api/client/login", id, Now, "jti-" + id)
            .Select(c => c.Key == replace ? new KeyValuePair<string, object>(c.Key, value!) : c).ToList();

    private static string Token(ulong id) => LaravelJwt.Encode(Claims(id), Secret);

    private LaravelAuth Guard(HttpContext context) =>
        new(new HttpContextAccessor { HttpContext = context }, new LaravelIdentityOptions { JwtSecret = Secret }, _revocations, _users, new FixedTime());

    private static DefaultHttpContext Context(string? header = null, string? query = null, string? input = null, string path = "/api/client/profile", string queryString = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("ewan.test");
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(queryString);
        if (header is not null)
        {
            context.Request.Headers.Authorization = header;
        }

        var queryMap = new PhpMap();
        var all = new PhpMap();
        if (query is not null)
        {
            queryMap.Set("token", query);
            all.Set("token", query);
        }

        if (input is not null)
        {
            all.Set("token", input);
        }

        context.Features.Set(new LaravelInput(all, queryMap));
        return context;
    }

    private static string Pad(string base64Url) =>
        base64Url.Replace('-', '+').Replace('_', '/') + new string('=', (4 - (base64Url.Length % 4)) % 4);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRevocations : IRevocationStore
    {
        public List<string> Revoked { get; } = [];

        public List<string> Checked { get; } = [];

        public Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken)
        {
            Checked.Add(jti);
            return Task.FromResult(Revoked.Contains(jti));
        }

        public Task RevokeAsync(string jti, CancellationToken cancellationToken)
        {
            Revoked.Add(jti);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDirectory : Dictionary<ulong, User>, IUserDirectory
    {
        public int Lookups { get; private set; }

        public Task<User?> FindByIdAsync(ulong id, CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult(TryGetValue(id, out var user) ? user : null);
        }
    }
}
