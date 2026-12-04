using Ewan.API.Compat.Input;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Ewan.UnitTests.Compat;

/// <summary>Spec S-006: nginx's 25 MB limit reproduced (golden S-006/request-limits/body-over-limit).</summary>
[Trait("Category", "S006")]
public sealed class RequestSizeLimitTests
{
    [Fact]
    public async Task Declared_length_over_the_limit_gets_nginx_413_without_reaching_the_app()
    {
        var reached = false;
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        context.Request.ContentLength = RequestSizeLimit.MaxBodyBytes + 1;

        await new RequestSizeLimitMiddleware(_ => { reached = true; return Task.CompletedTask; }).InvokeAsync(context);

        reached.Should().BeFalse();
        context.Response.StatusCode.Should().Be(413);
        context.Response.ContentType.Should().Be("text/html");
    }

    [Fact]
    public async Task Limit_exactly_at_25mb_passes_and_sets_the_server_limit()
    {
        var feature = new LimitFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);
        context.Request.ContentLength = RequestSizeLimit.MaxBodyBytes;

        await new RequestSizeLimitMiddleware(_ => Task.CompletedTask).InvokeAsync(context);

        context.Response.StatusCode.Should().Be(200);
        feature.MaxRequestBodySize.Should().Be(RequestSizeLimit.MaxBodyBytes);
    }

    [Fact]
    public async Task Oversized_stream_without_length_gets_the_same_413_and_other_errors_propagate()
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(new LimitFeature { IsReadOnly = true });
        await new RequestSizeLimitMiddleware(_ => throw new BadHttpRequestException("too large", 413)).InvokeAsync(context);
        context.Response.StatusCode.Should().Be(413);

        await FluentActions.Awaiting(() => new RequestSizeLimitMiddleware(_ => throw new BadHttpRequestException("bad", 400)).InvokeAsync(new DefaultHttpContext()))
            .Should().ThrowAsync<BadHttpRequestException>();
        await FluentActions.Awaiting(() => new RequestSizeLimitMiddleware(_ => Task.CompletedTask).InvokeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => RequestSizeLimit.WriteTooLargeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    private sealed class LimitFeature : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly { get; set; }

        public long? MaxRequestBodySize { get; set; }
    }
}
