using System.Text;
using Ewan.API.Compat.Input;
using Microsoft.AspNetCore.Http;

namespace Ewan.UnitTests.Compat;

/// <summary>Spec S-006: edge paths of the Laravel-input pipeline (PHP keys, readers, accessors, middleware).</summary>
[Trait("Category", "S006")]
public sealed class CompatInputTests
{
    [Theory]
    [InlineData("5", 5L)]
    [InlineData("-5", -5L)]
    [InlineData("0", 0L)]
    [InlineData("05", "05")]
    [InlineData("-0", "-0")]
    [InlineData("", "")]
    [InlineData("-", "-")]
    [InlineData("1a", "1a")]
    [InlineData("99999999999999999999", "99999999999999999999")]
    public void Php_key_normalisation(string key, object expected) => PhpMap.Normalise(key).Should().Be(expected);

    [Fact]
    public void Php_map_keys_and_append_follow_php()
    {
        var map = new PhpMap();
        map.Set(3, "a");
        map.Append("b").Should().Be(4);
        map.Set("4", "c");
        map.Entries.Select(e => e.Value).Should().Equal("a", "c");
        map.TryGet(4L, out var value).Should().BeTrue();
        value.Should().Be("c");
        map.TryGet("x", out _).Should().BeFalse();
        map.Count.Should().Be(2);
        FluentActions.Invoking(() => PhpMap.Normalise(1.5)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Form_names_cover_php_edge_cases()
    {
        var map = PhpFormParser.Parse([new("  lead", "1"), new("[x]", "skip"), new("a[b]tail[c]", "2"), new("m[k]", "1"), new("m[k][z]", "3")]);

        PhpEncoding.Encode(map)!.ToJsonString().Should().Be(
            """{"map":[["lead","1"],["a",{"map":[["b","2"]]}],["m",{"map":[["k",{"map":[["z","3"]]}]]}]]}""");
        FluentActions.Invoking(() => PhpFormParser.Parse(null!)).Should().Throw<ArgumentNullException>();

        // An inner '[' that never closes ends the segments (PHP ignores the rest); '[]' followed by a key appends a new array.
        PhpEncoding.Encode(PhpFormParser.Parse([new("a[b][c", "1"), new("rows[][x]", "1"), new("rows[][x]", "2")]))!.ToJsonString().Should().Be(
            """{"map":[["a",{"map":[["b","1"]]}],["rows",{"map":[[0,{"map":[["x","1"]]}],[1,{"map":[["x","2"]]}]]}]]}""");
    }

    [Fact]
    public void Query_decoding_handles_plus_percent_and_bare_names()
    {
        var map = RequestInputReader.Query("?a=1+2&b&&c=%D9%85");
        map.TryGet("a", out var a).Should().BeTrue();
        a.Should().Be("1 2");
        map.TryGet("b", out var b).Should().BeTrue();
        b.Should().Be("");
        map.TryGet("c", out var c).Should().BeTrue();
        c.Should().Be("م");
        RequestInputReader.Query(null).Count.Should().Be(0);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("5")]
    [InlineData("\"text\"")]
    public void Invalid_or_scalar_json_is_empty_input(string json) => RequestInputReader.FromJson(json).Count.Should().Be(0);

    [Fact]
    public void Json_numbers_and_literals_keep_php_types()
    {
        var map = RequestInputReader.FromJson("""[1, 1.0, 1e3, 12345678901234567890, false, null]""");
        map.Entries.Select(e => e.Value).Should().Equal(1L, 1.0, 1000.0, 12345678901234567890.0, false, null);
        map.Entries[0].Value.Should().BeOfType<long>("a JSON integer must stay an integer (PHP json_decode)");
        map.Entries[1].Value.Should().BeOfType<double>();
    }

    [Theory]
    [InlineData("POST", "application/x-www-form-urlencoded", "a=1", true)]
    [InlineData("PUT", "application/x-www-form-urlencoded", "a=1", true)]
    [InlineData("GET", "application/x-www-form-urlencoded", "a=1", false)]
    [InlineData("POST", "application/json", "{\"a\":\"1\"}", true)]
    [InlineData("GET", "application/vnd.api+json", "{\"a\":\"1\"}", true)]
    [InlineData("POST", "text/plain", "a=1", false)]
    [InlineData("POST", null, "a=1", false)]
    public async Task Body_reading_follows_php_and_symfony(string method, string? contentType, string body, bool parsed)
    {
        var context = Context(method, contentType, Encoding.UTF8.GetBytes(body));
        var map = await RequestInputReader.BodyAsync(context.Request, CancellationToken.None);
        map.TryGet("a", out _).Should().Be(parsed);
        await FluentActions.Awaiting(() => RequestInputReader.BodyAsync(null!, CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Theory]
    [InlineData("POST", true)]
    [InlineData("PUT", false)]
    public async Task Multipart_is_read_in_order_only_for_post_and_files_are_skipped(string method, bool parsed)
    {
        using var content = new MultipartFormDataContent("b0und");
        content.Add(new StringContent("1"), "name");
        content.Add(new ByteArrayContent([1, 2]), "avatar", "a.png");
        content.Add(new StringContent("2"), "name");
        var bytes = await content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        var context = Context(method, content.Headers.ContentType!.ToString(), bytes);

        var map = await RequestInputReader.BodyAsync(context.Request, CancellationToken.None);

        if (parsed)
        {
            map.Entries.Should().ContainSingle().Which.Value.Should().Be("2");
        }
        else
        {
            map.Count.Should().Be(0);
        }
    }

    [Fact]
    public async Task Multipart_without_boundary_or_with_non_form_parts_reads_nothing()
    {
        (await RequestInputReader.BodyAsync(Context("POST", "multipart/form-data", [1]).Request, CancellationToken.None)).Count.Should().Be(0);

        const string raw = "--b\r\nContent-Disposition: attachment; name=\"x\"\r\n\r\nv\r\n--b\r\nContent-Type: text/plain\r\n\r\nno-disposition\r\n--b\r\nContent-Disposition: form-data; name=\"f\"; filename*=UTF-8''a.png\r\n\r\nfile\r\n--b--\r\n";
        (await RequestInputReader.BodyAsync(Context("POST", "multipart/form-data; boundary=b", Encoding.UTF8.GetBytes(raw)).Request, CancellationToken.None))
            .Count.Should().Be(0);
    }

    [Fact]
    public async Task Multipart_part_without_a_name_registers_under_an_empty_name_and_is_dropped()
    {
        const string raw = "--b\r\nContent-Disposition: form-data\r\n\r\nv\r\n--b--\r\n";
        (await RequestInputReader.BodyAsync(Context("POST", "multipart/form-data; boundary=b", Encoding.UTF8.GetBytes(raw)).Request, CancellationToken.None))
            .Count.Should().Be(0);
    }

    [Fact]
    public void Laravel_input_accessors()
    {
        var input = new LaravelInput(RequestInputReader.FromJson("""{"s":"x","n":5,"d":1.5,"t":true,"f":false,"m":{"k":"v"},"ids":[1,"2"],"j":"[3, \"4\"]","bad":"[","obj":"{}","nul":null}"""));

        input.Has("m.k").Should().BeTrue();
        input.Has("m.k.deeper").Should().BeFalse();
        input.Has("missing").Should().BeFalse();
        input.GetString("s").Should().Be("x");
        input.GetString("n").Should().Be("5");
        input.GetString("d").Should().Be("1.5");
        input.GetString("t").Should().Be("1");
        input.GetString("f").Should().Be("");
        input.GetString("m").Should().BeNull();
        input.GetString("nul").Should().BeNull();
        input.Get("missing").Should().BeNull();
        new LaravelInput(PhpFormParser.Parse([new("5", "x")])).GetString("5").Should().Be("x");
        new LaravelInput(RequestInputReader.FromJson("""[7]""")).GetString("0").Should().Be("7");
        input.GetList("ids").Should().Equal("1", "2");
        input.GetList("j").Should().Equal("3", "4");
        input.GetList("bad").Should().BeEmpty();
        input.GetList("obj").Should().BeEmpty();
        input.GetList("s").Should().BeEmpty();
        input.GetList("n").Should().BeEmpty("a number is neither a list nor a JSON-array string");
        input.GetList("missing").Should().BeEmpty();
        new LaravelInput(RequestInputReader.FromJson("""{"o":"[{}]"}""")).GetList("o").Should().Equal("{}");
        new LaravelInput(RequestInputReader.FromJson("""{"o":" {\"a\":1}"}""")).GetList("o").Should().BeEmpty();
        FluentActions.Invoking(() => input.Get("")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new LaravelInput(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Transforms_leave_non_strings_alone_and_reject_null()
    {
        PhpEncoding.Encode(LaravelInputTransforms.Apply(PhpFormParser.Parse([new("3", " a "), new("x[4]", " b ")])))!.ToJsonString()
            .Should().Be("""{"map":[[3,"a"],["x",{"map":[[4,"b"]]}]]}""");
        var result = LaravelInputTransforms.Apply(RequestInputReader.FromJson("""{"n":5,"z":null,"u":{"password":" p "}}"""));
        PhpEncoding.Encode(result)!.ToJsonString().Should().Be("""{"map":[["n",5],["z",null],["u",{"map":[["password","p"]]}]]}""");
        FluentActions.Invoking(() => LaravelInputTransforms.Apply(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Method_override_edge_cases()
    {
        var empty = new PhpMap();
        var mapValued = RequestInputReader.FromJson("""{"_method":{"x":1}}""");
        var nullValued = RequestInputReader.FromJson("""{"_method":null}""");
        var queryPut = RequestInputReader.FromJson("""{"_method":"PUT"}""");

        MethodOverride.Resolve("post", null, mapValued, empty).Should().Be("POST");
        MethodOverride.Resolve("POST", null, nullValued, queryPut).Should().Be("POST", "a present-but-null body value does not fall back to the query");
        MethodOverride.Resolve("POST", "", empty, empty).Should().Be("POST");
        MethodOverride.Resolve("POST", "", RequestInputReader.FromJson("""{"_method":""}"""), empty).Should().BeNull();
        FluentActions.Invoking(() => MethodOverride.Resolve("", null, empty, empty)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => MethodOverride.Resolve("POST", null, null!, empty)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => MethodOverride.Resolve("POST", null, empty, null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Middleware_sets_effective_method_and_input_or_rejects_invalid_overrides()
    {
        string? seenMethod = null;
        LaravelInput? seenInput = null;
        var middleware = new LaravelInputMiddleware(ctx => { seenMethod = ctx.Request.Method; seenInput = ctx.LaravelInput(); return Task.CompletedTask; });

        var ok = Context("POST", "application/x-www-form-urlencoded", Encoding.UTF8.GetBytes("_method=put&name=+x+"), "?a=1");
        await middleware.InvokeAsync(ok);
        seenMethod.Should().Be("PUT");
        seenInput!.GetString("name").Should().Be("x");
        seenInput.GetString("a").Should().Be("1");
        ok.Items[LaravelInputMiddleware.OriginalMethodItem].Should().Be("POST");

        var invalid = Context("POST", "application/x-www-form-urlencoded", Encoding.UTF8.GetBytes("_method=bad+method"));
        seenMethod = null;
        await middleware.InvokeAsync(invalid);
        invalid.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        seenMethod.Should().BeNull();

        await FluentActions.Awaiting(() => middleware.InvokeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
        FluentActions.Invoking(() => new DefaultHttpContext().LaravelInput()).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => ((HttpContext)null!).LaravelInput()).Should().Throw<ArgumentNullException>();
    }

    private static DefaultHttpContext Context(string method, string? contentType, byte[] body, string query = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.ContentType = contentType;
        context.Request.QueryString = new QueryString(query);
        context.Request.Body = new MemoryStream(body);
        return context;
    }
}
