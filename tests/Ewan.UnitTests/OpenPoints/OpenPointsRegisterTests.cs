using System.Text.RegularExpressions;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.OpenPoints;

/// <summary>
/// Owner requirement: by the last story of the programme every open point is covered and closed.
/// <c>docs/open-points.md</c> is the register; this fence keeps it well formed and refuses an open row whose closing
/// story has already been delivered (see the file's header for the rules).
/// </summary>
[Trait("Category", "OPEN")]
public sealed partial class OpenPointsRegisterTests
{
    private const string RegisterHeader = "| ID | Source | Summary | Kind | Closing story | Status | Evidence |";
    private const string CountsHeader = "| Closing story | open | closed | wont-fix | total |";
    private const string DeliveredPrefix = "Delivered stories:";
    private const string FinalStory = "G-09";
    private const string MergedLabel = "Merged S-0NN / R-0N";

    private static readonly string[] Kinds = ["bug", "gap", "design", "escalation", "blocked-access", "fe-handoff", "deferred"];
    private static readonly string[] Statuses = ["open", "closed", "wont-fix"];

    /// <summary>
    /// The stories still to come; each names itself in "Delivered stories" when it ships. Z-01 closed the programme; the
    /// G phase (front-end replies 2026-12-13 to 2026-12-16) reopened the register, so its last story is the final one (G-01 decision 9, G-06 decision 6, G-09 decision 5).
    /// </summary>
    private static readonly string[] PlannedStories =
        ["Q-01", "Q-02", "Q-03", "Q-04", "Q-05", "Q-06", "F-01", "F-02", "F-03", "F-04", "F-05", "F-06", "F-07", "F-08", "Z-01", "G-01", "G-02", "G-03", "G-04", "G-05", "G-06", "G-07", "G-08", FinalStory];

    [Fact]
    public void The_register_has_no_violation()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoPaths.Root, "docs", "open-points.md"));
        var activeStories = File.ReadAllLines(Path.Combine(RepoPaths.Root, "tests", "Ewan.ContractTests", "active-stories.txt"))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0);

        Violations(lines, activeStories).Should().BeEmpty();
    }

    [Theory]
    [InlineData("| X1 | src | sum | bug | Q-01 | open |", "X1: expected 7 columns")]
    [InlineData("| X1 | src | sum | typo | Q-01 | open | |", "X1: unknown Kind 'typo'")]
    [InlineData("| X1 | src | sum | bug | Q-01 | done | |", "X1: unknown Status 'done'")]
    [InlineData("| X1 | src | sum | bug | Q-99 | open | |", "X1: unknown Closing story 'Q-99'")]
    [InlineData("| X1 | src | sum | bug | Q-01 | closed | |", "X1: closed without Evidence")]
    [InlineData("| X1 | src | sum | bug | Q-01 | wont-fix | |", "X1: wont-fix without Evidence")]
    [InlineData("| X1 | src | sum | bug | S-030 | open | |", "X1: open, but its closing story S-030 is delivered")]
    [InlineData("| X1 | src | sum | bug | Q-02 | open | |", "X1: open, but its closing story Q-02 is delivered")]
    [InlineData("| X1 | src | sum | bug | Q-03 | open | |", "X1: open, but its closing story Q-03 is delivered")]
    [InlineData("| F100 | src | sum | bug | Q-01 | open | |", "F100: ID repeats")]
    [InlineData("| x 1 | src | sum | bug | Q-01 | open | |", "malformed ID 'x 1'")]
    [InlineData("| X1 | src | | bug | Q-01 | open | |", "X1: empty Summary")]
    public void A_broken_row_is_reported(string row, string expected)
    {
        var lines = Sample(row, delivered: "Q-02");

        Violations(lines, activeStories: ["Q-03"]).Should().Contain(v => v.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Once_the_final_story_is_delivered_no_row_may_be_open()
    {
        var lines = Sample("| X1 | src | sum | bug | Q-01 | open | |", delivered: FinalStory);

        Violations(lines, []).Should().Contain(v => v.Contains("is delivered: X1 is still open", StringComparison.Ordinal));
    }

    [Fact]
    public void Stale_counts_and_unknown_delivered_stories_are_reported()
    {
        var lines = Sample("| X1 | src | sum | bug | Q-01 | open | |", delivered: "Q-01, S-9", counts: ["| Q-01 | 0 | 1 | 0 | 1 |"]);

        var violations = Violations(lines, []);

        violations.Should().Contain(v => v.Contains("unknown delivered story 'S-9'", StringComparison.Ordinal));
        violations.Should().Contain(v => v.StartsWith("Status counts do not match", StringComparison.Ordinal));
    }

    [Fact]
    public void A_correct_sample_has_no_violation()
    {
        var lines = Sample("| X1 | src | sum | bug | Q-01 | closed | PR #1 |", delivered: "Q-01");

        Violations(lines, []).Should().BeEmpty();
    }

    /// <summary>
    /// A register holding <c>F100</c> (open, Q-04) plus <paramref name="row"/>; <paramref name="counts"/> null = the
    /// counts computed from the two rows, so only the row's own violations show.
    /// </summary>
    private static string[] Sample(string row, string delivered, string[]? counts = null)
    {
        var rows = new[] { "| F100 | src | sum | bug | Q-04 | open | |", row };
        var countRows = counts ?? ExpectedCounts(Parse([RegisterHeader, "|---|", .. rows]).Rows);
        return
        [
            "# Open-points register",
            DeliveredPrefix + " " + delivered,
            CountsHeader,
            "|---|---|---|---|---|",
            .. countRows,
            string.Empty,
            RegisterHeader,
            "|---|---|---|---|---|---|---|",
            .. rows,
        ];
    }

    private static List<string> Violations(IReadOnlyList<string> lines, IEnumerable<string> activeStories)
    {
        var violations = new List<string>();
        var (rows, rowViolations) = Parse(lines);
        violations.AddRange(rowViolations);

        var deliveredLine = lines.Where(l => l.StartsWith(DeliveredPrefix, StringComparison.Ordinal)).ToList();
        if (deliveredLine.Count != 1)
        {
            violations.Add($"expected exactly one '{DeliveredPrefix}' line, found {deliveredLine.Count}");
            return violations;
        }

        var listed = deliveredLine[0][DeliveredPrefix.Length..].Trim();
        var delivered = listed == "none"
            ? []
            : listed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        violations.AddRange(delivered.Where(s => !PlannedStories.Contains(s)).Select(s => $"unknown delivered story '{s}' (Q/F/Z ids only; 'none' when empty)"));
        delivered.UnionWith(activeStories);

        foreach (var row in rows.Where(r => r.Status == "open"))
        {
            if (MergedStory().IsMatch(row.Story) || delivered.Contains(row.Story))
            {
                violations.Add($"{row.Id}: open, but its closing story {row.Story} is delivered");
            }
        }

        if (delivered.Contains(FinalStory))
        {
            violations.AddRange(rows.Where(r => r.Status == "open").Select(r => $"{FinalStory} is delivered: {r.Id} is still open"));
        }

        var expected = ExpectedCounts(rows);
        var actual = TableRows(lines, CountsHeader).Select(l => Regex.Replace(l.Trim(), @"\s+", " ")).ToList();
        if (!actual.SequenceEqual(expected))
        {
            violations.Add("Status counts do not match the rows. Expected:" + Environment.NewLine + string.Join(Environment.NewLine, expected));
        }

        return violations;
    }

    private static (List<Row> Rows, List<string> Violations) Parse(IReadOnlyList<string> lines)
    {
        var rows = new List<Row>();
        var violations = new List<string>();
        var tableRows = TableRows(lines, RegisterHeader);
        if (tableRows.Count == 0)
        {
            violations.Add("register table not found or empty (header: " + RegisterHeader + ")");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in tableRows)
        {
            var cells = line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            var id = cells[0];
            if (cells.Length != 7)
            {
                violations.Add($"{id}: expected 7 columns, found {cells.Length} (a '|' inside a cell splits it)");
                continue;
            }

            var row = new Row(id, cells[1], cells[2], cells[3], cells[4], cells[5], cells[6]);
            if (!RowId().IsMatch(id))
            {
                violations.Add($"malformed ID '{id}'");
            }

            if (!seen.Add(id))
            {
                violations.Add($"{id}: ID repeats");
            }

            if (row.Source.Length == 0)
            {
                violations.Add($"{id}: empty Source");
            }

            if (row.Summary.Length == 0)
            {
                violations.Add($"{id}: empty Summary");
            }

            if (!Kinds.Contains(row.Kind))
            {
                violations.Add($"{id}: unknown Kind '{row.Kind}'");
            }

            if (!Statuses.Contains(row.Status))
            {
                violations.Add($"{id}: unknown Status '{row.Status}'");
            }

            if (!PlannedStories.Contains(row.Story) && !MergedStory().IsMatch(row.Story))
            {
                violations.Add($"{id}: unknown Closing story '{row.Story}'");
            }

            if ((row.Status is "closed" or "wont-fix") && row.Evidence.Length == 0)
            {
                violations.Add($"{id}: {row.Status} without Evidence");
            }

            rows.Add(row);
        }

        return (rows, violations);
    }

    /// <summary>
    /// The counts table as it must read: every planned story in order (zero rows included), the merged S-0NN/R-0N
    /// stories as one line, then the total.
    /// </summary>
    private static string[] ExpectedCounts(IReadOnlyList<Row> rows) =>
    [
        .. PlannedStories.Select(s => CountRow(s, rows.Where(r => r.Story == s).ToList())),
        CountRow(MergedLabel, rows.Where(r => MergedStory().IsMatch(r.Story)).ToList()),
        CountRow("Total", rows),
    ];

    private static string CountRow(string story, IReadOnlyList<Row> rows) =>
        $"| {story} | {rows.Count(r => r.Status == "open")} | {rows.Count(r => r.Status == "closed")} | {rows.Count(r => r.Status == "wont-fix")} | {rows.Count} |";

    /// <summary>The data lines of the table under <paramref name="header"/> (after the separator, up to the first non-table line).</summary>
    private static List<string> TableRows(IReadOnlyList<string> lines, string header)
    {
        var start = lines.ToList().FindIndex(l => l.Trim() == header);
        return start < 0 ? [] : lines.Skip(start + 2).TakeWhile(l => l.TrimStart().StartsWith('|')).ToList();
    }

    [GeneratedRegex(@"^(S-0\d\d|R-0[1-5])$")]
    private static partial Regex MergedStory();

    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*(-[A-Za-z0-9]+)*$")]
    private static partial Regex RowId();

    private sealed record Row(string Id, string Source, string Summary, string Kind, string Story, string Status, string Evidence);
}
