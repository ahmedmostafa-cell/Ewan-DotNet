using System.Data.Common;
using Ewan.Application.Persistence;
using Ewan.Infrastructure.Persistence.Session;
using MySqlConnector;

namespace Ewan.Infrastructure.Persistence.Connection;

/// <summary>Raw-SQL connections with Laravel's options and session state (design D24, D28).</summary>
public sealed class EwanConnectionFactory(EwanConnectionString connectionString) : IEwanConnectionFactory
{
    public async Task<DbConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new MySqlConnection(connectionString.Value);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await LaravelSessionApplier.ApplyAsync(connection, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
