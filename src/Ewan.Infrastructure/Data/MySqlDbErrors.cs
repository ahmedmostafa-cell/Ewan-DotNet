using Ewan.Application.Persistence;
using MySqlConnector;

namespace Ewan.Infrastructure.Data;

/// <summary>MySQL error numbers behind EF's <c>DbUpdateException</c> (or raised directly by bulk updates).</summary>
public sealed class MySqlDbErrors : IDbErrors
{
    public bool IsRestrictViolation(Exception exception) => Number(exception) is 1451;

    public bool IsUniqueViolation(Exception exception) => Number(exception) is 1062;

    private static int? Number(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is MySqlException mysql)
            {
                return mysql.Number;
            }
        }

        return null;
    }
}
