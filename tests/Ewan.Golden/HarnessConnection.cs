using MySqlConnector;

namespace Ewan.Golden;

/// <summary>
/// How the harness reads the database to snapshot it — identical for recording and replay, independent of the
/// product's own connection code so the judge does not share the defendant's assumptions.
/// </summary>
public static class HarnessConnection
{
    public static string Options(string connectionString) =>
        new MySqlConnectionStringBuilder(connectionString)
        {
            TreatTinyAsBoolean = false,
            GuidFormat = MySqlGuidFormat.None,
            ConvertZeroDateTime = true,
            AllowUserVariables = true,
        }.ConnectionString;
}
