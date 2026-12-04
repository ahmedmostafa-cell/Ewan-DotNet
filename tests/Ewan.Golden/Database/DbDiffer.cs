using Ewan.Golden.Model;

namespace Ewan.Golden.Database;

/// <summary>Row-level difference of two snapshots, ordered by table then key (deterministic).</summary>
public static class DbDiffer
{
    public static IReadOnlyList<RowChange> Diff(DatabaseSnapshot before, DatabaseSnapshot after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var changes = new List<RowChange>();

        foreach (var table in before.Tables.Keys.Union(after.Tables.Keys).Order(StringComparer.Ordinal))
        {
            var b = before.Tables.GetValueOrDefault(table) ?? [];
            var a = after.Tables.GetValueOrDefault(table) ?? [];

            foreach (var key in b.Keys.Union(a.Keys).Order(StringComparer.Ordinal))
            {
                var hadBefore = b.TryGetValue(key, out var oldRow);
                var hasAfter = a.TryGetValue(key, out var newRow);
                if (hadBefore && !hasAfter)
                {
                    changes.Add(new RowChange(table, "removed", key, oldRow, null));
                }
                else if (!hadBefore && hasAfter)
                {
                    changes.Add(new RowChange(table, "added", key, null, newRow));
                }
                else if (hadBefore && hasAfter)
                {
                    var changedColumns = newRow!.Keys.Where(c => !Equals(oldRow!.GetValueOrDefault(c), newRow[c])).ToList();
                    if (changedColumns.Count > 0)
                    {
                        changes.Add(new RowChange(
                            table,
                            "changed",
                            key,
                            changedColumns.ToDictionary(c => c, c => oldRow!.GetValueOrDefault(c), StringComparer.Ordinal),
                            changedColumns.ToDictionary(c => c, c => newRow[c], StringComparer.Ordinal)));
                    }
                }
            }
        }

        return changes;
    }
}
