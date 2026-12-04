using System.Data.Common;
using System.Text.Json;
using Ewan.Infrastructure.Persistence.Connection;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Ewan.IntegrationTests.Persistence;

/// <summary>
/// S-002 FR-008 / SC-003: on both connection paths, .NET stores and reads exactly what Laravel's PDO connection
/// does (values recorded by tools/schema/session-parity-probe.php into session-parity.expected.json).
/// </summary>
[Trait("Category", "S002")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class SessionParityTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    private static readonly JsonSerializerOptions CaseInsensitive = new() { PropertyNameCaseInsensitive = true };

    public static TheoryData<string> CaseIds => new(Cases().Select(c => c.Id));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public async Task Ef_connection_matches_laravel(string caseId)
    {
        await using var ctx = db.CreateContext();
        await ctx.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);

        var actual = await RunAsync(ctx.Database.GetDbConnection(), caseId);

        actual.Should().Be(Expected(caseId));
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public async Task Factory_connection_matches_laravel(string caseId)
    {
        await using var connection = await new EwanConnectionFactory(db.ConnectionString).OpenAsync(TestContext.Current.CancellationToken);

        var actual = await RunAsync(connection, caseId);

        actual.Should().Be(Expected(caseId));
    }

    [Fact]
    public async Task Recorded_laravel_session_equals_the_dotnet_session()
    {
        await using var connection = await new EwanConnectionFactory(db.ConnectionString).OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @@session.sql_mode, @@character_set_connection, @@collation_connection";
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        await reader.ReadAsync(TestContext.Current.CancellationToken);

        var session = Recorded().RootElement.GetProperty("session");
        reader.GetString(0).Should().Be(session.GetProperty("sql_mode").GetString());
        reader.GetString(1).Should().Be(session.GetProperty("character_set_connection").GetString());
        reader.GetString(2).Should().Be(session.GetProperty("collation_connection").GetString());
    }

    private static async Task<(string? Value, string? Error)> RunAsync(DbConnection connection, string caseId)
    {
        var parityCase = Cases().Single(c => c.Id == caseId);
        var ct = TestContext.Current.CancellationToken;
        await ExecAsync(connection, "DROP TABLE IF EXISTS parity_probe", [], ct);
        await ExecAsync(connection, await File.ReadAllTextAsync(RepoRoot.File("tools", "schema", "session-parity-table.sql"), ct), [], ct);
        try
        {
            foreach (var step in parityCase.Setup)
            {
                await ExecAsync(connection, step.Sql, step.Params ?? [], ct);
            }

            await using var read = connection.CreateCommand();
            read.CommandText = parityCase.Read;
            var value = await read.ExecuteScalarAsync(ct);
            return (value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), null);
        }
        finally
        {
            await ExecAsync(connection, "DROP TABLE IF EXISTS parity_probe", [], ct);
        }
    }

    private static async Task ExecAsync(DbConnection connection, string sql, string[] parameters, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var value in parameters)
        {
            command.Parameters.Add(new MySqlParameter { Value = value });
        }

        await command.ExecuteNonQueryAsync(ct);
    }

    private static (string? Value, string? Error) Expected(string caseId)
    {
        var entry = Recorded().RootElement.GetProperty("cases").GetProperty(caseId);
        return (entry.GetProperty("value").GetString(), entry.GetProperty("error").GetString());
    }

    private static JsonDocument Recorded() =>
        JsonDocument.Parse(File.ReadAllText(RepoRoot.File("tests", "Ewan.IntegrationTests", "Persistence", "session-parity.expected.json")));

    private static List<ParityCase> Cases() =>
        JsonSerializer.Deserialize<List<ParityCase>>(
            File.ReadAllText(RepoRoot.File("tools", "schema", "session-parity-cases.json")),
            CaseInsensitive)!;

    private sealed record ParityCase(string Id, List<ParityStep> Setup, string Read);

    private sealed record ParityStep(string Sql, string[]? Params);
}
