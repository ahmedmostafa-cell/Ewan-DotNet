using System.Globalization;
using Ewan.API.Compat.Input;

namespace Ewan.API.Compat.Output;

/// <summary>
/// Laravel 8 <c>JsonResource::collection(LengthAwarePaginator)-&gt;additional($extra)</c> response shape
/// (analysis 10 §7 rule 21): <c>data</c>, <c>links</c>, <c>meta</c> (with <c>UrlWindow</c> page links, 3 each side,
/// localised previous/next labels), then the additional keys. Page URLs are <c>{path}?page=N</c> only.
/// </summary>
public static class LaravelPaginator
{
    private const int OnEachSide = 3;

    private static readonly Dictionary<string, (string Previous, string Next)> Labels = new(StringComparer.Ordinal)
    {
        ["ar"] = ("&laquo; السابق", "التالي &raquo;"),
        ["en"] = ("&laquo; Previous", "Next &raquo;"),
    };

    public static PhpMap ResourceCollection(
        IReadOnlyList<object?> items,
        long total,
        int perPage,
        int currentPage,
        string path,
        string locale,
        PhpMap? additional = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrEmpty(path);
        var lastPage = Math.Max((int)Math.Ceiling(total / (double)perPage), 1);
        var firstItem = ((long)(currentPage - 1) * perPage) + 1;
        long? from = items.Count == 0 ? null : firstItem;
        long? to = items.Count == 0 ? null : firstItem + items.Count - 1;
        var labels = Labels.GetValueOrDefault(locale, Labels["en"]);

        var result = Php.Obj(
            ("data", Php.List(items)),
            ("links", Php.Obj(
                ("first", Url(path, 1)),
                ("last", Url(path, lastPage)),
                ("prev", currentPage > 1 ? Url(path, currentPage - 1) : null),
                ("next", currentPage < lastPage ? Url(path, currentPage + 1) : null))),
            ("meta", Php.Obj(
                ("current_page", currentPage),
                ("from", from),
                ("last_page", lastPage),
                ("links", MetaLinks(path, currentPage, lastPage, labels)),
                ("path", path),
                ("per_page", perPage),
                ("to", to),
                ("total", total))));

        foreach (var (key, value) in (additional ?? new PhpMap()).Entries)
        {
            result.Set(key, value);
        }

        return result;
    }

    private static string Url(string path, int page) => path + "?page=" + page.ToString(CultureInfo.InvariantCulture);

    private static PhpMap MetaLinks(string path, int current, int last, (string Previous, string Next) labels)
    {
        var links = new List<object?> { Link(current > 1 ? Url(path, current - 1) : null, labels.Previous, false) };
        foreach (var element in Window(current, last))
        {
            links.AddRange(element is null
                ? [Link(null, "...", false)]
                : element.Select(page => Link(Url(path, page), page.ToString(CultureInfo.InvariantCulture), page == current)));
        }

        links.Add(Link(current < last ? Url(path, current + 1) : null, labels.Next, false));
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
}
