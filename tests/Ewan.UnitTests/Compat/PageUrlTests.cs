using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Microsoft.AspNetCore.Http;

namespace Ewan.UnitTests.Compat;

/// <summary>
/// Q-03 (QC F107): page URLs keep the request's query, as Laravel's <c>withQueryString()</c> builds them
/// (<c>array_merge($query, ['page' =&gt; $n])</c> through <c>http_build_query</c>, RFC 3986).
/// </summary>
[Trait("Category", "Q03")]
public sealed class PageUrlTests
{
    private static PhpMap Map(params (object Key, object? Value)[] entries)
    {
        var map = new PhpMap();
        foreach (var (key, value) in entries)
        {
            map.Set(key, value);
        }

        return map;
    }

    [Fact]
    public void Without_a_query_the_url_is_the_path_and_page_as_laravel_prints_it()
    {
        new PageUrl("http://ewan.test/api/x", new PhpMap()).Page(2).Should().Be("http://ewan.test/api/x?page=2");
    }

    [Fact]
    public void Filters_are_kept_in_request_order_and_a_sent_page_keeps_its_place()
    {
        var url = new PageUrl("http://ewan.test/api/client/category/2/products",
            Map(("sorted", "price_low_to_high"), ("page", "1"), ("from_price", "50")));

        url.Page(3).Should().Be("http://ewan.test/api/client/category/2/products?sorted=price_low_to_high&page=3&from_price=50");
        new PageUrl("p", Map(("to_price", "150"))).Page(2).Should().Be("p?to_price=150&page=2", "page goes last when not sent");
    }

    [Fact]
    public void Values_are_encoded_like_http_build_query_rfc3986()
    {
        var query = Map(
            ("color_ids", Map((0L, "1"), (1L, "2"))),
            ("features", Map((0L, Map(("feature_id", "3"), ("value_id", "4"))))),
            ("name", "red dress & co/~"),
            ("empty", null),
            ("on", true),
            ("off", false),
            ("count", 5L),
            ("نوع", "قصير"));

        new PageUrl("p", query).Page(1).Should().Be(
            "p?color_ids%5B0%5D=1&color_ids%5B1%5D=2&features%5B0%5D%5Bfeature_id%5D=3&features%5B0%5D%5Bvalue_id%5D=4"
            + "&name=red%20dress%20%26%20co%2F~&on=1&off=0&count=5&%D9%86%D9%88%D8%B9=%D9%82%D8%B5%D9%8A%D8%B1&page=1");
    }

    [Fact]
    public void Integer_keys_are_renumbered_as_array_merge_does()
    {
        new PageUrl("p", Map((5L, "a"), ("k", "b"), (9L, "c"))).Page(2).Should().Be("p?0=a&k=b&1=c&page=2");
    }

    [Fact]
    public void Of_takes_the_request_url_without_its_query_and_the_transformed_query()
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("api.ewan.test");
        http.Request.Path = "/api/client/category/2/products";
        http.Request.QueryString = new QueryString("?sorted=top_rate&from_price=");
        http.Features.Set(new LaravelInput(new PhpMap(), Map(("sorted", "top_rate"), ("from_price", null))));

        var url = PageUrl.Of(http);

        url.Path.Should().Be("https://api.ewan.test/api/client/category/2/products");
        url.Page(2).Should().Be("https://api.ewan.test/api/client/category/2/products?sorted=top_rate&page=2", "an empty value became null and is dropped");
        FluentActions.Invoking(() => PageUrl.Of(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Every_link_of_a_page_keeps_the_filters()
    {
        var page = LaravelPaginator.ResourceCollection([Php.Obj(("id", 1L))], 40, 16, 2, new PageUrl("p", Map(("from_price", "50"))), "en");
        var json = PhpJson.Serialize(page);

        json.Should().Contain("\"first\":\"p?from_price=50&page=1\"").And.Contain("\"last\":\"p?from_price=50&page=3\"")
            .And.Contain("\"prev\":\"p?from_price=50&page=1\"").And.Contain("\"next\":\"p?from_price=50&page=3\"")
            .And.Contain("\"path\":\"p\"");
    }
}
