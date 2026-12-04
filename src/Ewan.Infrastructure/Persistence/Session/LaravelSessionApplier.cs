using System.Data.Common;

namespace Ewan.Infrastructure.Persistence.Session;

/// <summary>Executes <see cref="LaravelSessionContract.Statements"/> on an open connection — the one place that does it.</summary>
public static class LaravelSessionApplier
{
    public static void Apply(DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        foreach (var statement in LaravelSessionContract.Statements)
        {
            using var command = connection.CreateCommand();
            command.CommandText = statement;
            command.ExecuteNonQuery();
        }
    }

    public static async Task ApplyAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        foreach (var statement in LaravelSessionContract.Statements)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
