using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Http;
using Ewan.Application.Errors;
using Ewan.Application.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ewan.UnitTests.Compat;

/// <summary>Spec S-008: Handler::render mapping, router outcomes, CORS Vary and setLocale, edge paths.</summary>
[Trait("Category", "S008")]
public sealed class CompatErrorsTests
{
    public static TheoryData<Exception, int, string> HandledExceptions => new()
    {
        { new ModelNotFoundException(), 404, "{\"status\":\"fail\",\"message\":\"" + Php("لم يتم العثور علي بيانات") + "\",\"data\":null}" },
        { new UnauthenticatedException(), 401, "{\"status\":\"fail\",\"message\":\"" + Php("قم بتسجيل الدخول أولا") + "\",\"data\":null}" },
        { new HttpStatusException(404), 404, "{\"status\":\"fail\",\"message\":\"" + Php("الصفحة غير موجودة") + "\",\"data\":null}" },
        { new HttpStatusException(403), 403, "{\"status\":\"fail\",\"message\":\"" + Php("ليس لديك صلاحيات الدخول") + "\",\"data\":null}" },
        { new HttpStatusException(429), 403, "{\"status\":\"fail\",\"message\":\"" + Php("الصفحة غير موجودة") + "\",\"data\":null}" },
        { new LaravelValidationException([new("phone", ["a", "b"]), new("items.0.id", ["c"])]), 422,
            "{\"message\":\"The given data was invalid.\",\"errors\":{\"phone\":[\"a\",\"b\"],\"items.0.id\":[\"c\"]}}" },
    };

    [Theory]
    [MemberData(nameof(HandledExceptions))]
    public async Task Handler_maps_laravel_exceptions(Exception exception, int status, string body)
    {
        var context = Context();
        var middleware = new LaravelExceptionMiddleware(_ => throw exception, NullLogger<LaravelExceptionMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(status);
        context.Response.ContentType.Should().Be("application/json");
        Body(context).Should().Be(body);
    }

    [Fact]
    public async Task Unhandled_exception_is_logged_and_becomes_server_error()
    {
        var context = Context();
        var logger = new CapturingLogger();
        context.Response.Headers["X-Partial"] = "dropped";
        var middleware = new LaravelExceptionMiddleware(_ => throw new InvalidOperationException("boom"), logger);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(500);
        context.Response.Headers.ContainsKey("X-Partial").Should().BeFalse();
        Body(context).Should().Be("{\"message\":\"Server Error\"}");
        logger.Errors.Should().ContainSingle().Which.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task Exceptions_after_the_response_started_propagate()
    {
        var context = Context();
        context.Features.Set<IHttpResponseFeature>(new StartedResponse());
        var middleware = new LaravelExceptionMiddleware(_ => throw new ModelNotFoundException(), NullLogger<LaravelExceptionMiddleware>.Instance);

        await FluentActions.Awaiting(() => middleware.InvokeAsync(context)).Should().ThrowAsync<ModelNotFoundException>();
        await FluentActions.Awaiting(() => middleware.InvokeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Endpoint_responses_pass_through_whatever_their_status()
    {
        var context = Context();
        var middleware = new LaravelExceptionMiddleware(async c =>
        {
            c.Response.StatusCode = 500;
            await c.Response.WriteAsync("{\"status\":\"fail\",\"data\":null,\"message\":\"handled\"}");
        }, NullLogger<LaravelExceptionMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(500);
        Body(context).Should().Be("{\"status\":\"fail\",\"data\":null,\"message\":\"handled\"}");
    }

    [Fact]
    public async Task Router_outcomes_follow_laravel()
    {
        (await Route(endpoint: null, "/api/x", "GET", 200)).Response.StatusCode.Should().Be(404);
        (await Route(Endpoint("/api/client/countries"), "/api/Client/countries", "GET", 200)).Response.StatusCode.Should().Be(404);
        (await Route(Endpoint("/api/client/countries"), "/api/client/countries/", "GET", 200)).Response.StatusCode.Should().Be(200);
        (await Route(Endpoint("/api/orders/{id}"), "/api/orders/ABC", "GET", 200)).Response.StatusCode.Should().Be(200);
        (await Route(Endpoint("/api/orders/{id}/x"), "/api/orders", "GET", 200)).Response.StatusCode.Should().Be(200);
        (await Route(new Endpoint(_ => Task.CompletedTask, EndpointMetadataCollection.Empty, "405"), "/a", "POST", 405)).Response.StatusCode.Should().Be(403);

        var options = await Route(Endpoint("/a"), "/a", "OPTIONS", 405, allow: "GET, HEAD");
        options.Response.StatusCode.Should().Be(200);
        options.Response.Headers.Allow.ToString().Should().Be("GET,HEAD");
        options.Response.ContentType.Should().Be("text/html; charset=UTF-8");

        var started = Context("/a", "POST");
        started.Features.Set<IHttpResponseFeature>(new StartedResponse { StatusCode = 405 });
        started.SetEndpoint(Endpoint("/a"));
        await new LaravelRouteMatchMiddleware(_ => Task.CompletedTask).InvokeAsync(started);
        started.Response.StatusCode.Should().Be(405, "a started response is left alone");
        await FluentActions.Awaiting(() => new LaravelRouteMatchMiddleware(_ => Task.CompletedTask).InvokeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Cors_vary_and_path_rules_follow_stack_cors()
    {
        var response = Context().Response;
        LaravelCors.Vary(response, "A");
        LaravelCors.Vary(response, "B");
        LaravelCors.Vary(response, "A");
        response.Headers.Vary.ToString().Should().Be("A, B");
        FluentActions.Invoking(() => LaravelCors.Vary(null!, "A")).Should().Throw<ArgumentNullException>();

        LaravelCors.Applies("/api/x").Should().BeTrue();
        LaravelCors.Applies("/api/").Should().BeFalse();
        LaravelCors.Applies("/API/x").Should().BeFalse();
        LaravelCors.Applies(PathString.Empty).Should().BeFalse();
        LaravelCors.Applies(default).Should().BeFalse();
        LaravelRouteMatchMiddleware.LiteralsMatch(RoutePatternFactory.Parse("/a"), default).Should().BeFalse("an empty path has no literal \"a\"");
        await FluentActions.Invoking(() => new LaravelCorsMiddleware(_ => Task.CompletedTask).InvokeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Invoking(() => new LaravelPreflightMiddleware(_ => Task.CompletedTask).InvokeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Preflight_without_requested_headers_sends_an_empty_allow_headers()
    {
        var context = Context("/api/x", "OPTIONS");
        context.Request.Headers[LaravelCors.RequestMethod] = "delete";

        await new LaravelPreflightMiddleware(_ => throw new InvalidOperationException("not reached")).InvokeAsync(context);

        context.Response.StatusCode.Should().Be(204);
        context.Response.Headers.AccessControlAllowMethods.ToString().Should().Be("DELETE");
        context.Response.Headers.AccessControlAllowHeaders.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task Set_locale_reads_the_raw_header()
    {
        var context = Context();
        context.Request.Headers.AcceptLanguage = new(["en", "ar"]);
        var locale = new RequestLocale();

        await new LaravelLocaleMiddleware(_ => Task.CompletedTask).InvokeAsync(context, locale);

        locale.Value.Should().Be("en, ar");
        await FluentActions.Awaiting(() => new LaravelLocaleMiddleware(_ => Task.CompletedTask).InvokeAsync(null!, locale)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => new LaravelLocaleMiddleware(_ => Task.CompletedTask).InvokeAsync(context, null!)).Should().ThrowAsync<ArgumentNullException>();
        FluentActions.Invoking(() => LaravelErrors.Validation(null!)).Should().Throw<ArgumentNullException>();
    }

    private static async Task<HttpContext> Route(Endpoint? endpoint, string path, string method, int nextStatus, string? allow = null)
    {
        var context = Context(path, method);
        context.SetEndpoint(endpoint);
        await new LaravelRouteMatchMiddleware(c =>
        {
            c.Response.StatusCode = nextStatus;
            if (allow is not null)
            {
                c.Response.Headers.Allow = allow;
            }

            return Task.CompletedTask;
        }).InvokeAsync(context);
        return context;
    }

    private static RouteEndpoint Endpoint(string pattern) =>
        new(_ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0, EndpointMetadataCollection.Empty, pattern);

    private static DefaultHttpContext Context(string path = "/api/x", string method = "GET") =>
        new() { Request = { Path = path, Method = method }, Response = { Body = new MemoryStream() } };

    private static string Body(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body).ReadToEnd();
    }

    private static string Php(string text) =>
        string.Concat(text.Select(c => c < 128 ? c.ToString() : "\\" + "u" + ((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)));

    private sealed class StartedResponse : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class CapturingLogger : ILogger<LaravelExceptionMiddleware>
    {
        public List<Exception?> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Errors.Add(exception);
    }
}
