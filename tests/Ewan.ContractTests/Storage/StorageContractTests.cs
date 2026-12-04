using System.Text.Json.Nodes;

namespace Ewan.ContractTests.Storage;

/// <summary>
/// Spec S-011 / design D13, D25: the cross-runtime run on one shared storage/app (Laravel origin/release + .NET)
/// passed — recorded by tools/Ewan.GoldenRecorder --storage-protocol.
/// </summary>
[Trait("Category", "S011")]
public sealed class StorageContractTests
{
    [Fact]
    public void Shared_storage_run_passed_both_ways()
    {
        var evidence = JsonNode.Parse(File.ReadAllText(Replay.Paths.Contract("Storage", "storage-protocol.evidence.json")))!;

        ((int)evidence["failures"]!).Should().Be(0);
        evidence["checks"]!.AsArray().Should().HaveCountGreaterThanOrEqualTo(10).And.OnlyContain(c => (bool)c!["pass"]!);
        ((string)evidence["laravelModes"]!).Should().EndWith("755 www-data;644 www-data", "php-fpm's directories 0755 and files 0644 — what LocalPublicDisk sets on Linux");
    }
}
