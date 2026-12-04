using System.Diagnostics;
using System.Text.RegularExpressions;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Security;

/// <summary>Design D19 / spec FR-010: no credential in any tracked configuration file.</summary>
[Trait("Category", "S001")]
public sealed partial class SecretScanTests
{
    private static readonly string[] ScannedExtensions = [".json", ".yml", ".yaml", ".props", ".config", ".example"];

    /// <summary>
    /// Laravel lang files ported verbatim (tools/compat/lang-export.php): keys such as <c>new_password</c> hold UI
    /// labels, not credentials. Only the password-assignment pattern skips them; every other pattern still applies.
    /// </summary>
    private static readonly HashSet<string> TranslationFiles = new(StringComparer.Ordinal)
    {
        "src/Ewan.Application/Localization/Lang/ar.json",
        "src/Ewan.Application/Localization/Lang/en.json",
    };

    /// <summary>
    /// Laravel-recorded identity corpus: its tokens are signed with the golden-recording test secret only — guaranteed
    /// by the probe's refusal guard and by IdentityParityTests.Recorded_tokens_are_signed_only_with_the_test_secret.
    /// Only the JWT-shape pattern skips it; every other pattern still applies.
    /// </summary>
    private const string TestSecretTokenCorpus = "tests/Ewan.UnitTests/Identity/identity-parity.expected.json";

    [Fact]
    public void Tracked_configuration_files_contain_no_credentials()
    {
        var findings = TrackedFiles()
            .Where(f => ScannedExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)
                        || Path.GetFileName(f).StartsWith(".env", StringComparison.Ordinal))
            .SelectMany(Scan)
            .ToList();

        findings.Should().BeEmpty();
    }

    internal static IEnumerable<string> Scan(string relativePath)
    {
        var lines = File.ReadAllLines(Path.Combine(RepoPaths.Root, relativePath));
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (var pattern in Patterns())
            {
                var normalised = relativePath.Replace(Path.DirectorySeparatorChar, '/');
                if ((pattern == PasswordAssignment() && TranslationFiles.Contains(normalised))
                    || (pattern == JwtShape() && normalised == TestSecretTokenCorpus))
                {
                    continue;
                }

                if (pattern.IsMatch(lines[i]))
                {
                    yield return $"{relativePath}:{i + 1} matches {pattern}";
                }
            }
        }
    }

    private static IEnumerable<Regex> Patterns() =>
    [
        PasswordAssignment(),
        PrivateKey(),
        AwsKey(),
        StripeLive(),
        JwtShape(),
    ];

    private static List<string> TrackedFiles()
    {
        var psi = new ProcessStartInfo("git", "ls-files")
        {
            WorkingDirectory = RepoPaths.Root,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var git = Process.Start(psi)!;
        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    // password/pwd assignments whose value is not empty, not a <placeholder> and not a ${ENV_VAR} reference.
    [GeneratedRegex("""(?i)(password|pwd)["']?\s*[:=]\s*["']?(?!<|\$\{|["';,]|\s*$)[^"';,\s]{4,}""")]
    private static partial Regex PasswordAssignment();

    [GeneratedRegex("-----BEGIN [A-Z ]*PRIVATE KEY-----")]
    private static partial Regex PrivateKey();

    [GeneratedRegex("AKIA[0-9A-Z]{16}")]
    private static partial Regex AwsKey();

    [GeneratedRegex("sk_live_[0-9A-Za-z]{8,}")]
    private static partial Regex StripeLive();

    [GeneratedRegex("eyJ[A-Za-z0-9_-]{10,}\\.[A-Za-z0-9_-]{10,}\\.[A-Za-z0-9_-]{10,}")]
    private static partial Regex JwtShape();
}
