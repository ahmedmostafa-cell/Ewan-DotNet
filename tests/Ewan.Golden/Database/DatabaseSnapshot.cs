using System.Data.Common;
using System.Globalization;
using MySqlConnector;

namespace Ewan.Golden.Database;

/// <summary>
/// Full snapshot of every table in the current database (spec S-003 FR-004), read the same way by the recorder
/// and by the replay so values are comparable: canonical invariant strings, rows keyed by primary key
/// (keyless tables by the whole row). Laravel's <c>migrations</c> table is excluded.
/// </summary>
public sealed class DatabaseSnapshot
{
    private DatabaseSnapshot(Dictionary<string, Dictionary<string, Dictionary<string, string?>>> tables) => Tables = tables;

    /// <summary>table → key → column → value.</summary>
    public IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string?>>> Tables { get; }

    public static async Task<DatabaseSnapshot> TakeAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var keys = await PrimaryKeysAsync(connection, cancellationToken).ConfigureAwait(false);
        var tables = new Dictionary<string, Dictionary<string, Dictionary<string, string?>>>(StringComparer.Ordinal);

        foreach (var (table, keyColumns) in keys)
        {
            var rows = new Dictionary<string, Dictionary<string, string?>>(StringComparer.Ordinal);
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM `{table}`";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var row = new Dictionary<string, string?>(reader.FieldCount, StringComparer.Ordinal);
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = Canonical(reader, i);
                }

                var key = keyColumns.Count > 0
                    ? string.Join("|", keyColumns.Select(c => row[c] ?? "NULL"))
                    : string.Join("|", row.Values.Select(v => v ?? "NULL"));
                rows[key] = row;
            }

            tables[table] = rows;
        }

        return new DatabaseSnapshot(tables);
    }

    internal static DatabaseSnapshot FromTables(Dictionary<string, Dictionary<string, Dictionary<string, string?>>> tables) => new(tables);

    private static async Task<List<(string Table, List<string> Keys)>> PrimaryKeysAsync(DbConnection connection, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT t.TABLE_NAME, k.COLUMN_NAME FROM information_schema.TABLES t " +
            "LEFT JOIN information_schema.KEY_COLUMN_USAGE k ON k.TABLE_SCHEMA = t.TABLE_SCHEMA AND k.TABLE_NAME = t.TABLE_NAME AND k.CONSTRAINT_NAME = 'PRIMARY' " +
            "WHERE t.TABLE_SCHEMA = DATABASE() AND t.TABLE_TYPE = 'BASE TABLE' AND t.TABLE_NAME <> 'migrations' " +
            "ORDER BY t.TABLE_NAME, k.ORDINAL_POSITION";
        var result = new List<(string, List<string>)>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var table = reader.GetString(0);
            if (result.Count == 0 || result[^1].Item1 != table)
            {
                result.Add((table, []));
            }

            if (!reader.IsDBNull(1))
            {
                result[^1].Item2.Add(reader.GetString(1));
            }
        }

        return result;
    }

    internal static string? Canonical(DbDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        return reader.GetValue(ordinal) switch
        {
            DateTime dt => dt == DateTime.MinValue ? "0000-00-00 00:00:00" : dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            MySqlDateTime mdt => mdt.IsValidDateTime ? mdt.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "0000-00-00 00:00:00",
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            float f => f.ToString("R", CultureInfo.InvariantCulture),
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            bool b => b ? "1" : "0",
            byte[] bytes => "0x" + Convert.ToHexString(bytes),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            var other => other.ToString(),
        };
    }
}
