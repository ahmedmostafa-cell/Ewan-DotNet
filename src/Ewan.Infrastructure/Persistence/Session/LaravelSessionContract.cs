namespace Ewan.Infrastructure.Persistence.Session;

/// <summary>
/// The MySQL session state Laravel applies on every connection (design D28) — declared once.
/// Sources: Ewan-Laravel <c>config/database.php</c> (charset <c>utf8</c>, collation <c>utf8_unicode_ci</c>,
/// <c>strict =&gt; false</c>) and Laravel's <c>MySqlConnector::configureEncoding</c> / <c>setModes</c>,
/// which issue <c>set names ... collate ...</c> and, with strict off, <c>set session sql_mode='NO_ENGINE_SUBSTITUTION'</c>.
/// </summary>
public static class LaravelSessionContract
{
    public const string SetNames = "SET NAMES utf8 COLLATE utf8_unicode_ci";

    public const string SetSqlMode = "SET SESSION sql_mode='NO_ENGINE_SUBSTITUTION'";

    public static IReadOnlyList<string> Statements { get; } = [SetNames, SetSqlMode];
}
