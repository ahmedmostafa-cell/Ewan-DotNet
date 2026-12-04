using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ewan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Infrastructure.Seeding;

/// <summary>SHA-256 over every row of every table of the new schema (row order independent). Same data ⇒ same hash.</summary>
public static class SeedFingerprint
{
    public static async Task<string> ComputeAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var tables = db.Model.GetEntityTypes().Select(e => e.GetTableName()!).Distinct().Order(StringComparer.Ordinal).ToList();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var table in tables)
            {
                var rows = await ReadRowsAsync(connection, table, cancellationToken);
                rows.Sort(StringComparer.Ordinal);
                sha.AppendData(Encoding.UTF8.GetBytes(table + "\n" + string.Join("\n", rows) + "\n"));
            }

            return Convert.ToHexString(sha.GetHashAndReset());
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<List<string>> ReadRowsAsync(DbConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Table names come from the EF model, never from input.
        command.CommandText = $"SELECT * FROM `{table}`";
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                values[i] = reader.IsDBNull(i) ? "<null>" : Convert.ToString(reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : reader.GetValue(i), CultureInfo.InvariantCulture)!;
            }

            rows.Add(string.Join('|', values));
        }

        return rows;
    }
}
