namespace Ewan.ContractTests.Traceability;

/// <summary>Spec S-005: nothing Laravel does may go unowned, and delivered stories must prove their rows.</summary>
[Trait("Category", "S005")]
public sealed class MatrixTests
{
    [Fact]
    public void Every_manifest_route_has_a_row_owned_by_the_same_story()
    {
        var routeRows = TraceabilityMatrix.Rows.Where(r => r.Kind == "route").ToDictionary(r => r.Id);

        foreach (var route in TraceabilityMatrix.Manifest)
        {
            var id = $"route:{route.Methods[0]} {route.Path}";
            routeRows.Should().ContainKey(id, "run tools/traceability/sync_matrix.py after the manifest changes");
            routeRows[id].Owner.Should().Be(route.Owner, id);
        }

        routeRows.Should().HaveCount(TraceabilityMatrix.Manifest.Count, "no route row without a manifest route");
    }

    [Fact]
    public void All_37_compat_rules_have_an_owner()
    {
        var rules = TraceabilityMatrix.Rows.Where(r => r.Kind == "compat").ToList();

        rules.Select(r => r.Id).Should().BeEquivalentTo(Enumerable.Range(1, 37).Select(n => $"compat:R{n:00}"));
        rules.Should().OnlyContain(r => r.Owner.StartsWith("S-", StringComparison.Ordinal));
    }

    [Fact]
    public void Rows_of_delivered_stories_have_evidence_that_resolves()
    {
        var unproven = TraceabilityMatrix.Rows
            .Where(r => TraceabilityMatrix.Delivered.Contains(r.Owner))
            .Where(r => r.Evidence.Count == 0 || r.Evidence.Any(e => !TraceabilityMatrix.Resolves(e)))
            .Select(r => $"{r.Id} ({r.Owner}): {string.Join(", ", r.Evidence.Where(e => !TraceabilityMatrix.Resolves(e)).DefaultIfEmpty("no evidence"))}")
            .ToList();

        unproven.Should().BeEmpty("a delivered story must point every row at a golden or test that exists");
    }

    [Theory]
    [InlineData("golden:S-003/health/get-health", true)]
    [InlineData("golden:S-003/health/missing", false)]
    [InlineData("test:MatrixTests.All_37_compat_rules_have_an_owner", true)]
    [InlineData("test:CheckoutEndpointTests.Tabby_webhooks_need_the_secret_and_apply_once_and_refunds_go_back_to_Tabby", true)]
    [InlineData("test:MatrixTests.No_such_test", false)]
    [InlineData("test:NoSuchClass.Method", false)]
    [InlineData("test:NoDot", false)]
    [InlineData("issue:123", false)]
    public void Evidence_references_are_checked(string evidence, bool resolves) =>
        TraceabilityMatrix.Resolves(evidence).Should().Be(resolves);

    [Theory]
    [InlineData("/api/client/country/{country_id}/cities", "/api/client/country/{}/cities")]
    [InlineData("api/dashboard/categories/{category_id?}", "/api/dashboard/categories/{?}")]
    [InlineData("/health", "/health")]
    public void Paths_normalise_parameter_names(string path, string expected) =>
        TraceabilityMatrix.NormalisePath(path).Should().Be(expected);
}
