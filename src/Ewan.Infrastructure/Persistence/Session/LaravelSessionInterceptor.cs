using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ewan.Infrastructure.Persistence.Session;

/// <summary>
/// Applies <see cref="LaravelSessionContract"/> every time EF Core opens a connection — including a pooled
/// connection whose session state the driver reset on checkout (design D28, spec S-001 FR-014).
/// </summary>
public sealed class LaravelSessionInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        LaravelSessionApplier.Apply(connection);

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default) =>
        LaravelSessionApplier.ApplyAsync(connection, cancellationToken);
}
