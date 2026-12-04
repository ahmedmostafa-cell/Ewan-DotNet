using MySqlConnector;

namespace Ewan.Infrastructure.Persistence.Connection;

/// <summary>
/// Driver options that make .NET read the database the way Laravel's PDO connection does (design D28, S-002) —
/// declared once, used for EF Core and raw SQL alike:
/// <list type="bullet">
/// <item><c>TreatTinyAsBoolean = false</c> — Laravel reads tinyint as raw integers; strict mode is off, so values other than 0/1 may exist.</item>
/// <item><c>GuidFormat = None</c> — <c>char(36)</c> UUID columns stay strings; a non-GUID value must not fail a read.</item>
/// <item><c>ConvertZeroDateTime = true</c> — zero dates written under the relaxed SQL mode read without error.</item>
/// </list>
/// </summary>
public static class LaravelConnectionOptions
{
    public static string Apply(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var builder = new MySqlConnectionStringBuilder(connectionString)
        {
            TreatTinyAsBoolean = false,
            GuidFormat = MySqlGuidFormat.None,
            ConvertZeroDateTime = true,
        };
        return builder.ConnectionString;
    }
}
