using System.Globalization;
using System.Text;

namespace Ewan.API.Compat.Output;

/// <summary>
/// Laravel/Carbon date output (analysis 10 §7 rule 30; Carbon 2.73, app timezone Asia/Riyadh): PHP <c>format()</c>
/// tokens used by Ewan's resources, <c>toJSON()</c> (UTC, 6-digit micros, <c>Z</c>) and <c>diffForHumans()</c> in
/// ar/en (Carbon's ar plural rules). Verified against Laravel (tools/compat/response-parity-probe.php).
/// </summary>
public static class LaravelDates
{
    public static readonly TimeZoneInfo Riyadh = TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh");

    private static readonly string[] ShortMonths = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    private static readonly Dictionary<char, Func<DateTime, string>> FormatTokens = new()
    {
        ['Y'] = t => t.Year.ToString("D4", CultureInfo.InvariantCulture),
        ['m'] = t => t.Month.ToString("D2", CultureInfo.InvariantCulture),
        ['n'] = t => t.Month.ToString(CultureInfo.InvariantCulture),
        ['d'] = t => t.Day.ToString("D2", CultureInfo.InvariantCulture),
        ['j'] = t => t.Day.ToString(CultureInfo.InvariantCulture),
        ['H'] = t => t.Hour.ToString("D2", CultureInfo.InvariantCulture),
        ['G'] = t => t.Hour.ToString(CultureInfo.InvariantCulture),
        ['h'] = t => Hour12(t).ToString("D2", CultureInfo.InvariantCulture),
        ['g'] = t => Hour12(t).ToString(CultureInfo.InvariantCulture),
        ['i'] = t => t.Minute.ToString("D2", CultureInfo.InvariantCulture),
        ['s'] = t => t.Second.ToString("D2", CultureInfo.InvariantCulture),
        ['a'] = t => t.Hour < 12 ? "am" : "pm",
        ['A'] = t => t.Hour < 12 ? "AM" : "PM",
        ['M'] = t => ShortMonths[t.Month - 1],
    };

    /// <summary>PHP <c>DateTime::format</c> for the tokens Ewan uses (Y m n d j H G h g i s a A M); other characters are literal.</summary>
    public static string Format(DateTime riyadhLocal, string phpFormat)
    {
        ArgumentNullException.ThrowIfNull(phpFormat);
        var b = new StringBuilder();
        foreach (var token in phpFormat)
        {
            b.Append(FormatTokens.TryGetValue(token, out var format) ? format(riyadhLocal) : token.ToString());
        }

        return b.ToString();
    }

    /// <summary>Carbon <c>toJSON()</c>: <c>2026-03-05T06:07:03.123456Z</c>.</summary>
    public static string ToJson(DateTime riyadhLocal) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(riyadhLocal, DateTimeKind.Unspecified), Riyadh)
            .ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Carbon 2 <c>diffForHumans()</c> relative to <paramref name="nowRiyadh"/> (both Riyadh wall time).</summary>
    public static string DiffForHumans(DateTime riyadhLocal, DateTime nowRiyadh, string locale)
    {
        var future = riyadhLocal > nowRiyadh;
        var (earlier, later) = future ? (nowRiyadh, riyadhLocal) : (riyadhLocal, nowRiyadh);
        var (unit, count) = LargestUnit(earlier, later);
        var phrase = locale == "ar" ? Arabic(unit, count) : English(unit, count);
        return locale == "ar"
            ? (future ? phrase + " من الآن" : "منذ " + phrase)
            : (future ? phrase + " from now" : phrase + " ago");
    }

    private static int Hour12(DateTime t) => t.Hour % 12 == 0 ? 12 : t.Hour % 12;

    /// <summary>
    /// The largest whole unit between two wall times, as Carbon reports it: whole months counted with PHP month
    /// arithmetic (day overflow, e.g. Jan 31 + 1 month = Mar 3), then weeks/days/hours/minutes/seconds from the
    /// remainder; minimum 1 second. Matches every recorded Carbon case (response-parity.expected.json).
    /// </summary>
    private static (string Unit, int Count) LargestUnit(DateTime earlier, DateTime later)
    {
        var months = 0;
        while (PhpAddMonths(earlier, months + 1) <= later)
        {
            months++;
        }

        if (months >= 12)
        {
            return ("year", months / 12);
        }

        if (months > 0)
        {
            return ("month", months);
        }

        var rest = later - earlier;
        if (rest.Days >= 7)
        {
            return ("week", rest.Days / 7);
        }

        if (rest.Days > 0)
        {
            return ("day", rest.Days);
        }

        if (rest.Hours > 0)
        {
            return ("hour", rest.Hours);
        }

        return rest.Minutes > 0 ? ("minute", rest.Minutes) : ("second", Math.Max(rest.Seconds, 1));
    }

    /// <summary>PHP <c>modify('+N month')</c>: same day number, overflowing into the following month when too large.</summary>
    private static DateTime PhpAddMonths(DateTime value, int months)
    {
        var firstOfTarget = new DateTime(value.Year, value.Month, 1).AddMonths(months);
        return firstOfTarget.AddDays(value.Day - 1).Add(value.TimeOfDay);
    }

    private static string English(string unit, int count) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} {unit}{(count == 1 ? "" : "s")}";

    /// <summary>Carbon ar.php: {1} noun, {2} dual, ]2,11[ ":count plural", ]10,Inf[ ":count singular".</summary>
    private static string Arabic(string unit, int count)
    {
        var (singular, dual, plural) = unit switch
        {
            "year" => ("سنة", "سنتين", "سنوات"),
            "month" => ("شهر", "شهرين", "أشهر"),
            "week" => ("أسبوع", "أسبوعين", "أسابيع"),
            "day" => ("يوم", "يومين", "أيام"),
            "hour" => ("ساعة", "ساعتين", "ساعات"),
            "minute" => ("دقيقة", "دقيقتين", "دقائق"),
            _ => ("ثانية", "ثانيتين", "ثواني"),
        };
        var number = count.ToString(CultureInfo.InvariantCulture);
        // count is always >= 1 (Carbon's minimum is one second).
        if (count == 1)
        {
            return singular;
        }

        if (count == 2)
        {
            return dual;
        }

        return number + " " + (count <= 10 ? plural : singular);
    }
}
