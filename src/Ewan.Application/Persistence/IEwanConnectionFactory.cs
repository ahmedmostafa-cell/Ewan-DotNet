using System.Data.Common;

namespace Ewan.Application.Persistence;

/// <summary>
/// Opens connections to the shared Ewan MySQL database for raw-SQL reads (design D24), with Laravel's connection
/// options and session state already applied (design D28). EF Core uses the same contract through the context.
/// </summary>
public interface IEwanConnectionFactory
{
    Task<DbConnection> OpenAsync(CancellationToken cancellationToken = default);
}
