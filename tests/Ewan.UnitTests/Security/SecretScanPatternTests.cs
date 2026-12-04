namespace Ewan.UnitTests.Security;

/// <summary>Proves the secret-scan patterns catch real credentials and ignore placeholders.</summary>
[Trait("Category", "S001")]
public sealed class SecretScanPatternTests
{
    [Theory]
    [InlineData("ConnectionStrings__Ewan=Server=db;Password=hunter2realvalue")]
    [InlineData("\"Password\": \"S3cretValue!\"")]
    [InlineData("MYSQL_ROOT_PASSWORD=rootpass123")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----")]
    [InlineData("key=AKIAABCDEFGHIJKLMNOP")]
    [InlineData("tap=sk_live_abcdefgh1234")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTYifQ.abcdefghijklmnop")]
    public void Credentials_are_detected(string line) => Matches(line).Should().BeTrue();

    [Theory]
    [InlineData("MYSQL_ROOT_PASSWORD=<placeholder>")]
    [InlineData("\"Password\": \"\"")]
    [InlineData("Password=")]
    [InlineData("ConnectionStrings__Ewan: \"Server=mysql;Password=${MYSQL_PASSWORD}\"")]
    [InlineData("MYSQL_PASSWORD: ${MYSQL_PASSWORD}")]
    [InlineData("# set the password via user-secrets")]
    public void Placeholders_are_ignored(string line) => Matches(line).Should().BeFalse();

    private static bool Matches(string line)
    {
        var file = Path.Combine(Path.GetTempPath(), $"ewan-scan-{Guid.NewGuid():N}.env");
        File.WriteAllText(file, line);
        try
        {
            return SecretScanTests.Scan(file).Any();
        }
        finally
        {
            File.Delete(file);
        }
    }
}
