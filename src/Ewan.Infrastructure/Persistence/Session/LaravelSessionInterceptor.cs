using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ewan.Infrastructure.Persistence.Session;

/// <summary>
/// Applies <see cref="LaravelSessionContract"/> every time EF Core opens a connection — including a pooled
/// connection whose session state the driver reset on checkout (design D28, spec FR-014).
/// </summary>
public sealed class LaravelSessionInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);
        foreach (var statement in LaravelSessionContract.Statements)
        {
            using var command = connection.CreateCommand();
            command.CommandText = statement;
            command.ExecuteNonQuery();
        }
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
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
