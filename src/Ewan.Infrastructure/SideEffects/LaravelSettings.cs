using System.Text.Json;
using Dapper;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;

namespace Ewan.Infrastructure.SideEffects;

/// <summary>origin/release <c>setting($attr)</c> (helpers.php) with the same query and special keys.</summary>
public sealed class LaravelSettings(IEwanConnectionFactory connections, IPublicDisk disk) : ISettings
{
    internal const string Sql = "select * from `settings` where `key` = @Key limit 1";

    public async Task<object?> GetAsync(string key, string requestRoot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(requestRoot);
        var lookup = key == "phone" ? "phones" : key;
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QueryFirstOrDefaultAsync<SettingRow>(new CommandDefinition(Sql, new { Key = lookup }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        switch (key)
        {
            case "project_name":
                return row is null ? "Alamyia" : row.Value;
            case "logo":
                return row is null ? requestRoot.TrimEnd('/') + "/dashboardAssets/images/icons/logo_sm.png" : disk.Url("images/setting/" + row.Value, requestRoot);
            case "phone":
                return string.IsNullOrEmpty(row?.Value) || row.Value == "0" ? null : JsonList(row.Value)[0];
            case "phones":
                return string.IsNullOrEmpty(row?.Value) || row.Value == "0" ? null : string.Join(",", JsonList(row.Value).Select(Text));
            default:
                return row is null ? false : row.Value;
        }
    }

    /// <summary><c>json_decode($value)</c> indexed or imploded: anything but a JSON array fails as PHP does (500).</summary>
    private static List<object?> JsonList(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("json_decode did not return an array");
        }

        return document.RootElement.EnumerateArray().Select(e => e.ValueKind switch
        {
            JsonValueKind.String => (object?)e.GetString(),
            JsonValueKind.Number when e.TryGetInt64(out var whole) => whole,
            JsonValueKind.Number => e.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        }).ToList();
    }

    private static string Text(object? value) => Application.Localization.LaravelStr.PhpString(value);

    private sealed class SettingRow
    {
        public string? Value { get; set; }
    }
}
