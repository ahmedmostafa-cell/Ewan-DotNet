using Ewan.Golden;
using Ewan.Infrastructure.Identity;
using Ewan.IntegrationTests.Infrastructure;

namespace Ewan.IntegrationTests.Identity;

/// <summary>Spec S-009: the guard's user lookup (<c>User::where('id', $sub)-&gt;first()</c>) on the seeded schema.</summary>
[Trait("Category", "S009")]
[Collection(EwanDatabaseGroup.Name)]
public sealed class UserDirectoryTests(SchemaDatabaseFixture db) : IClassFixture<SchemaDatabaseFixture>
{
    [Fact]
    public async Task Finds_users_by_id_and_returns_null_for_unknown_ids()
    {
        var ct = TestContext.Current.CancellationToken;
        await SharedMySql.ResetAsync(db.ConnectionString.Value, SeedLoader.Read(RepoRoot.File("tests", "Ewan.ContractTests", "Seeds"), "full"));
        await using var context = db.CreateContext();
        var directory = new UserDirectory(context);

        var client = await directory.FindByIdAsync(3, ct);

        client!.FullName.Should().Be("Ahmed Client");
        client.UserType.Should().Be("client");
        (await directory.FindByIdAsync(999_999, ct)).Should().BeNull();
    }
}
