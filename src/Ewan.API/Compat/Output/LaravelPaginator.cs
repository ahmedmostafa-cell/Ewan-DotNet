using System.Globalization;
using System.Text;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;

namespace Ewan.API.Compat.Output;

/// <summary>
/// Laravel 8 <c>JsonResource::collection(LengthAwarePaginator)-&gt;additional($extra)</c> response shape
/// (analysis 10 §7 rule 21): <c>data</c>, <c>links</c>, <c>meta</c> (with <c>UrlWindow</c> page links, 3 each side,
/// localised previous/next labels), then the additional keys. Q-03 (QC F107): every page URL keeps the request's query,
/// as Laravel's <c>withQueryString()</c> would (<see cref="PageUrl"/>) — Laravel printed <c>{path}?page=N</c> only, so
/// page 2 of a filtered list dropped the filters. One declaration for every paginated list.
/// </summary>
public static partial class LaravelPaginator
{
    private const int OnEachSide = 3;

    private static readonly Dictionary<string, (string Previous, string Next)> Labels = new(StringComparer.Ordinal)
    {
        ["ar"] = ("&laquo; السابق", "التالي &raquo;"),
        ["en"] = ("&laquo; Previous", "Next &raquo;"),
    };

    /// <summary>
    /// <c>Paginator::resolveCurrentPage()</c>: <c>input('page')</c> when PHP's <c>FILTER_VALIDATE_INT</c> accepts it and it
    /// is at least 1, else 1.
    /// </summary>
    public static int CurrentPage(object? page)
    {
        var text = page switch
        {
            string value => value.Trim(' ', '\t', '\n', '\r', '\v'),
            long number => number.ToString(CultureInfo.InvariantCulture),
            double real when real == Math.Floor(real) && Math.Abs(real) < 1e15 => ((long)real).ToString(CultureInfo.InvariantCulture),
            true => "1",
            _ => "",
        };
        return ValidInt().IsMatch(text) && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var current) && current >= 1 ? current : 1;
    }

    public static PhpMap ResourceCollection(
        IReadOnlyList<object?> items,
        long total,
        int perPage,
        int currentPage,
        PageUrl url,
        string locale,
        PhpMap? additional = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        var (links, meta) = Pages(items.Count, total, perPage, currentPage, url, locale);
        var result = Php.Obj(("data", Php.List(items)), ("links", links), ("meta", meta));

        foreach (var (key, value) in (additional ?? new PhpMap()).Entries)
        {
            result.Set(key, value);
        }

        return result;
    }

    /// <summary>A paginated resource collection's <c>links</c> and <c>meta</c> for a page holding <paramref name="count"/> items.</summary>
    public static (PhpMap Links, PhpMap Meta) Pages(int count, long total, int perPage, int currentPage, PageUrl url, string locale)
    {
        ArgumentNullException.ThrowIfNull(url);
        var lastPage = Math.Max((int)Math.Ceiling(total / (double)perPage), 1);
        var firstItem = ((long)(currentPage - 1) * perPage) + 1;
        long? from = count == 0 ? null : firstItem;
        long? to = count == 0 ? null : firstItem + count - 1;
        var labels = Labels.GetValueOrDefault(locale, Labels["en"]);
        var links = Php.Obj(
            ("first", url.Page(1)),
            ("last", url.Page(lastPage)),
            ("prev", currentPage > 1 ? url.Page(currentPage - 1) : null),
            ("next", currentPage < lastPage ? url.Page(currentPage + 1) : null));
        var meta = Php.Obj(
            ("current_page", currentPage),
            ("from", from),
            ("last_page", lastPage),
            ("links", MetaLinks(url, currentPage, lastPage, labels)),
            ("path", url.Path),
            ("per_page", perPage),
            ("to", to),
            ("total", total));
        return (links, meta);
    }

    private static PhpMap MetaLinks(PageUrl url, int current, int last, (string Previous, string Next) labels)
    {
        var links = new List<object?> { Link(current > 1 ? url.Page(current - 1) : null, labels.Previous, false) };
        foreach (var element in Window(current, last))
        {
            links.AddRange(element is null
                ? [Link(null, "...", false)]
                : element.Select(page => Link(url.Page(page), page.ToString(CultureInfo.InvariantCulture), page == current)));
        }

        links.Add(Link(current < last ? url.Page(current + 1) : null, labels.Next, false));
        return Php.List(links);
    }

    private static PhpMap Link(string? url, string label, bool active) => Php.Obj(("url", url), ("label", label), ("active", active));

    /// <summary>
    /// Illuminate\Pagination\UrlWindow + Paginator::elements(): page ranges separated by null ("..."); small slider
    /// below (onEachSide*2)+8 pages, otherwise window = onEachSide+4 with beginning/ending/full sliders.
    /// </summary>
    private static List<int[]?> Window(int current, int last)
    {
        if (last < (OnEachSide * 2) + 8)
        {
            return [Range(1, last)];
        }

        const int window = OnEachSide + 4;
        if (current <= window)
        {
            return [Range(1, window + OnEachSide), null, Range(last - 1, last)];
        }

        if (current > last - window)
        {
            return [Range(1, 2), null, Range(last - (window + (OnEachSide - 1)), last)];
        }

        return [Range(1, 2), null, Range(current - OnEachSide, current + OnEachSide), null, Range(last - 1, last)];
    }

    private static int[] Range(int from, int to) => Enumerable.Range(from, to - from + 1).ToArray();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[+-]?(0|[1-9][0-9]*)$")]
    private static partial System.Text.RegularExpressions.Regex ValidInt();
}

/// <summary>
/// The base of a paginator's page URLs: the request URL without its query (<c>request()-&gt;url()</c>, the <c>path</c>
/// key) and the request's query (<c>$request-&gt;query()</c> after TrimStrings / ConvertEmptyStringsToNull), which every
/// page URL keeps — Laravel's <c>LengthAwarePaginator::withQueryString()</c> (Q-03, QC F107).
/// </summary>
public sealed record PageUrl(string Path, PhpMap Query)
{
    /// <summary>The current request's page URL base.</summary>
    public static PageUrl Of(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return new PageUrl(LaravelAuth.RequestUrl(http.Request), http.LaravelInput().Query);
    }

    /// <summary>
    /// <c>AbstractPaginator::url($page)</c>: <c>array_merge($query, ['page' =&gt; $page])</c> (a sent <c>page</c> keeps its
    /// place, integer keys are renumbered) through <c>Arr::query</c> (<c>http_build_query</c>, RFC 3986).
    /// </summary>
    public string Page(int page)
    {
        var parameters = new PhpMap();
        long next = 0;
        foreach (var (key, value) in Query.Entries)
        {
            parameters.Set(key is long ? next++ : key, value);
        }

        parameters.Set("page", page.ToString(CultureInfo.InvariantCulture));
        var query = new StringBuilder();
        BuildQuery(query, parameters, null);
        return Path + "?" + query.ToString();
    }

    /// <summary>PHP <c>http_build_query($data, '', '&amp;', PHP_QUERY_RFC3986)</c>: nulls skipped, nested keys as <c>a[b]</c>.</summary>
    private static void BuildQuery(StringBuilder query, PhpMap map, string? prefix)
    {
        foreach (var (key, value) in map.Entries)
        {
            var text = Convert.ToString(key, CultureInfo.InvariantCulture)!;
            var name = prefix is null ? Uri.EscapeDataString(text) : prefix + "%5B" + Uri.EscapeDataString(text) + "%5D";
            switch (value)
            {
                case null:
                    continue;
                case PhpMap nested:
                    BuildQuery(query, nested, name);
                    continue;
                default:
                    query.Append(query.Length == 0 ? "" : "&").Append(name).Append('=').Append(Uri.EscapeDataString(Scalar(value)));
                    continue;
            }
        }
    }

    private static string Scalar(object value) => value switch
    {
        bool flag => flag ? "1" : "0",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };
}
